"""Compile the map's posted speed limits from the reviewed TD event archive."""

import argparse
import hashlib
import json
import re
import xml.etree.ElementTree as ET
import zipfile
from collections import defaultdict
from pathlib import Path

from shapely import STRtree
from shapely.geometry import LineString, Point

from export_runtime_harbour import harbour_publication_lock
from import_kowloon_area import effective_area_roads, read_area_roads_locked
from import_kwun_tong import DATA, RUNTIME, encode, payload_sha256
from import_map import NS, local
from import_sha_tin_roads import CENTERLINE_SHA256, SOURCE, SOURCE_FEATURES_SHA256, SOURCE_IDS, SOURCE_NAME
from import_tunnel import publish_harbour
from lung_cheung_lung_kui_roads import SOURCE_IDS as BEACON_HILL_ROADS

OUTPUT_NAME = 'sha-tin-speed-limits.json'
ARCHIVE_URL = 'https://static.data.gov.hk/td/road-network-v2/SPEED_LIMIT.kmz'
ARCHIVE_SHA256 = '820640212d6eb510b12b7fd30601e4eaa041f62749b376a05663ee739d7d7e93'
SHA_TIN_EVENTS_SHA256 = '861f7e3ebfd44ef2777d6b544fc4392e57c92724cf2b9656724da6fb435fa87c'
MAP_EVENTS_SHA256 = '039aa6a6d2afcc2f0c3b1438706aca1cfca6ebb377823a15ee7552a58bf9fb09'
SHAM_SHUI_PO_MAP_EVENTS_SHA256 = '9e0451602cfb9d89f0cfb04f9e49c3daa58ad45e39de7df9b9e7b95961e5a387'
BEACON_HILL_MAP_EVENTS_SHA256 = 'a74e4d3f972f91f3b77880f217438c0283b011f3d8853ace552dc6558449eba3'
CHING_CHEUNG_MAP_EVENTS_SHA256 = 'c19de55dc4789fb34c175d19701949c047b9d8eb1f2c45951297550ce905d671'
DEFAULT_LIMIT = 50
DEFAULT_LIMIT_SOURCE = 'https://www.tlb.gov.hk/eng/legislative/transport/replies/land/2008/200804172.htm'
SOUTH_OUTLET = 'TD_107772'
WESTBOUND_SLIP = 'TD_107767'
SOUTH_OUTLET_NOTICE = 'https://www.td.gov.hk/en/traffic_notices/index_id_86237.html'
NOTICE_METRES_NORTH_OF_FORK = (80, 215)
ATTRIBUTE = re.compile(r'<td>([A-Z_]+)</td>\s*<td>(.*?)</td>')
SPEED = re.compile(r'(\d+) km/h')
SPEED_VALUES = {30, 70, 80, 100, 110}
NATHAN_ROAD_HALF_WIDTH = 10
NATHAN_SIDE_GEOMETRY_SHA256 = '1355ad2de42a6e3d06950d4a5906964d978813c542ddb486ce8d634e0a9371d2'
NATHAN_SIDE_IDS_SHA256 = 'a6f9b51f61c894d2781b839b7da0271154be727ca5686f99d543715af12c8740'


def road_inventory(data_dir, area):
    harbour = json.loads((data_dir / RUNTIME).read_bytes())['roads']
    sha_tin = json.loads((data_dir / 'sha-tin-roads.json').read_bytes())['roads']
    aliases = {row['properties']['source_id']: row['properties']['ROUTE_ID'] for row in
               json.loads((data_dir / 'cross-harbour-source.geojson').read_bytes())['features']}
    roads = {row['id']: row for row in effective_area_roads(harbour, area) + sha_tin}
    inventory = {}
    for ident, row in sorted(roads.items()):
        route_id = aliases[ident] if ident in aliases else ident.removeprefix('TD_')
        if not route_id.isascii() or not route_id.isdecimal() or route_id in inventory:
            raise ValueError(f'{ident} must have a unique government route ID')
        inventory[route_id] = ident, LineString([(point[0], point[-1]) for point in row['points']])
    return inventory


def archived_placemarks(path, expected_hash, name):
    with path.open('rb') as stream:
        if hashlib.file_digest(stream, 'sha256').hexdigest() != expected_hash:
            raise ValueError(f'Use the reviewed Hong Kong Transport Department {name} archive')
        stream.seek(0)
        with zipfile.ZipFile(stream) as archive, archive.open('doc.kml') as document:
            for _, element in ET.iterparse(document, events=('end',)):
                if element.tag != f"{{{NS['k']}}}Placemark":
                    continue
                props = dict(ATTRIBUTE.findall(element.findtext('k:description', '', NS)))
                yield props, element
                element.clear()


def paths_at(element):
    return [[[float(value) for value in word.split(',')] for word in line.text.split()]
            for line in element.findall('.//k:LineString/k:coordinates', NS)]


def nathan_side_route_ids(path, rows, lines):
    names = {row['name'] for row in rows}
    spatial = STRtree(lines)
    matches = [set() for _ in rows]
    for props, element in archived_placemarks(path, CENTERLINE_SHA256, 'CENTERLINE.kmz'):
        if props.get('ELEVATION') != '0' or props.get('STREET_ENAME') not in names:
            continue
        for part in paths_at(element):
            source = LineString([local(point) for point in part])
            for index in spatial.query(source, predicate='dwithin', distance=.1):
                if rows[index]['name'] == props['STREET_ENAME'] and source.buffer(.1).covers(lines[index]):
                    matches[index].add(int(props['ROUTE_ID']))
    if any(len(ids) != 1 for ids in matches):
        raise ValueError('Each Nathan side-road section must match one Transport Department centreline')
    return [ids.pop() for ids in matches]


def official_events(path, route_ids, nathan):
    records = []
    for props, element in archived_placemarks(path, ARCHIVE_SHA256, 'SPEED_LIMIT.kmz'):
        paths = paths_at(element)
        for part in paths:
            if nathan.distance(LineString([local(point) for point in part])) <= NATHAN_ROAD_HALF_WIDTH:
                raise ValueError('Nathan Road requires an explicit speed overlay for this archive')
        if props['ROAD_ROUTE_ID'] in route_ids:
            records.append({'type': 'Feature', 'properties': props,
                            'geometry': {'type': 'MultiLineString', 'coordinates': paths}})
    return records


def projected_events(road, records, strict=False):
    """Measure BOUND=0 events along the stored road points, independent of the signed drive direction."""
    tolerance = .1 if strict else 1
    spans = []
    for event in records:
        props = event['properties']
        speed = SPEED.fullmatch(props['SPEED_LIMIT'])
        if not speed or int(speed[1]) not in SPEED_VALUES or props['BOUND'] != '0':
            raise ValueError(f"Unsupported speed or directional restriction on {props['ROAD_ROUTE_ID']}")
        for part in event['geometry']['coordinates']:
            line = LineString([local(point) for point in part])
            start, end = sorted(road.project(Point(line.coords[i])) / road.length for i in (0, -1))
            # Both ends of an event around a whole loop lie on the same point.
            if road.is_closed and line.is_closed:
                start, end = 0, 1
            if not road.buffer(tolerance).covers(line) or abs((end-start)*road.length-line.length)>tolerance or start >= end:
                if strict:
                    raise ValueError(f"Speed event off the corresponding centreline on {props['ROAD_ROUTE_ID']}")
                return None
            if not strict:
                if start*road.length < .01:
                    start = 0
                if (1-end)*road.length < .01:
                    end = 1
            spans.append((round(start, 6), round(end, 6), int(speed[1])))
    return spans


def limit_ranges(events):
    if events is None:
        return [(0, 1, None)]
    edges = sorted({0, 1, *(fraction for start, end, _ in events for fraction in (start, end))})
    segments = []
    for start, end in zip(edges, edges[1:]):
        matching = {limit for a, b, limit in events if a <= start < b}
        limit = DEFAULT_LIMIT
        if matching:
            limit = matching.pop() if len(matching) == 1 else None
        if segments and segments[-1][2] == limit:
            segments[-1] = (segments[-1][0], end, limit)
        else:
            segments.append((start, end, limit))
    return segments


def compiled_speed_limits(features, records, inventory, side_ids, side_lines, *, ching_cheung):
    # Pin the full government extract for each road edition, including offline rebuilds.
    if ching_cheung:
        events_sha256 = CHING_CHEUNG_MAP_EVENTS_SHA256
    elif any(ident.removeprefix('TD_') in inventory for ident in BEACON_HILL_ROADS):
        events_sha256 = BEACON_HILL_MAP_EVENTS_SHA256
    elif {'8316', '8659'}.intersection(inventory):
        events_sha256 = SHAM_SHUI_PO_MAP_EVENTS_SHA256
    else:
        events_sha256 = MAP_EVENTS_SHA256
    if payload_sha256(records) != events_sha256:
        raise ValueError('The archived map speed events differ from the reviewed extract')
    sha_tin_records = [record for record in records if 'TD_' + record['properties']['ROAD_ROUTE_ID'] in SOURCE_IDS]
    if payload_sha256(features) != SOURCE_FEATURES_SHA256 or payload_sha256(sha_tin_records) != SHA_TIN_EVENTS_SHA256:
        raise ValueError('Sha Tin speed events or centrelines differ from the reviewed extracts')
    geometry = {row['properties']['source_id']: LineString([local(point) for point in row['geometry']['coordinates']])
                for row in features}
    if geometry.keys() != SOURCE_IDS:
        raise ValueError('Sha Tin speed coverage must follow the complete signed road inventory')

    by_route = defaultdict(list)
    for event in records:
        by_route[event['properties']['ROAD_ROUTE_ID']].append(event)
    regulated = {ident: projected_events(geometry.get(ident, road), by_route.get(route_id, ()), ident in SOURCE_IDS)
                 for route_id, (ident, road) in inventory.items()}

    # The April works notice names the normal 70 limit farther toward the slip
    # than the November event. Avoid inferring a current posting in the gap.
    outlet = geometry[SOUTH_OUTLET]
    if outlet.coords[-1] != geometry[WESTBOUND_SLIP].coords[0]:
        raise ValueError('The Sha Tin speed notice no longer matches the westbound slip fork')
    _, archived_end, _ = regulated[SOUTH_OUTLET][0]
    notice_end = round(1 - NOTICE_METRES_NORTH_OF_FORK[0] / outlet.length, 6)
    if not archived_end < notice_end < 1:
        raise ValueError('The archived speed event and reviewed notice gap have changed')
    regulated[SOUTH_OUTLET].append((archived_end, notice_end, None))

    roads = {ident: limit_ranges(events) for ident, events in regulated.items()}
    side_roads = [limit_ranges(projected_events(line, by_route.get(str(route_id), ())))
                  for route_id, line in zip(side_ids, side_lines)]

    metadata = {
        'version': 3,
        'provider': 'Hong Kong Transport Department',
        'speed_limit_archive_url': ARCHIVE_URL,
        'speed_limit_archive_sha256': ARCHIVE_SHA256,
        'speed_limit_archive_last_modified': '2026-11-19T03:39:21Z',
        'official_speed_events_sha256': events_sha256,
        'centerline_features_sha256': SOURCE_FEATURES_SHA256,
        'source_crs': 'EPSG:4326',
        'default_limit_kmh': DEFAULT_LIMIT,
        'default_limit_source': DEFAULT_LIMIT_SOURCE,
        'nathan_road_limit_kmh': DEFAULT_LIMIT,
        'nathan_side_geometry_sha256': NATHAN_SIDE_GEOMETRY_SHA256,
        'nathan_side_centerline_archive_url': SOURCE,
        'nathan_side_centerline_archive_sha256': CENTERLINE_SHA256,
        'nathan_side_route_ids_sha256': NATHAN_SIDE_IDS_SHA256,
        'coverage': ('Road Traffic Ordinance Cap. 374 section 40 sets a 50 km/h default. '
                     'Archived events replace it on their measured portion of the corresponding road. '
                     'The table covers the runtime Transport Department roads, including the Sha Tin drive and Nathan Road side sections. '
                     'The HUD omits a badge on unverified roads and where sources conflict.'),
        'unverified_interval': {
            'road_id': SOUTH_OUTLET, 'start_fraction': archived_end, 'end_fraction': notice_end,
            'notice_url': SOUTH_OUTLET_NOTICE, 'junction_slip_road_id': WESTBOUND_SLIP,
            'notice_approx_metres_north_of_fork': NOTICE_METRES_NORTH_OF_FORK,
            'works_period_hkt': ['2026-04-29T00:30:00+08:00', '2026-04-29T03:00:00+08:00'],
            'notice_temporary_limit_kmh': 50, 'notice_existing_limit_kmh': 70,
            'archive_speed_event_id': 7701,
        },
        'ranges': '[start fraction, end fraction, km/h or null if unverified] in digitized centreline order',
    }
    return {'metadata': metadata, 'official_events': records, 'roads': roads,
            'nathan_side_route_ids': side_ids, 'nathan_side_roads': side_roads}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('archive', nargs='?', type=Path, help='Reviewed Transport Department SPEED_LIMIT.kmz')
    parser.add_argument('--centerline', type=Path, help='Reviewed CENTERLINE.kmz for the Nathan side roads')
    parser.add_argument('--data-dir', type=Path, default=DATA)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    path = args.data_dir / OUTPUT_NAME
    with harbour_publication_lock(args.data_dir):
        current = path.read_bytes() if path.exists() else None
        previous = json.loads(current) if current else {}
        if not args.archive and current is None:
            parser.error('An official SPEED_LIMIT.kmz is required to initialize the extract')
        nathan = json.loads((args.data_dir / 'nathan-road.json').read_bytes())
        side_rows = nathan['side_roads']
        if payload_sha256(side_rows) != NATHAN_SIDE_GEOMETRY_SHA256:
            raise ValueError('The Nathan side-road geometry differs from the reviewed source')
        side_lines = [LineString(row['points']) for row in side_rows]
        side_ids = nathan_side_route_ids(args.centerline, side_rows, side_lines) if args.centerline else previous.get('nathan_side_route_ids')
        if side_ids is None:
            parser.error('An official CENTERLINE.kmz is required to initialize the Nathan side-road matches')
        if len(side_ids) != len(side_lines) or payload_sha256(side_ids) != NATHAN_SIDE_IDS_SHA256:
            raise ValueError('The Nathan side-road government IDs differ from the reviewed extract')
        _, area, _ = read_area_roads_locked(args.data_dir)
        inventory = road_inventory(args.data_dir, area)
        route_ids = set(inventory) | {str(route_id) for route_id in side_ids}
        records = official_events(args.archive, route_ids, LineString(nathan['road_points'])) if args.archive else previous['official_events']
        features = json.loads((args.data_dir / SOURCE_NAME).read_bytes())['features']
        compiled = compiled_speed_limits(features, records, inventory, side_ids, side_lines,
                                         ching_cheung=area['metadata'].get('ching_cheung_westbound') is True)
        output = encode(compiled)
        if current != output.encode():
            if args.check:
                raise ValueError('The bundled Sha Tin speed limits differ from the reviewed compilation')
            publish_harbour([(path, output)])
    print(f'ANTILA_SHA_TIN_SPEED_LIMITS_OK: {len(compiled["roads"])} harbour roads, {len(side_ids)} Nathan side roads, {len(records)} official events')


if __name__ == '__main__':
    main()
