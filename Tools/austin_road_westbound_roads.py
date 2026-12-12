"""Austin Road West underpass geometry in the retained authoring order.

The playable connection runs eastbound. import_drive_directions.py resolves
the surveyed order without changing the mesh chainage or its source hashes.
"""

# Transport Department CENTERLINE archive order. The digest also includes TD_260907.
SOURCE_IDS = ('TD_105608', 'TD_260895', 'TD_260961', 'TD_260963')
REPROFILED_IDS = ('TD_260907',)
SOURCE_FEATURES_SHA256 = '2d8dac07fb5d443cc19cd049b544564f76c23a5dbdf825b7a4661c85c256b67e'

WIDTHS = dict.fromkeys(SOURCE_IDS + REPROFILED_IDS, 10.5)

CONNECTION_PATHS = (
    ('TD_105320', 'TD_260935', 'TD_260936', 'TD_260889', 'TD_260898',
     'TD_260895', '-TD_260963', 'TD_260961', 'TD_105608', 'TD_260907', 'TD_105631'),
)
PHYSICAL_DRIVE_PATHS = CONNECTION_PATHS

# The common floor continues through CEDD's open depressed junction. TD_260907
# carries the western rise to the retained flat road at TD_105631.
# Each pair gives source chainage and authored game height, both in metres.
UNDERPASS_PROFILES = {
    'TD_260895': ((0.0, -6.2), (164.7096, -6.2)),
    'TD_260963': ((0.0, -6.2), (21.5016, -6.2)),
    'TD_260961': ((0.0, -6.2), (12.8340, -6.2)),
    'TD_105608': ((0.0, -6.2), (64.6800, -6.2)),
    'TD_260907': ((0.0, -6.2), (115.0, 0.0), (122.8840, 0.0)),
}

# CEDD iB1000 underground roadway 6608 covers these spans. Its open roadway
# 2435 supplies the adjoining junction between the two covered sections.
COVERED_RANGES = {
    'TD_260895': ((0.0, 160.0),),
    'TD_105608': ((8.75, 62.25),),
}

# Trim to whole sampled cross-sections on each arm of the open junction.
ROAD_JUNCTIONS = (
    {
        'name': 'AustinWestDepressedJunction',
        'height_m': -6.2,
        'ends': {'TD_260961': 0, 'TD_260963': 0, 'TD_260964': 0},
        'trim_m': {'TD_260961': 3.999, 'TD_260963': 3.999, 'TD_260964': 11.9991},
        'covered': False,
    },
    {
        'name': 'AustinEastDepressedJunction',
        'height_m': -6.2,
        'ends': {'TD_260895': -1, 'TD_260963': -1, 'TD_260906': 0},
        'trim_m': {'TD_260895': 4.7087, 'TD_260963': 1.5006, 'TD_260906': 5.719},
        'covered': False,
    },
)

# These covered lanes initially run side by side off one approach.
SHARED_TUNNEL_WALLS = (('TD_260898', 'TD_260983', 'TD_260895'),)
