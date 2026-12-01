"""Reviewed WGS84 Transport Department connections around Wong Tai Sin."""

import hashlib
import json


CONNECTION_KEY = 'wong_tai_sin_connections'
CONNECTION_BASE_ROAD_COUNT = 7633
CONNECTION_BASE_ROUTE_COUNT = 18
CONNECTION_BASE_ROADS_SHA256 = 'a7614d5243c333f0f3f16fef6821b7f0999df41600b59ace610217ef18e20e08'
CONNECTION_BASE_SOURCE_SHA256 = '084b29400196f091a0bc5c5b9431f574bcb51a9088026e6f0535fcd2754dd67a'
CONNECTION_BASE_ROUTES_SHA256 = 'dc1161846077a3e943442a0d5bdff6f4d28b448ab0d73c6c52c0eaa61f3ac1ec'

DIAMOND_HILL_INTERCHANGE = ['TD_102838', 'TD_165034', 'TD_104067', 'TD_104128', 'TD_128234']
PRINCE_EDWARD_WESTBOUND = [
    'TD_103861', 'TD_103033', 'TD_103041', 'TD_103876', 'TD_265782', 'TD_103878',
    'TD_103045', 'TD_103030', 'TD_103865', 'TD_103430', 'TD_260817',
]
CONNECTION_DRIVES = (
    ('Diamond Hill Station interchange', DIAMOND_HILL_INTERCHANGE),
    ('Choi Hung → Prince Edward Road East', PRINCE_EDWARD_WESTBOUND),
)
CONNECTION_THROUGH_PATHS = (
    ('Sze Mei Street', ['TD_103865', 'TD_263422', 'TD_297298', 'TD_102916', 'TD_260255']),
    ('Tai Hom Road', ['TD_103447', 'TD_103949', 'TD_103948', 'TD_103842', 'TD_271893', 'TD_102896']),
)
# Source records append in the order of the reviewed WGS84 archive.
CONNECTION_SOURCE_IDS = [
    'TD_103041', 'TD_104067', 'TD_103876', 'TD_103045', 'TD_103865', 'TD_103948',
    'TD_103949', 'TD_103030', 'TD_165034', 'TD_103033', 'TD_103430', 'TD_103878',
    'TD_265782', 'TD_271893', 'TD_103842', 'TD_104128', 'TD_297298', 'TD_263422',
]
CONNECTION_ROADS = set(CONNECTION_SOURCE_IDS)
# These one-way links narrow beside retained surveyed buildings.
CONNECTION_WIDTHS = {'TD_104128': 11.0, 'TD_271893': 7.0, 'TD_263422': 6.0}


def connection_metadata(source_ids):
    if list(source_ids) != CONNECTION_SOURCE_IDS:
        raise ValueError('The Wong Tai Sin connection roads do not match the reviewed source inventory')
    return {
        'previous_road_count': CONNECTION_BASE_ROAD_COUNT,
        'previous_route_count': CONNECTION_BASE_ROUTE_COUNT,
        'source_ids': list(source_ids),
        'routes': [{'name': name, 'source_ids': ids} for name, ids in CONNECTION_DRIVES],
        'carriageway_widths_m': CONNECTION_WIDTHS,
        'public_road_references': [
            'https://www.td.gov.hk/en/traffic_notices/index_id_84259.html',
            'https://www.td.gov.hk/en/traffic_notices/index_id_87141.html',
        ],
    }


def _digest(items):
    encoded = json.dumps(items, ensure_ascii=False, separators=(',', ':'), allow_nan=False)
    return hashlib.sha256(encoded.encode('utf-8')).hexdigest()


def connection_baseline(source, harbour):
    """Validate the edition and extract the earlier Stonecutters inventories."""
    source_marker = source['metadata'].get(CONNECTION_KEY)
    map_marker = harbour['metadata'].get(CONNECTION_KEY)
    if map_marker is not None and map_marker != source_marker:
        raise ValueError('Road and source snapshots disagree about the Wong Tai Sin connections')

    features = source['features']
    roads = harbour['roads']
    routes = harbour['routes']
    if source_marker is not None:
        added_ids = [feature['properties']['source_id'] for feature in features[CONNECTION_BASE_ROAD_COUNT:]]
        if source_marker != connection_metadata(added_ids):
            raise ValueError('The Wong Tai Sin connection source metadata differs from its inventory')
    elif len(features) != CONNECTION_BASE_ROAD_COUNT:
        raise ValueError('Wong Tai Sin connections require the reviewed Stonecutters source inventory')
    if map_marker is not None:
        roster = [road['id'] for road in roads[CONNECTION_BASE_ROAD_COUNT:]]
        itinerary = [{'name': route['name'], 'source_ids': route['source_ids']}
                     for route in routes[CONNECTION_BASE_ROUTE_COUNT:]]
        if roster != map_marker['source_ids'] or itinerary != map_marker['routes']:
            raise ValueError('The compiled Wong Tai Sin connections differ from their metadata')
    elif len(roads) != CONNECTION_BASE_ROAD_COUNT or len(routes) != CONNECTION_BASE_ROUTE_COUNT:
        raise ValueError('Wong Tai Sin connections require the reviewed Stonecutters map')

    base_features = features[:CONNECTION_BASE_ROAD_COUNT]
    base_roads = roads[:CONNECTION_BASE_ROAD_COUNT]
    base_routes = routes[:CONNECTION_BASE_ROUTE_COUNT]
    for name, items, expected in (
        ('source records', base_features, CONNECTION_BASE_SOURCE_SHA256),
        ('roads', base_roads, CONNECTION_BASE_ROADS_SHA256),
        ('drives', base_routes, CONNECTION_BASE_ROUTES_SHA256),
    ):
        if _digest(items) != expected:
            raise ValueError(f'Wong Tai Sin connections require the reviewed preceding {name}')
    return dict(source, features=base_features), dict(harbour, roads=base_roads, routes=base_routes)
