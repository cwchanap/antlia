"""Compile official Sha Tin hillside context into the game's local coordinates."""

import argparse
import gzip
from hashlib import sha256
import json
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.parse import urlencode

from shapely import get_parts, make_valid, set_precision, union_all
from shapely.geometry import LineString, Polygon, box

from import_map import ORIGIN, local


DATA = Path(__file__).resolve().parents[1] / 'Data'
SURVEY = DATA / 'sha-tin-landscape-survey.json.gz'
SURVEY_SHA256 = '178d720c6f3eb5036585f896c64d330ed120b2275e1515fadee388ae651515f1'
BOUNDS = (-1600, -10200, 5900, -5100)
WINDOW = box(*BOUNDS)
RIVER_BOUNDS = (-1600, -11264, 5900, -5100)
RIVER_WINDOW = box(*RIVER_BOUNDS)
CEDD = 'https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer'
AFCD = 'https://portal.csdi.gov.hk/server/services/common'
PARKS = {
    'KS': (2, 'Kam Shan Country Park'),
    'LR': (8, 'Lion Rock Country Park'),
    'MOS': (18, 'Ma On Shan Country Park'),
    'SM': (23, 'Shing Mun Country Park'),
}
TRAILS = {
    'mc_4': (68, 'MacLehose Trail Section 4'),
    'mc_5': (69, 'MacLehose Trail Section 5'),
    'nat_9': (88, 'Hung Mui Kuk Nature Trail'),
    'oth_52': (122, 'Lion Rock Historic Walk'),
    'ws_4': (135, 'Wilson Trail Section 4'),
    'ws_5': (136, 'Wilson Trail Section 5'),
}
WATER_IDS = (41875, 43528, 43529)


def cedd_query(layer, params):
    return f'{CEDD}/{layer}/query?' + urlencode({**params, 'f': 'json', 'returnGeometry': 'true', 'outSR': 4326})


SOURCES = {
    'country_parks': (
        'park-517-json.response',
        cedd_query(517, {'where': '1=1', 'geometry': '833809,823322,842873,829081',
                         'geometryType': 'esriGeometryEnvelope', 'inSR': 2326,
                         'spatialRel': 'esriSpatialRelIntersects', 'outFields': 'OBJECTID,CODE,NAME,C_NAME,COMP_AREA'}),
        '6a5f8f2e4faaca90ffcd05f7bd790c1531b95a13fd6bea5dee5258bf8d584822',
    ),
    'hydrography': (
        'hydro-408-json.response',
        cedd_query(408, {'where': 'OBJECTID IN (41875,43523,43528,43529,43527,27802,28510,27177,29866,31730,42573,28078,41849,42330,31673,28171,29715)',
                         'outFields': 'OBJECTID,HYDROPOLYGONID,HYDROPOLYGONTYPE,STATUS,SHAPE_Area'}),
        '06965e861783e5152285781e0d9dc601b3bacca9bcbb6f3bccfe618a2b74557a',
    ),
    'trails': (
        'afcd-trail.response',
        f'{AFCD}/afcd_rcd_1665568199103_4360/MapServer/WFSServer?' + urlencode({
            'request': 'GetFeature', 'service': 'WFS', 'version': '2.0.0',
            'typeNames': 'csdi:HikingTrails_HikingTrails_Ext_GDB', 'outputFormat': 'GEOJSON', 'srsName': 'EPSG:4326',
        }),
        'b9b302a2084355b865b8fae168cf03db5872ccac4b0b253c5b5c397b433b192a',
    ),
}


def surveyed_polygon(rings):
    # ArcGIS exterior rings reverse orientation after converting northing to game Z.
    polygons = [Polygon([local(point) for point in ring]) for ring in rings]
    shells = [part for part in polygons if part.exterior.is_ccw]
    holes = [part for part in polygons if not part.exterior.is_ccw]
    if not shells or any(not any(shell.covers(hole.representative_point()) for shell in shells) for hole in holes):
        raise ValueError('The source polygon has an exterior ring or hole out of place')
    owners = [min((i for i, shell in enumerate(shells) if shell.covers(hole.representative_point())),
                  key=lambda i: shells[i].area) for hole in holes]
    return union_all([make_valid(Polygon(shell.exterior, [hole.exterior for owner, hole in zip(owners, holes) if owner == i]))
                      for i, shell in enumerate(shells)])


def coordinates(sequence):
    return [[round(x, 2), round(z, 2)] for x, z in sequence]


def clipped_rings(geometry, window=WINDOW):
    clipped = set_precision(geometry.intersection(window), .01)
    return [[coordinates(ring.coords) for ring in (part.exterior, *part.interiors)]
            for part in get_parts(clipped) if part.geom_type == 'Polygon']


def build(archives):
    parks = []
    for feature in archives['country_parks']['features']:
        attrs = feature['attributes']
        code = attrs['CODE']
        if code not in PARKS:
            continue
        object_id, name = PARKS[code]
        if attrs['OBJECTID'] != object_id or attrs['NAME'] != name.upper():
            raise ValueError(f'Mismatched country park {code}')
        rings = clipped_rings(surveyed_polygon(feature['geometry']['rings']))
        parks.append({'id': code, 'object_id': object_id, 'name': name, 'rings': rings})

    water = []
    for feature in archives['hydrography']['features']:
        attrs = feature['attributes']
        object_id = attrs['OBJECTID']
        if object_id not in WATER_IDS:
            continue
        kind = attrs['HYDROPOLYGONTYPE']
        if attrs['STATUS'] != 'E' or kind != ('CHA' if object_id == 41875 else 'RES'):
            raise ValueError(f'Mismatched existing water survey row {object_id}')
        rings = clipped_rings(surveyed_polygon(feature['geometry']['rings']), RIVER_WINDOW if kind == 'CHA' else WINDOW)
        row = {'id': str(attrs['HYDROPOLYGONID']), 'object_id': object_id, 'kind': kind, 'rings': rings}
        if kind == 'CHA':
            row['name'] = 'Shing Mun River Channel'
        water.append(row)

    trails = []
    for feature in archives['trails']['features']:
        attrs = feature['properties']
        ident = attrs['TRAIL_ID']
        if ident not in TRAILS:
            continue
        object_id, name = TRAILS[ident]
        if attrs['OBJECTID'] != object_id or feature['geometry']['type'] != 'MultiLineString':
            raise ValueError(f'Mismatched hiking trail {ident}')
        segments = [LineString([local(point) for point in coords]).intersection(WINDOW)
                    for coords in feature['geometry']['coordinates']]
        paths = [coordinates(part.simplify(.35).coords) for segment in segments for part in get_parts(segment)
                 if part.geom_type == 'LineString' and part.length > .1]
        trails.append({'id': ident, 'object_id': object_id, 'name': name, 'paths': paths})

    inventories = ((parks, PARKS, 'rings', 'id'), (water, WATER_IDS, 'rings', 'object_id'), (trails, TRAILS, 'paths', 'id'))
    for rows, expected, field, key in inventories:
        ids = [row[key] for row in rows]
        if len(rows) != len(expected) or set(ids) != set(expected) or any(not row[field] for row in rows):
            raise ValueError(f'Unexpected Sha Tin landscape inventory for {field}')

    return {
        'metadata': {'version': 1, 'bounds_m': RIVER_BOUNDS, 'origin_wgs84': ORIGIN, 'survey_sha256': SURVEY_SHA256,
                     'coordinate_precision_m': .01, 'trail_simplification_m': .35,
                     'sources': {label: {'url': url, 'sha256': digest} for label, (_, url, digest) in SOURCES.items()}},
        'country_parks': sorted(parks, key=lambda park: park['id']),
        'hydrography': sorted(water, key=lambda row: row['object_id']),
        'trails': sorted(trails, key=lambda trail: trail['id']),
    }


def select_survey(source_dir):
    archives = {}
    for label, (filename, _, digest) in SOURCES.items():
        payload = (source_dir / filename).read_bytes()
        if sha256(payload).hexdigest() != digest:
            raise ValueError(f'{label} no longer matches the reviewed government source receipt')
        archives[label] = json.loads(payload)
    return {
        'country_parks': {'features': [row for row in archives['country_parks']['features'] if row['attributes']['CODE'] in PARKS]},
        'hydrography': {'features': [row for row in archives['hydrography']['features'] if row['attributes']['OBJECTID'] in WATER_IDS]},
        'trails': {'features': [row for row in archives['trails']['features'] if row['properties']['TRAIL_ID'] in TRAILS]},
    }


def encode(value):
    return (json.dumps(value, ensure_ascii=False, separators=(',', ':')) + '\n').encode()


def replace(path, payload):
    with TemporaryDirectory(dir=path.parent) as directory:
        stage = Path(directory) / path.name
        stage.write_bytes(payload)
        stage.replace(path)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source-dir', type=Path, help='read the reviewed response files from this directory')
    parser.add_argument('--survey', type=Path, default=SURVEY, help='location of the compact selected survey archive')
    parser.add_argument('--pack-survey', action='store_true', help='also write the selected survey from the reviewed responses')
    parser.add_argument('--output', type=Path, default=DATA / 'sha-tin-landscape.json')
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    if args.pack_survey and (args.source_dir is None or args.check):
        parser.error('--pack-survey requires --source-dir and writes its outputs')
    survey = encode(select_survey(args.source_dir)) if args.source_dir else gzip.decompress(args.survey.read_bytes())
    if sha256(survey).hexdigest() != SURVEY_SHA256:
        raise ValueError('Sha Tin landscape survey differs from the pinned selection')
    layout = build(json.loads(survey))
    payload = encode(layout)
    if args.pack_survey:
        replace(args.survey, gzip.compress(survey, mtime=0))
    if args.check:
        if args.output.read_bytes() != payload:
            raise ValueError('The bundled Sha Tin landscape differs from the reviewed government sources')
    else:
        replace(args.output, payload)
    print(f'ANTILA_SHA_TIN_LANDSCAPE_OK: {len(layout["country_parks"])} country parks, '
          f'{len(layout["hydrography"])} water polygons, {len(layout["trails"])} hiking trails')


if __name__ == '__main__':
    main()
