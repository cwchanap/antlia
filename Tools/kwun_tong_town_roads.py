"""Reviewed Transport Department surface-road circuit at Kwun Tong Town Centre."""

ITINERARIES = (
    ('Kwun Tong Town Centre loop', [
        'TD_101433', 'TD_101437', 'TD_101743', 'TD_101745', 'TD_163751', 'TD_101654',
        'TD_100786', 'TD_100785', 'TD_101656', 'TD_260664', 'TD_101747', 'TD_99986',
        'TD_99982', 'TD_99985', 'TD_108306', 'TD_100340', 'TD_100113', 'TD_100123',
        'TD_99965', 'TD_99962', 'TD_99981', 'TD_101746', 'TD_101655', '-TD_100785',
        '-TD_100786', 'TD_101179', 'TD_101653', 'TD_101744', 'TD_101436', 'TD_101742',
    ]),
)

# The selected records append in the order of the pinned WGS84 archive.
SOURCE_IDS = (
    'TD_99986', 'TD_101747', 'TD_260664', 'TD_163751', 'TD_99982', 'TD_101656',
    'TD_101179', 'TD_101436', 'TD_100785', 'TD_100786', 'TD_100340', 'TD_101655',
    'TD_101746', 'TD_101654', 'TD_108306', 'TD_99985', 'TD_99962', 'TD_99965',
    'TD_99981', 'TD_101745', 'TD_101743', 'TD_101437', 'TD_101744', 'TD_100113',
    'TD_100123', 'TD_101653',
)
SOURCE_FEATURES_SHA256 = '7a7a7168941f324a2e48e8097e8b53e39bc8b3a85303aa71a8c394e822ef36f3'

# Retain the surveyed building beside this approach with its reviewed shoulder.
WIDTHS = {'TD_101743': 11.0}
