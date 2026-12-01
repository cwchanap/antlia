"""Reviewed westbound carriageway across the Shun Lee K51 flyover."""

SOURCE_IDS = ('TD_101781', 'TD_101954', 'TD_272786', 'TD_101952')
SOURCE_FEATURES_SHA256 = 'e301197e8402c7f2f6ca1186bf4497f5452f884131c136d4a73100b0acc8126d'

# Fit one modeled lane on the westbound carriageway and the retained fork arms.
WIDTHS = {
    'TD_99993': 4.5,
    'TD_100012': 4.5,
    'TD_101954': 4.5,
    'TD_101781': 4.5,
    'TD_101952': 4.5,
    'TD_272786': 10.0,
}

CONNECTION_PATHS = (
    (
        'TD_99993', 'TD_101954', 'TD_101781', 'TD_101952', 'TD_272786',
        'TD_100189', 'TD_100196', 'TD_101828', 'TD_100343',
    ),
)
PHYSICAL_DRIVE_PATHS = CONNECTION_PATHS

# K51 reaches the surveyed 5.8 m separation before crossing the lower Shun On Road.
# The retained junction sits on a level apron and returns to the existing terrain at both ends.
DECK_PROFILES = {
    'TD_99993': ((0.0, 0.0), (349.0, 0.0), (426.0, 4.9), (438.457596, 4.9)),
    'TD_100012': ((0.0, 4.9), (14.0, 4.9), (89.0, 0.0), (108.394337, 0.0)),
    'TD_101954': ((0.0, 4.9), (7.2, 4.9), (13.899758, 5.4)),
    'TD_101781': ((0.0, 5.4), (8.5, 5.8), (39.302204, 5.8)),
    'TD_101952': ((0.0, 5.8), (10.0, 5.8), (94.0, 0.0), (229.183609, 0.0)),
}

LAND_DECK_CROSSINGS = {'TD_101781': ('TD_100321',)}

ROAD_JUNCTIONS = (
    {
        'name': 'ShunLeeK51Fork',
        'height_m': 4.9,
        'ends': {'TD_99993': -1, 'TD_100012': 0, 'TD_101954': 0},
        'trim_m': {'TD_99993': 10.0, 'TD_100012': 10.0, 'TD_101954': 6.0},
    },
)
