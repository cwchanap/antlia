"""Compile the reviewed Lion Rock Tunnel connection to the Tai Wai roundabout."""

import argparse
import json
import math
from itertools import pairwise
from pathlib import Path

from check_wong_tai_sin_district import CENTERLINE_SHA256, TURN_SHA256, check_turns
from export_runtime_harbour import harbour_publication_lock
from import_kwun_tong import DATA, RUNTIME, encode, extract_td_features, payload_sha256, sample_surface_road
from import_map import SOURCE
from import_tunnel import publish_harbour

SOURCE_NAME = 'sha-tin-road-source.geojson'
ROADS_NAME = 'sha-tin-roads.json'
SOURCE_FEATURES_SHA256 = '97a8df08cd2ae034a5cc150ce69ec9c7979302faaf6385346ed3cf04578a4129'
TURN_URL = 'https://static.data.gov.hk/td/road-network-v2/TURN.kmz'
RETAINED_JOINS = ('TD_107776', 'TD_107767', 'TD_107792')
BORES = {'TD_107936', 'TD_107937'}
WIDTHS = {'TD_107791': 10.0, 'TD_107936': 10.5, 'TD_107937': 10.5}

# The northbound path ends at a shared point on the Che Kung Miu Road roundabout.
# The next signed section starts the return without retracing a one-way road.
NORTHBOUND = (
    'TD_107776', 'TD_107791', 'TD_107936', 'TD_164284', 'TD_261329', 'TD_285595',
    'TD_285596', 'TD_59485', 'TD_59027', 'TD_58552', 'TD_64501', '-TD_56952',
    '-TD_59081', 'TD_59506', 'TD_57201', 'TD_57238', '-TD_57695', 'TD_56943',
    'TD_56951', 'TD_57381', '-TD_59971', '-TD_59072', 'TD_59507', 'TD_58563', 'TD_59038',
)
SOUTHBOUND = (
    'TD_59041', 'TD_57663', 'TD_57207', 'TD_57689', 'TD_58562', 'TD_59072', 'TD_59971',
    'TD_59197', 'TD_61350', 'TD_56942', 'TD_57695', '-TD_57238', 'TD_58094', 'TD_56784',
    'TD_60375', 'TD_285602', 'TD_59208', 'TD_107937', 'TD_107772', 'TD_107767', 'TD_107792',
)
CONNECTION = NORTHBOUND + SOUTHBOUND
SOURCE_IDS = {road.lstrip('-') for road in CONNECTION}


def compile_roads(features, retained_roads):
    if payload_sha256(features) != SOURCE_FEATURES_SHA256:
        raise ValueError('The Lion Rock centreline extract differs from the reviewed Transport Department records')

    selected = {feature['properties']['source_id']: feature for feature in features}
    retained = {road['id']: road for road in retained_roads if road['id'] in SOURCE_IDS}
    if selected.keys() != SOURCE_IDS or retained.keys() != set(RETAINED_JOINS):
        raise ValueError('The Lion Rock road inventory lacks its reviewed Lung Cheung Road connections')

    # Widths fit the game bus and modeled shoulders. The south approach clears
    # retained LandsD building 281781. TD supplies relative levels and XY only.
    sampled = {}
    for ident, feature in selected.items():
        width = WIDTHS.get(ident, 12.0)
        road, _ = sample_surface_road(feature, width, profiled=True)
        if (road['source_level'] == -1) != (ident in BORES):
            raise ValueError(f'{ident} differs from the reviewed Lion Rock bore inventory')
        points = [(x, z) for x, _, z in road['points']]
        if any(a == b for a, b in pairwise(points)):
            raise ValueError(f'{ident} has a repeated sampled centreline point')
        sampled[ident] = {'id': ident, 'name': road['name'], 'width': width,
                          'source_level': road['source_level'], 'tunnel': ident in BORES, 'points': points}

    for ident, road in retained.items():
        alignment = sampled[ident]['points']
        if (road['tunnel'] or road['elevated'] or len(road['points']) != len(alignment)
                or not all(math.dist(point, (x, 0, z)) <= .12
                           for point, (x, z) in zip(road['points'], alignment))):
            raise ValueError(f'{ident} no longer matches the reviewed Lung Cheung Road anchor')

    endpoints = []
    for member in CONNECTION:
        reverse = member.startswith('-')
        ident = member.lstrip('-')
        direction = selected[ident]['properties']['TRAVEL_DIRECTION']
        if direction not in (('1', '2') if reverse else ('1', '3')):
            raise ValueError(f'{member} runs against the official travel direction')
        start, end = (sampled[ident]['points'][i] for i in ((-1, 0) if reverse else (0, -1)))
        endpoints.append((start, end))
    if any(math.dist(a[1], b[0]) > .12 for a, b in pairwise(endpoints)):
        raise ValueError('The Lion Rock itinerary must have continuous signed junctions')

    roads = [road for ident, road in sampled.items() if ident not in retained]
    metadata = {'version': 1, 'centerline_url': SOURCE, 'centerline_archive_sha256': CENTERLINE_SHA256,
                'turn_url': TURN_URL, 'turn_archive_sha256': TURN_SHA256,
                'source_features_sha256': SOURCE_FEATURES_SHA256, 'retained_join_ids': RETAINED_JOINS,
                'connection_path': CONNECTION}
    source = {'type': 'FeatureCollection', 'metadata': metadata, 'features': features}
    package = {'metadata': metadata, 'roads': roads, 'physical_drive_paths': (NORTHBOUND, SOUTHBOUND)}
    return source, package


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('centerline', nargs='?', type=Path)
    parser.add_argument('--turn-archive', type=Path)
    parser.add_argument('--data-dir', type=Path, default=DATA)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    if not args.check and not (args.centerline and args.turn_archive):
        parser.error('Compilation requires the official CENTERLINE and TURN archives')

    data = args.data_dir
    with harbour_publication_lock(data):
        if args.centerline:
            features = extract_td_features(args.centerline, SOURCE_IDS)
        else:
            features = json.loads((data / SOURCE_NAME).read_bytes())['features']
        if args.turn_archive:
            check_turns(args.turn_archive, tuple(member.lstrip('-')[3:] for member in CONNECTION),
                        label='ANTILA_LION_ROCK_SOURCE_TURNS_OK')
        retained = json.loads((data / RUNTIME).read_bytes())['roads']
        source, roads = compile_roads(features, retained)
        outputs = [(data / SOURCE_NAME, encode(source)), (data / ROADS_NAME, encode(roads))]
        pending = [(path, body) for path, body in outputs if not path.is_file() or path.read_bytes() != body.encode()]
        if args.check and pending:
            raise ValueError('Lion Rock source and road packages differ from the reviewed offline compilation')
        if pending:
            publish_harbour(pending)
    print(f'ANTILA_SHA_TIN_ROADS_OK: {len(roads["roads"])} new roads, two bores and {len(CONNECTION)} signed traversals')


if __name__ == '__main__':
    main()
