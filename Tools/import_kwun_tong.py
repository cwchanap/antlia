"""Append the reviewed Kwun Tong surface corridor to the committed harbour map."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re
import xml.etree.ElementTree as ET
import zipfile

from shapely import constrained_delaunay_triangles, union_all
from shapely.geometry import LineString, Polygon

from export_runtime_harbour import decode as decode_harbour, encode as encode_runtime_harbour, harbour_publication_lock
from import_map import NS, local
from import_tunnel import WONG_TAI_SIN_CENTERLINE_SHA256, publish_harbour
from import_kwun_tong_town_terrain import LAND_KEY, TOWN_KEY
from kwun_tong_roads import EDITION_KEY, ITINERARIES, RETURN_SOURCE_IDS, SOURCE_FEATURES_SHA256, SOURCE_IDS, WIDTHS

DATA = Path(__file__).resolve().parents[1] / 'Data'
SOURCE = 'cross-harbour-source.geojson'
HARBOUR = 'cross-harbour.json'
RUNTIME = 'cross-harbour-runtime.json'
BASE_ROAD_COUNT = 7651
BASE_ROUTE_COUNT = 20
BASE_SURFACE_COUNT = 295068
# Published Sham Shui Po and Wong Tai Sin release, commit 314c73b.
BASE_SOURCE_SHA256 = '3ee1497e9d3d4e68379408f5d7137a621736ce11d0dd2c60ceaab8a52d891be3'
BASE_HARBOUR_SHA256 = 'ac32010c45cc4e6fa2819fe242363a7c003f78fa8c79a00ecdace55e72e902de'
DEFAULT_WIDTH_M = 12.0


def encode(value):
    return json.dumps(value, ensure_ascii=False, separators=(',', ':'), allow_nan=False)


def payload_sha256(value):
    return hashlib.sha256(encode(value).encode('utf-8')).hexdigest()


def routes_inventory(itineraries=ITINERARIES):
    return [{'name': name, 'source_ids': list(members)} for name, members in itineraries]


def edition_marker():
    from check_wong_tai_sin_district import TURN_SHA256

    return {
        'previous_road_count': BASE_ROAD_COUNT,
        'previous_route_count': BASE_ROUTE_COUNT,
        'previous_surface_triangle_count': BASE_SURFACE_COUNT,
        'source_ids': list(SOURCE_IDS),
        'source_features_sha256': SOURCE_FEATURES_SHA256,
        'centerline_archive_sha256': WONG_TAI_SIN_CENTERLINE_SHA256,
        'turn_archive_sha256': TURN_SHA256,
        'default_carriageway_width_m': DEFAULT_WIDTH_M,
        'carriageway_widths_m': WIDTHS,
        'routes': routes_inventory(),
        'return_source_ids': list(RETURN_SOURCE_IDS),
    }


def require_predecessor(source, harbour):
    if payload_sha256(source) != BASE_SOURCE_SHA256 or payload_sha256(harbour) != BASE_HARBOUR_SHA256:
        raise ValueError('Kwun Tong requires the unchanged 7,651-road, 20-drive harbour release')


def verify_source_rows(features, expected=SOURCE_FEATURES_SHA256):
    if payload_sha256(features) != expected:
        raise ValueError('The Kwun Tong source rows differ from the reviewed Transport Department records')


def kwun_tong_baseline(source, harbour):
    """Verify a Kwun Tong edition and recover the exact earlier audit input."""
    if (TOWN_KEY in source['metadata'] or TOWN_KEY in harbour['metadata'] or LAND_KEY in harbour):
        from import_kwun_tong_town import town_baseline

        source, harbour = town_baseline(source, harbour)
    source_metadata = dict(source['metadata'])
    map_metadata = dict(harbour['metadata'])
    if EDITION_KEY not in source_metadata and EDITION_KEY not in map_metadata:
        return source, harbour
    expected_marker = edition_marker()
    if source_metadata.pop(EDITION_KEY, None) != expected_marker or map_metadata.pop(EDITION_KEY, None) != expected_marker:
        raise ValueError('The Kwun Tong corridor marker differs between packages or from the reviewed inventory')
    verify_source_rows(source['features'][BASE_ROAD_COUNT:])
    if [road['id'] for road in harbour['roads'][BASE_ROAD_COUNT:]] != list(SOURCE_IDS):
        raise ValueError('Kwun Tong sampled roads differ from the reviewed source inventory')
    routes = harbour['routes'][BASE_ROUTE_COUNT:]
    if [{key: route[key] for key in ('name', 'source_ids')} for route in routes] != routes_inventory():
        raise ValueError('Kwun Tong drives differ from the reviewed signed itineraries')
    earlier_source = dict(source, metadata=source_metadata, features=source['features'][:BASE_ROAD_COUNT])
    earlier_map = dict(harbour, metadata=map_metadata, roads=harbour['roads'][:BASE_ROAD_COUNT],
                       routes=harbour['routes'][:BASE_ROUTE_COUNT], surface_triangles=harbour['surface_triangles'][:BASE_SURFACE_COUNT])
    require_predecessor(earlier_source, earlier_map)
    return earlier_source, earlier_map


def extract_td_features(path, source_ids):
    """Read selected WGS84 centreline records in the reviewed archive's order."""
    features = []
    wanted = set(source_ids)
    pattern = re.compile(r'<td>([A-Z_]+)</td>\s*<td>(.*?)</td>')
    with path.open('rb') as stream:
        source_hash = hashlib.file_digest(stream, 'sha256').hexdigest()
        if source_hash != WONG_TAI_SIN_CENTERLINE_SHA256:
            raise ValueError('Use the reviewed WGS84 Transport Department centreline archive')
        stream.seek(0)
        with zipfile.ZipFile(stream) as archive, archive.open('doc.kml') as document:
            for _, element in ET.iterparse(document, events=('end',)):
                if element.tag != f"{{{NS['k']}}}Placemark":
                    continue
                props = dict(pattern.findall(element.findtext('k:description', '', NS)))
                ident = 'TD_' + props['ROUTE_ID']
                if ident in wanted:
                    words = element.findtext('.//k:coordinates', '', NS).split()
                    features.append({'type': 'Feature', 'properties': dict(props, source_id=ident, source_sha256=source_hash),
                                     'geometry': {'type': 'LineString', 'coordinates': [list(map(float, w.split(','))) for w in words]}})
                element.clear()
    extracted_ids = [feature['properties']['source_id'] for feature in features]
    if len(extracted_ids) != len(wanted) or set(extracted_ids) != wanted:
        raise ValueError('The selected Transport Department centreline inventory is incomplete or contains duplicates')
    return features


def official_features(path, source_ids=SOURCE_IDS, expected=SOURCE_FEATURES_SHA256):
    features = extract_td_features(path, source_ids)
    if [feature['properties']['source_id'] for feature in features] != list(source_ids):
        raise ValueError('The official Kwun Tong source order or inventory changed')
    verify_source_rows(features, expected)
    return features


def nearby_triangles(triangles, bounds):
    west, north, east, south = bounds
    return union_all([Polygon(points) for points in triangles
                      if min(p[0] for p in points) <= east and max(p[0] for p in points) >= west
                      and min(p[1] for p in points) <= south and max(p[1] for p in points) >= north])


def sample_surface_road(feature, width, *, profiled=False):
    props = feature['properties']
    ident = props['source_id']
    levels = ('-1', '0', '1') if profiled else ('0',)
    if props['ELEVATION'] not in levels or props['TRAVEL_DIRECTION'] not in ('1', '2', '3'):
        raise ValueError(f'{ident} has an unsupported surveyed road level or direction')
    line = LineString([local(point) for point in feature['geometry']['coordinates']])
    stops = [min(i * 4, line.length) for i in range(math.ceil(line.length / 4) + 1)]
    points = [[round(x, 4), 0, round(z, 4),] for x, z in (line.interpolate(d).coords[0] for d in stops)]
    road = {'id': ident, 'name': props['STREET_ENAME'], 'tunnel': False, 'ramp': False,
            'elevated': False, 'source_level': int(props['ELEVATION']), 'width': width, 'points': points}
    return road, line


def assemble_corridor(source, harbour, features, edition_key, marker, turns=None, *,
                      turn_label='ANTILA_KWUN_TONG_TURN_SOURCE_OK', connecting_paths=(), deck_roads=None,
                      underpass_roads=None, reversed_digitization=()):
    from check_wong_tai_sin_district import check_turns, drive_points

    added_roads = []
    surface_roads = []
    raw_corridors = []
    sampled_corridors = []
    profiled_roads = {**(deck_roads or {}), **(underpass_roads or {})}
    for feature in features:
        ident = feature['properties']['source_id']
        if ident in profiled_roads:
            added_roads.append(profiled_roads[ident])
            continue
        width = marker['carriageway_widths_m'].get(ident, DEFAULT_WIDTH_M)
        road, line = sample_surface_road(feature, width)
        raw_corridors.append(line.buffer(width / 2 + .05))
        sampled_corridors.append(LineString([(x, z) for x, _, z in road['points']]).buffer(width / 2))
        added_roads.append(road)
        surface_roads.append(road)

    asphalt = union_all(sampled_corridors)
    ground = nearby_triangles(harbour['ground_triangles'], union_all(raw_corridors).bounds)
    for road, raw, sampled in zip(surface_roads, raw_corridors, sampled_corridors):
        if raw.difference(ground).area > .01 or sampled.difference(ground).area > .01:
            raise ValueError(f"{road['id']} does not fit the existing surveyed ground")
    existing_surface = nearby_triangles(harbour['surface_triangles'], asphalt.bounds)
    surface_patch = asphalt.difference(existing_surface)
    faces = constrained_delaunay_triangles(surface_patch).geoms
    if abs(sum(face.area for face in faces) - surface_patch.area) > .01:
        raise ValueError('The added carriageways were not completely triangulated')
    patch = [[list(point) for point in face.exterior.coords[:3]] for face in faces]

    all_roads = harbour['roads'] + added_roads
    all_features = source['features'] + features
    roads_by_id = {road['id']: road for road in all_roads}
    features_by_id = {feature['properties']['source_id']: feature for feature in all_features}
    if len(roads_by_id) != len(all_roads) or len(features_by_id) != len(all_features):
        raise ValueError('An added Transport Department source ID overlaps the retained road inventory')
    added_routes = []
    turn_paths = []
    for itinerary in marker['routes']:
        points, turn_ids = drive_points(roads_by_id, features_by_id, itinerary['source_ids'])
        added_routes.append(dict(itinerary, points=points))
        turn_paths.append(turn_ids)
    if return_sources := marker.get('return_source_ids'):
        if added_routes[0]['source_ids'][-1] != return_sources[0]:
            raise ValueError('The Kwun Tong return must begin on the last signed section of the outward drive')
        _, return_turn_ids = drive_points(roads_by_id, features_by_id, return_sources)
        # Check restrictions that span the point where the outward drive meets the return.
        turn_paths[0].extend(return_turn_ids[1:])
    for members in connecting_paths:
        uses_deck = deck_roads and any(member.lstrip('-') in deck_roads for member in members)
        _, turn_ids = drive_points(roads_by_id, features_by_id, members, surface_only=not uses_deck,
                                   reviewed_tunnels=underpass_roads or (), reversed_digitization=reversed_digitization)
        turn_paths.append(turn_ids)
    if turns:
        check_turns(turns, *turn_paths, label=turn_label)
    new_source = dict(source, metadata=dict(source['metadata'], **{edition_key: marker}), features=all_features)
    new_map = dict(harbour, metadata=dict(harbour['metadata'], **{edition_key: marker}), roads=all_roads,
                   routes=harbour['routes'] + added_routes, surface_triangles=harbour['surface_triangles'] + patch)
    return new_source, new_map


def assemble(source, harbour, features, turns=None):
    return assemble_corridor(source, harbour, features, EDITION_KEY, edition_marker(), turns)


def read_harbour_payloads(data_path):
    source = (data_path / SOURCE).read_bytes()
    harbour = (data_path / HARBOUR).read_bytes()
    try:
        runtime = (data_path / RUNTIME).read_bytes()
    except FileNotFoundError:
        runtime = None
    return source, harbour, runtime


def read_harbour(data_path):
    source, harbour, runtime = read_harbour_payloads(data_path)
    harbour = decode_harbour(harbour)
    if runtime != encode_runtime_harbour(harbour).encode('utf-8'):
        raise ValueError('The compact runtime map differs from canonical harbour data')
    return decode_harbour(source), harbour


def replay_harbour(data_path, edition_key, prior_road_count, baseline, validate_predecessor, regenerate,
                   *, additional_outputs=None):
    with harbour_publication_lock(data_path):
        original_source, original_map, runtime = read_harbour_payloads(data_path)
        source = decode_harbour(original_source)
        harbour = decode_harbour(original_map)
        source_installed = edition_key in source['metadata']
        map_installed = edition_key in harbour['metadata']
        preceding_source = source
        if source_installed and not map_installed:
            # Source is replaced first. Validate its complete retained prefix as the predecessor.
            metadata = dict(source['metadata'])
            del metadata[edition_key]
            preceding_source = dict(source, metadata=metadata, features=source['features'][:prior_road_count])
        earlier_source, earlier_map = baseline(preceding_source, harbour)
        if earlier_map is harbour:
            validate_predecessor(earlier_source, earlier_map)
        current_runtime = encode_runtime_harbour(harbour).encode('utf-8')
        if runtime is not None and runtime != current_runtime:
            if not map_installed or runtime != encode_runtime_harbour(earlier_map).encode('utf-8'):
                raise ValueError('The compact runtime map differs from both reviewed map editions')

        new_source, new_map = regenerate(earlier_source, earlier_map)
        source_payload = encode(new_source)
        map_payload = encode(new_map)
        runtime_payload = encode_runtime_harbour(new_map)
        # JSON types matter to the runtime. In Python, False and 0 compare equal.
        if ((source_installed and encode(source) != source_payload)
                or (map_installed and encode(harbour) != map_payload)):
            raise ValueError('The installed Kwun Tong source or map differs from the official replay')
        # Recreate a missing projection and normalize formatting after authenticating the authored inputs.
        pending = [(data_path / filename, payload) for filename, payload, original in (
            (SOURCE, source_payload, original_source), (HARBOUR, map_payload, original_map),
            (RUNTIME, runtime_payload, runtime),
        ) if payload.encode('utf-8') != original]
        if additional_outputs is not None:
            for name, payload in additional_outputs(new_map):
                path = data_path / name
                if not path.is_file() or path.read_bytes() != payload.encode('utf-8'):
                    pending.append((path, payload))
        if pending:
            publish_harbour(pending)
        return new_map


def replay_baseline(source, harbour):
    if TOWN_KEY in source['metadata'] or TOWN_KEY in harbour['metadata'] or LAND_KEY in harbour:
        raise ValueError('Use Tools/import_kwun_tong_town.py to rebuild the Kwun Tong town-centre extension')
    return kwun_tong_baseline(source, harbour)


def build(centerline, turns, data_path=DATA):
    def regenerate(source, harbour):
        return assemble(source, harbour, official_features(centerline), turns)

    new_map = replay_harbour(data_path, EDITION_KEY, BASE_ROAD_COUNT, replay_baseline, require_predecessor, regenerate)
    print(f'ANTILA_KWUN_TONG_DATA_OK: {len(new_map["roads"]):,} road sections, {len(new_map["routes"])} drives')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('centerline', type=Path, help='Reviewed Transport Department CENTERLINE.kmz')
    parser.add_argument('--turn-archive', type=Path, required=True, help='Reviewed Transport Department TURN.kmz')
    parser.add_argument('--data', type=Path, default=DATA, help='Directory containing the harbour triplet')
    args = parser.parse_args()
    build(args.centerline, args.turn_archive, args.data)
