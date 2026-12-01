"""Reviewed signed connections east of Choi Hung and around Jordan Valley."""

# Transport Department records in original WGS84 archive order.
SOURCE_IDS = (
    'TD_164873', 'TD_164868', 'TD_164869', 'TD_101076', 'TD_101080', 'TD_164872',
    'TD_101885', 'TD_164721', 'TD_164717', 'TD_164718', 'TD_164719', 'TD_164716',
    'TD_164725', 'TD_164726', 'TD_164727', 'TD_164720', 'TD_103039', 'TD_274484',
    'TD_100755', 'TD_164507', 'TD_101070', 'TD_101077', 'TD_101079', 'TD_101078',
)
SOURCE_FEATURES_SHA256 = 'f8a728a2d542a65446075d04a504ef636cdfdd0d919f8b7dfc7cac7b20877fe5'

# Authored carriageway widths that clear the retained building footprints.
WIDTHS = {
    'TD_101080': 11.0,
    'TD_164720': 9.0,
}

CONNECTION_PATHS = (
    # Choi Hing Lane and Choi Hing Road.
    (
        'TD_141092', '-TD_164868', '-TD_164869', '-TD_164872', 'TD_164873', 'TD_164872',
        'TD_164869', 'TD_164868', 'TD_141085',
    ),
    # Choi Wing Road via the surveyed turnaround.
    (
        '-TD_141105', 'TD_164716', 'TD_164719', 'TD_164718', '-TD_164725', '-TD_164726',
        'TD_164727', 'TD_164726', 'TD_164725', 'TD_164717', '-TD_164716', 'TD_141105',
    ),
    # Jordan Valley North Road to Chun Wah Road.
    (
        'TD_100754', 'TD_100755', 'TD_164507', 'TD_101890',
    ),
    # Jordan Valley North Road eastern junction.
    (
        '-TD_101088', 'TD_101076', 'TD_101077', 'TD_101084',
    ),
    # Chun Wah Road return.
    (
        'TD_101886', '-TD_100757', 'TD_100762', 'TD_101080', '-TD_101334',
    ),
    # Ngau Tau Kok Road approach.
    (
        'TD_101085', '-TD_100762', 'TD_100757', 'TD_101885', 'TD_100753',
    ),
    # Clear Water Bay Road alternate approach.
    (
        'TD_103875', 'TD_103039', 'TD_274484', 'TD_164022',
    ),
    # Choi Ha Road western connection.
    (
        '-TD_284515', '-TD_260646', '-TD_101058', 'TD_141357', 'TD_270323', 'TD_141111',
        'TD_271748', 'TD_164720', 'TD_164722',
    ),
    # Choi Ha Road eastern connection to Choi Wing Road.
    (
        'TD_164722', 'TD_164721', 'TD_164718', '-TD_164725', '-TD_164726', 'TD_164727',
        'TD_164726', 'TD_164725', 'TD_164717', '-TD_164716', 'TD_141105',
    ),
    # Jordan Valley North Road market approach.
    (
        'TD_100761', 'TD_101079', 'TD_101078', 'TD_101070', '-TD_101076', 'TD_101088',
    ),
)
