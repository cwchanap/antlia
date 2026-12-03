"""Reviewed paired public carriageways across the Kai Tak Approach Channel."""

import hashlib
import json

SOURCE_IDS = ('TD_266683', 'TD_266684', 'TD_266963', 'TD_267096', 'TD_274787')
SOURCE_FEATURES_SHA256 = '92f227f88213922a0b53bb2022f2c77aeed399b0234a60ac3d5c5e9d97bfe046'

# Authored widths for the official dual two-lane bridge and its three dry links.
WIDTHS = {
    'TD_266683': 8.0,
    'TD_266684': 8.0,
    'TD_266963': 10.0,
    'TD_267096': 10.0,
    'TD_274787': 8.0,
}

# Shing Fung Road to Shing Cheong Road, then Shing Cheong Road to the runway.
CONNECTION_PATHS = (
    (
        'TD_266574', '-TD_267098', 'TD_267096', 'TD_266963', 'TD_274787',
        'TD_266683', 'TD_267043', 'TD_165163',
    ),
    (
        'TD_267048', 'TD_267045', 'TD_266684', '-TD_267096', 'TD_267095', 'TD_266609',
    ),
)

SPOT_HEIGHT_SOURCE_FILE = 'kai-tak-bridge-area-spot-heights.geojson'
SPOT_HEIGHT_SOURCE = (
    'https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/382/query?'
    'f=geojson&where=1%3D1&geometry=114.2046507%2C22.3140442%2C114.2082916%2C22.3173230'
    '&inSR=4326&geometryType=esriGeometryEnvelope&spatialRel=esriSpatialRelIntersects'
    '&outSR=4326&outFields=%2A&returnGeometry=true'
)
SPOT_HEIGHT_SOURCE_SHA256 = '2cbf949be38064b9081981b990a55ba029342e2df7896246e52e4587839e89ad'
OPEN_STRUCTURE_SOURCE_FILE = 'kai-tak-bridge-open-structure.geojson'
OPEN_STRUCTURE_SOURCE_SHA256 = '244db09c130f8c084c8b51ae28adc0468086174e809635d3fa852267644d8f53'
OPEN_STRUCTURE_ID = 274340
NEARBY_GROUND_SPOT_ID = 126192


def open_structure_elevations(data):
    structure_payload = (data / OPEN_STRUCTURE_SOURCE_FILE).read_bytes()
    height_payload = (data / SPOT_HEIGHT_SOURCE_FILE).read_bytes()
    if (hashlib.sha256(structure_payload).hexdigest() != OPEN_STRUCTURE_SOURCE_SHA256 or
            hashlib.sha256(height_payload).hexdigest() != SPOT_HEIGHT_SOURCE_SHA256):
        raise ValueError('Kai Tak bridge structure or spot height differs from the reviewed CEDD and LandsD records')
    feature, = json.loads(structure_payload)['features']
    building = feature['properties']
    if building['OBJECTID'] != OPEN_STRUCTURE_ID or building['BuildingBlockType'] != 'Open-sided Structure':
        raise ValueError('Kai Tak Bridge Road requires the surveyed open-sided building')
    ground, = (spot['properties']['HEIGHTVALUE'] for spot in json.loads(height_payload)['features']
               if spot['properties']['OBJECTID'] == NEARBY_GROUND_SPOT_ID)
    return round(building['BaseHeight'] - ground, 3), round(building['TopHeight'] - ground, 3)


def open_structure_supports():
    # Authored columns within the retained footprint and outside both surveyed carriageways.
    half = .325
    return [[[[x + dx, z + dz] for dx, dz in ((-half, -half), (half, -half), (half, half), (-half, half))]]
            for x, z in ((3435, -2205), (3441, -2211))]

# Distances follow the unmodified TD centrelines in their published direction.
# Nearby CEDD ground spots read 4.5–5.1 mPD and carriageway spots 5.6–6.2 mPD.
# Keep the existing world Y=0 joins and clear the mapped 1 m seawall tops.
DECK_PROFILES = {
    'TD_266683': (
        (0.0, 0.0), (45.0, 0.0), (90.19, 1.45), (126.0, 1.35), (232.0, 1.35),
        (253.59, 0.35), (280.0, 0.0), (330.32, 0.0),
    ),
    'TD_266684': (
        (0.0, 0.0), (32.0, 0.0), (43.94, 0.15), (78.0, 0.5), (96.0, 1.35),
        (185.0, 1.35), (194.43, 1.52), (234.04, 1.43), (274.18, 0.85),
        (317.74, 0.35), (368.26, 0.0), (427.65, 0.0),
    ),
}
