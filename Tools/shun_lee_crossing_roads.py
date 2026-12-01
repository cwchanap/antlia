"""Reviewed eastbound connections through the Shun Lee Tsuen Road flyovers."""

# Transport Department WGS84 centreline records in the pinned archive order.
SOURCE_IDS = (
    'TD_101782', 'TD_101955', 'TD_100344', 'TD_101784', 'TD_101949', 'TD_101951',
    'TD_272785', 'TD_268363', 'TD_101953',
)
SOURCE_FEATURES_SHA256 = '49386f8ccf70f563c0ef961b754d22483fed62375a3b88f7b0923bd4a5f4e443'

WIDTHS = {
    'TD_100344': 10.0,
    'TD_101782': 8.0,
    'TD_101784': 6.5,
    'TD_101949': 6.5,
    'TD_101951': 6.5,
    'TD_101953': 8.0,
    'TD_101955': 8.0,
    'TD_268363': 7.0,
    'TD_272785': 7.0,
}

CONNECTION_PATHS = (
    # Direct eastbound connection to the retained Shun Lee Tsuen Road.
    (
        'TD_141093', 'TD_100344', 'TD_101949', 'TD_101784', 'TD_101951', 'TD_268363',
        'TD_272785', 'TD_101953', 'TD_101782', 'TD_101955', 'TD_99992',
    ),
    # Continue on retained Shun Lee and Shun On streets to westbound New Clear Water Bay Road.
    (
        'TD_141093', 'TD_100344', 'TD_101949', 'TD_101784', 'TD_101951', 'TD_268363',
        'TD_272785', 'TD_101953', 'TD_101782', 'TD_101955', 'TD_99992', 'TD_99997',
        'TD_99993', 'TD_100012', 'TD_100011', 'TD_100177', 'TD_100194', 'TD_261443',
        'TD_100190', 'TD_100191', 'TD_100189', 'TD_100196', 'TD_101828', 'TD_100343',
    ),
)

# HyD structures K50 and K51 follow the surveyed elevated TD centrelines.
# The playable approaches ease from the retained Y=0 ground along each original alignment.
# K51 uses the 5.8 m difference between CEDD spot heights 126302 and 151.
# K50 uses an authored 5.6 m deck height for the flat simulation terrain.
DECK_PROFILES = {
    'TD_101949': ((0.0, 0.0), (145.049958, 0.0), (237.049958, 5.6), (247.049958, 5.6)),
    'TD_101784': ((0.0, 5.6), (17.679989, 5.6), (35.359977, 5.6)),
    'TD_101951': ((0.0, 5.6), (10.0, 5.6), (102.0, 0.0), (172.198533, 0.0)),
    'TD_101953': ((0.0, 0.0), (79.138367, 0.0), (171.138367, 5.8), (181.138367, 5.8)),
    'TD_101782': ((0.0, 5.8), (21.264612, 5.8), (42.529224, 5.8)),
    # Reach the ground before the ramp draws alongside the retained Shun Lee Tsuen Road.
    'TD_101955': ((0.0, 5.8), (74.0, 0.0), (135.558922, 0.0)),
}

LAND_DECK_CROSSINGS = {
    'TD_101784': ('TD_101637', 'TD_101826', 'TD_101825'),
    'TD_101782': ('TD_100321',),
}

# Highways Department road structures and the pinned TD records under the decks.
SURVEY_SHA256 = {
    'shun-lee-deck-structures.geojson': '05d4bc31bede96af4a12b7959356c1ce4ed2b96444c416bd9c78798072ea2d9f',
    'shun-lee-lower-centrelines.geojson': '68ca8b53fb28001523b9092aa9e1a11f10922b119a4dd7ac2e9d6fd9bd4c72f7',
}
