"""Road and bridge surveys for the So Uk and Tai Po Road crossings."""

import json
import math

from shapely.geometry import LineString, Point, Polygon

from import_kwun_tong import nearby_triangles
from import_map import local
from import_shoreline import project_polygon
from native_road_directions import reversed_digitization as match_directions


# Transport Department WGS84 rows, in archive order.
SOURCE_IDS = ('TD_107198', 'TD_106855')
REPROFILED_IDS = ('TD_106656', 'TD_107134', 'TD_107135', 'TD_106679', 'TD_106682',
                  'TD_107148', 'TD_107149', 'TD_106669')
SOURCE_FEATURES_SHA256 = '9444e049ddc36059efde697ecfac7118df554e87d86e17236f90903ed16e1147'

DIRECTION_SURVEY = 'so-uk-tai-po-road-directions.json'
DIRECTION_SURVEY_SHA256 = 'b9e37e32834d79a7813237f251e20d938a4ec1d50ea80125daa90651bb3195d9'
CONTEXT_DIRECTION_SURVEY = 'so-uk-tai-po-feeder-directions.json'
CONTEXT_DIRECTION_SURVEY_SHA256 = 'd6ecaa244fe30d750812ed0660ea3fb3748887a4be47b42c16fce2c37192b6c4'
STRUCTURE_SURVEY = 'so-uk-tai-po-structure-survey.geojson'
HEIGHT_SURVEY = 'so-uk-tai-po-height-survey.geojson'
PAVEMENT_SURVEY = 'so-uk-tai-po-lower-road-surface.geojson'
SURVEY_SHA256 = {
    STRUCTURE_SURVEY: '419d354d837be7aed6c5ca7672acd79e11211077bc09cb7b797907d31b45ac26',
    HEIGHT_SURVEY: 'd658307d9bdbfbc13ac7c17b2e973a553e826097326c29a2d7a652d2552aafce',
    PAVEMENT_SURVEY: 'a992cee0b010d9e831b20adb08feebfa06aa6b4f1d8afce1bccbb6a39b363786',
}

# The two-lane 8.5 m paved strip and its mitered joins fit within the surveyed
# structure. At the Lung Ping fork the side streets keep their retained widths.
WIDTHS = {
    'TD_106656': 12.0, 'TD_106682': 12.0,
    'TD_107148': 8.5, 'TD_106855': 8.5, 'TD_107149': 8.5,
    'TD_107135': 7.5, 'TD_107198': 7.5, 'TD_107134': 7.5,
    'TD_106679': 7.5, 'TD_106669': 7.5,
}

CONNECTION_PATHS = (
    ('TD_106656', 'TD_107148', 'TD_106855', 'TD_107149'),
    ('-TD_107149', '-TD_106855', '-TD_107148', '-TD_106656'),
    ('TD_106656', 'TD_106682'),
    ('-TD_107135', '-TD_107198', '-TD_107134', '-TD_106669'),
    ('-TD_106679', '-TD_106669'),
)
PHYSICAL_DRIVE_PATHS = CONNECTION_PATHS

# Controls are horizontal metres in stored KMZ order, with a signed rise/run
# at each non-level join. The retained southern split remains at game grade.
DECK_PROFILES = {
    'TD_106656': ((0, 0), (166.230995, 0), (210.230995, 2.2584), (218.330995, 2.2584)),
    'TD_106682': ((0, 2.2584), (8.1, 2.2584), (52.1, 0), (82.418203, 0)),
    'TD_107148': ((0, 2.2584), (8.1, 2.2584), (21.7, 3.0608, .118), (34.328316, 4.55094131, .118)),
    'TD_106855': ((0, 4.55094131, .118), (3.171684, 4.9252, .118), (10.371684, 5.35),
                  (41.126902, 5.35), (46.025096, 5.144385955, -.083955044)),
    'TD_107149': ((0, 5.144385955, -.083955044), (2.101806, 4.93007, -.11998),
                  (36.942571, .749875, -.11998), (49.442571, 0)),
    # The Tai Po carriageway climbs westward to the surveyed raised merge.
    'TD_107135': ((0, 5.0, -.048945), (92.6774, 0), (156.6774, 0)),
    'TD_107198': ((0, 5.8), (18.3329, 5.6), (69.8329, 5.6), (96.6555, 5.0, -.048945)),
    'TD_107134': ((0, 5.8), (53.356, 5.8)),
    'TD_106679': ((0, 5.8), (42, 5.8), (120, 0), (269.083, 0)),
    'TD_106669': ((0, 0), (13, 0), (91, 5.8), (111.384, 5.8)),
}

# Fit the exposed edges beside the lower carriageways. Stations use the
# original stored 3D chainage, including any portion trimmed into an apron.
DECK_EDGE_PROFILES = {
    'TD_107135': {'left': ((0, 3.75), (6, 3.68), (30, 3.68), (37, 3.4), (46, 3.05),
                          (65, 3.05), (73, 3.55), (86, 3.54), (91, 3.75))},
    'TD_106679': {'left': ((0, 3.75), (61, 3.75), (69, 3.45), (75, 3.24), (82, 3.4),
                          (88, 3.35), (97, 2.92), (105, 3.05), (112, 3.44), (118, 3.74), (122, 3.75))},
    'TD_106669': {'left': ((0, 3.75), (13, 3.30), (20, 3.00), (28, 2.63), (37, 2.24), (44, 1.48),
                          (49, .95), (74, .95), (82, 3.25), (90, 3.75), (110, 3.75))},
}

ROAD_JUNCTIONS = (
    {
        'name': 'LungPingNamCheongFork',
        'height_m': 2.2584,
        'ends': {'TD_106656': -1, 'TD_106682': 0, 'TD_107148': 0},
        'trim_m': {'TD_106656': 3.5, 'TD_106682': 7.0, 'TD_107148': 7.0},
    },
    {
        'name': 'TaiPoRoadWestMerge',
        'height_m': 5.8,
        'ends': {'TD_107134': 0, 'TD_106679': 0, 'TD_106669': -1},
        'trim_m': {'TD_107134': 32.0, 'TD_106679': 32.0, 'TD_106669': 12.0},
    },
)

LAND_DECK_CROSSINGS = {
    'TD_106855': ('TD_107130', 'TD_107143', 'TD_107127'),
    'TD_107198': ('TD_107141', 'TD_107128'),
}

BRIDGE_FOOTPRINTS = {'TD_106855': 'K34A', 'TD_107198': 'K33A'}
UPPER_SPOTS = {
    'TD_106855': ((240602, 98.2),),
    'TD_107198': ((238126, 78.0), (244681, 84.1)),
}
LOWER_EDGE_WITNESSES = (
    ('TD_107141', 1, (218, 224, 229.8)),
    ('TD_107128', 1, (209, 216.2, 224)),
    ('TD_106671', -1, (89, 95.8, 102)),
)


def reversed_digitization(data, features):
    primary = ('TD_106855', 'TD_107148', 'TD_107149', 'TD_107198', 'TD_107134', 'TD_107135')
    feeders = ('TD_106656', 'TD_106682', 'TD_106679', 'TD_106669')
    return (match_directions(data, features, DIRECTION_SURVEY, primary)
            | match_directions(data, features, CONTEXT_DIRECTION_SURVEY, feeders))


def axis(road):
    return LineString([(x, z) for x, _, z in road['points']])


def road_height(road, station):
    for a, b in zip(road['points'], road['points'][1:]):
        length = math.hypot(b[0] - a[0], b[2] - a[2])
        if station <= length:
            return a[1] + (b[1] - a[1]) * station / length
        station -= length
    return road['points'][-1][1]


def check_lower_pavement(data, roads):
    feature, = json.loads((data / PAVEMENT_SURVEY).read_bytes())['features']
    pavement = project_polygon(feature['geometry'])
    for ident, side, stations in LOWER_EDGE_WITNESSES:
        road = roads[ident]
        line = axis(road)
        offset = side * (road['width'] / 2 - 1.24 - .25)
        for station in stations:
            at = line.interpolate(station)
            a, b = (line.interpolate(station + delta) for delta in (-.4, .4))
            length = a.distance(b)
            ux, uz = (b.x - a.x) / length, (b.y - a.y) / length
            stock = Polygon([(at.x + along * ux - lateral * uz, at.y + along * uz + lateral * ux)
                             for along, lateral in ((-5.275, offset - 1.24), (5.275, offset - 1.24),
                                                    (5.275, offset + 1.24), (-5.275, offset + 1.24))])
            if not pavement.covers(stock):
                raise ValueError(f'{ident} leaves the surveyed CEDD pavement at its lower-road bus probe')
    print('ANTILA_SO_UK_TAI_PO_LOWER_PAVEMENT_OK: nine full stock-bus footprints in the CEDD pavement survey')


def check_deck_support(data, harbour, deck_roads):
    structures = json.loads((data / STRUCTURE_SURVEY).read_bytes())['features']
    footprints = {row['properties']['STR_NO']: project_polygon(row['geometry'])
                  for row in structures if 'STR_NO' in row['properties']}
    heights = {row['properties']['OBJECTID']: row
               for row in json.loads((data / HEIGHT_SURVEY).read_bytes())['features']}
    roads = {road['id']: road for road in harbour['roads']}
    check_lower_pavement(data, roads)
    for road in deck_roads:
        ident = road['id']
        upper = axis(road)
        pavement = upper.buffer(road['width'] / 2)
        ground = nearby_triangles(harbour['ground_triangles'], pavement.bounds)
        if pavement.difference(ground).area > .01:
            raise ValueError(f'{ident} leaves the supported land beneath the So Uk and Tai Po approaches')
        if ident not in BRIDGE_FOOTPRINTS:
            continue
        footprint = footprints[BRIDGE_FOOTPRINTS[ident]]
        if upper.difference(footprint.buffer(.75)).length > 1:
            raise ValueError(f'{ident} leaves its Highways Department bridge footprint')
        for object_id, metres_pd in UPPER_SPOTS[ident]:
            spot = heights[object_id]
            properties = spot['properties']
            if (properties['FEATURETYPE'] != 'SHE' or abs(properties['HEIGHTVALUE'] - metres_pd) > .01
                    or upper.distance(Point(local(spot['geometry']['coordinates']))) > 2):
                raise ValueError(f'{ident} lacks its surveyed upper carriageway height at spot {object_id}')
        for lower_id in LAND_DECK_CROSSINGS[ident]:
            lower_road = roads[lower_id]
            lower = axis(lower_road)
            crossing = upper.intersection(lower)
            if crossing.geom_type != 'Point' or crossing.is_empty:
                raise ValueError(f'{ident} needs one surveyed crossing over {lower_id}')
            headroom = road_height(road, upper.project(crossing)) - .685 - road_height(lower_road, lower.project(crossing))
            if headroom < 4.55:
                raise ValueError(f'{ident} gives {lower_id} only {headroom:.2f} m of stock-bus headroom')
            print(f'ANTILA_SO_UK_TAI_PO_DATA_CLEARANCE: {ident} over {lower_id}, {headroom:.2f} m')
