"""Reviewed westbound Lung Cheung and Ching Cheung Road through Butterfly Valley."""

import json

from shapely import union_all
from shapely.geometry import LineString, Point

from import_kwun_tong import nearby_triangles
from import_map import local
from import_shoreline import project_polygon
from native_road_directions import reversed_digitization as match_directions


# Transport Department WGS84 rows in archive order. TD_107143 is the retained
# approach east of the short Nam Cheong Street crossing.
SOURCE_IDS = (
    'TD_106674', 'TD_107139', 'TD_108948', 'TD_9026', 'TD_8335', 'TD_9368', 'TD_107138',
    'TD_107145', 'TD_106856', 'TD_106860', 'TD_106653', 'TD_107141', 'TD_107142', 'TD_106858', 'TD_8982',
)
REPROFILED_IDS = ('TD_107143',)
SOURCE_FEATURES_SHA256 = 'befc3a61c422b78ca71f6378760abf60077ffbd95967bb84ca4ecc8da5c41c08'
DIRECTION_SURVEY = 'ching-cheung-road-directions.json'
DIRECTION_SURVEY_SHA256 = '71913b171bbd167ac070ee6da595c5cc24ec4defb2e8c5d50c0e1bb298712c41'
STRUCTURE_SURVEY = 'ching-cheung-structure-survey.geojson'
HEIGHT_SURVEY = 'ching-cheung-height-survey.geojson'
SURVEY_SHA256 = {
    STRUCTURE_SURVEY: '29c47b23a5fe3d290e92cbe09c3a02801277ded280b748f37fcd8eeff3f187da',
    HEIGHT_SURVEY: '5ee63419bb4ddeddbc4ecad10ccb966e202804e646d6c0382fc6f2f86a3a5d3a',
}

CONNECTION_PATHS = ((
    '-TD_107143', '-TD_106856', '-TD_107145', '-TD_107142', '-TD_106858', '-TD_106653',
    '-TD_107141', '-TD_106674', '-TD_107139', '-TD_106860', '-TD_108948', '-TD_107138',
    '-TD_8335', '-TD_9368', '-TD_9026', '-TD_8982', '-TD_9013',
),)
PHYSICAL_DRIVE_PATHS = CONNECTION_PATHS

WIDTHS = {
    # CEDD's Tai Po flyover footprint measures roughly 7.1 to 8.4 m across
    # the centreline. Keep the adjoining raised strips the same width at seams.
    'TD_107143': 7.5,
    'TD_106856': 7.5,
    'TD_107145': 7.5,
    'TD_107142': 7.5,
    'TD_106858': 7.5,
    'TD_106653': 7.5,
}

# Stations run in KMZ digitization order, against the westbound drive. The
# surrounding city ground is retained at Y=0. Profiles provide relative road
# separation and join the existing ground before and after each raised run.
EAST_DECK_Y = 5.8
WEST_DECK_Y = 5.6
DECK_PROFILES = {
    'TD_107143': ((0.0, EAST_DECK_Y), (13.0, EAST_DECK_Y), (99.0, 0.0), (247.417066, 0.0)),
    'TD_106856': ((0.0, EAST_DECK_Y), (8.532196, EAST_DECK_Y)),
    'TD_107145': ((0.0, EAST_DECK_Y), (10.129338, EAST_DECK_Y)),
    'TD_107142': ((0.0, EAST_DECK_Y), (116.228276, EAST_DECK_Y)),
    'TD_106858': ((0.0, EAST_DECK_Y), (236.078224, EAST_DECK_Y)),
    'TD_106653': ((0.0, 0.0), (18.0, 0.0), (96.0, EAST_DECK_Y), (106.767581, EAST_DECK_Y)),
    # CEDD FLY 1001152638 continues across the two TD relative-level-zero rows.
    'TD_106860': ((0.0, WEST_DECK_Y), (170.81, WEST_DECK_Y), (252.0, 0.0), (255.22334, 0.0)),
    'TD_108948': ((0.0, WEST_DECK_Y), (12.633415, WEST_DECK_Y)),
    'TD_107138': ((0.0, WEST_DECK_Y), (92.40765, WEST_DECK_Y)),
    'TD_8335': ((0.0, WEST_DECK_Y), (43.984973, WEST_DECK_Y)),
    'TD_9368': ((0.0, WEST_DECK_Y), (687.64588, WEST_DECK_Y)),
    'TD_9026': ((0.0, 0.0), (80.0, WEST_DECK_Y), (139.538977, WEST_DECK_Y)),
}

# Use 3D chainage in stored KMZ order. The Tai Po Road taper clears the
# retained lower carriageway. The Butterfly Valley taper follows K114/K116.
DECK_EDGE_PROFILES = {
    'TD_106653': {'right': ((0, 3.75), (8, 3.75), (24, 3.28), (42, 3.23), (51.53, 2.855),
                          (55.49, 2.853), (59.45, 2.798), (63.42, 2.798), (70, 3.13), (78, 3.5), (88, 3.75))},
    'TD_9026': {'left': ((0, 6), (42.13, 6), (50.17, 4.53), (55.19, 4.18), (60.21, 4.06),
                         (65.22, 3.49), (70.23, 3.04), (75.23, 2.82), (77.23, 2.82), (84.23, 6))},
}

LAND_DECK_CROSSINGS = {
    'TD_106856': ('TD_107129',),  # Nam Cheong Street
    'TD_106858': ('TD_106673',),  # Tai Po Road
}

# Two independent road-structure surveys distinguish the decks from lower roads.
BRIDGE_FOOTPRINTS = {
    'TD_106856': ('K5C',),
    'TD_106858': ('K5A',),
    'TD_106860': ('K112',),
    'TD_8335': ('K130',),
    'TD_9368': ('K130', 'K129', 'K117', 'K116'),
    'TD_9026': ('K116', 'K114'),
}
CONTINUOUS_FLYOVER = 1001152638
TAI_PO_DECK_SPOTS = {249515: 70.7, 249495: 74.7, 249511: 79.3}


def reversed_digitization(data, features):
    required = (ident[1:] for ident in CONNECTION_PATHS[0])
    return match_directions(data, features, DIRECTION_SURVEY, required)


def check_deck_support(data, harbour, deck_roads):
    structures = json.loads((data / STRUCTURE_SURVEY).read_bytes())['features']
    maintained_bridges = {f['properties']['STR_NO']: project_polygon(f['geometry'])
                          for f in structures if 'STR_NO' in f['properties']}
    flyovers = {f['properties']['FEATURE_ID']: project_polygon(f['geometry'])
                for f in structures if f['properties'].get('FEATURECODE') == 'FLY'}
    spot_heights = {f['properties']['OBJECTID']: f for f in json.loads((data / HEIGHT_SURVEY).read_bytes())['features']}
    by_id = {road['id']: road for road in harbour['roads']}
    for road in deck_roads:
        ident = road['id']
        axis = LineString([(x, z) for x, _, z in road['points']])
        pavement = axis.buffer(road['width'] / 2)
        ground = nearby_triangles(harbour['ground_triangles'], pavement.bounds)
        if pavement.difference(ground).area > .01:
            raise ValueError(f'{ident} leaves the retained land supporting Ching Cheung Road')
        if ident in BRIDGE_FOOTPRINTS:
            bridge = union_all([maintained_bridges[name] for name in BRIDGE_FOOTPRINTS[ident]]).buffer(.5)
            if axis.difference(bridge).length > 1:
                raise ValueError(f'{ident} leaves its Highways Department maintained bridge footprint')
        if ident in ('TD_108948', 'TD_107138') and axis.difference(flyovers[CONTINUOUS_FLYOVER].buffer(.5)).length > 1:
            raise ValueError(f'{ident} no longer follows the documented continuous Ching Cheung flyover')
        if ident == 'TD_106858':
            for spot_id, height in TAI_PO_DECK_SPOTS.items():
                spot = spot_heights[spot_id]
                props = spot['properties']
                at = Point(local(spot['geometry']['coordinates']))
                if props['FEATURETYPE'] != 'SHE' or abs(props['HEIGHTVALUE'] - height) > .01 or axis.distance(at) > 2:
                    raise ValueError('Tai Po crossing needs its three surveyed upper spot heights in mPD')
        for lower_id in LAND_DECK_CROSSINGS.get(ident, ()):
            lower = by_id[lower_id]
            lower_axis = LineString([(x, z) for x, _, z in lower['points']])
            if lower['source_level'] != 0 or lower['tunnel'] or lower['elevated'] or not axis.crosses(lower_axis):
                raise ValueError(f'{ident} no longer crosses the surveyed lower {lower_id}')
            lower_pavement = lower_axis.buffer(lower['width'] / 2)
            for a, b in zip(road['points'], road['points'][1:]):
                span = LineString([(a[0], a[2]), (b[0], b[2])])
                if min(a[1], b[1]) - .65 < 4.55 and span.buffer(road['width'] / 2).intersects(lower_pavement):
                    raise ValueError(f'{ident} needs 4.55 m of headroom beneath its slab over {lower_id}')
