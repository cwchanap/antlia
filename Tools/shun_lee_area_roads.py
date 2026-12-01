"""Reviewed surface streets through Shun Lee and the Chun Wah approach."""

# Transport Department records in pinned WGS84 archive order.
SOURCE_IDS = (
    'TD_103031', 'TD_100038', 'TD_100040', 'TD_99992', 'TD_99993', 'TD_99996',
    'TD_99997', 'TD_100121', 'TD_100073', 'TD_100157', 'TD_100158', 'TD_100160',
    'TD_99998', 'TD_100001', 'TD_100005', 'TD_100008', 'TD_100009', 'TD_100010',
    'TD_100011', 'TD_100012', 'TD_100329', 'TD_164023', 'TD_100084', 'TD_100137',
    'TD_100092', 'TD_102170', 'TD_102171', 'TD_101828', 'TD_100321', 'TD_100162',
    'TD_100163', 'TD_100164', 'TD_100167', 'TD_100168', 'TD_100173', 'TD_100174',
    'TD_100175', 'TD_100176', 'TD_100177', 'TD_100178', 'TD_100343', 'TD_103040',
    'TD_100345', 'TD_165029', 'TD_103247', 'TD_100194', 'TD_100189', 'TD_100196',
    'TD_100190', 'TD_100191', 'TD_100166', 'TD_100161', 'TD_269426', 'TD_100330',
    'TD_271731', 'TD_261443',
)
SOURCE_FEATURES_SHA256 = 'cabdd44b97ab5e57685e85e453b16f4b752aa24757d5a0e5bd04ebe6053b3516'

# Authored carriageway widths in metres at surveyed building frontages.
WIDTHS = {
    'TD_100121': 10.5,
    'TD_100168': 10.0,
    'TD_100191': 11.0,
    'TD_100196': 9.0,
    'TD_100330': 11.5,
    'TD_103031': 10.5,
    'TD_164023': 10.0,
}

CONNECTION_PATHS = (
    # Chun Wah Road through Shun On and westbound New Clear Water Bay Road.
    (
        '-TD_101073', '-TD_100330', '-TD_271731', '-TD_100092', '-TD_100073', '-TD_100040',
        '-TD_100329', 'TD_100084', 'TD_100038', 'TD_100001', '-TD_100010', '-TD_100009',
        'TD_100168', 'TD_100121', 'TD_100137', 'TD_100167', 'TD_100009', '-TD_100008',
        'TD_100005', 'TD_100157', 'TD_100158', '-TD_100164', 'TD_100166', 'TD_100163',
        'TD_100174', '-TD_100173', 'TD_100162', 'TD_100176', 'TD_100175', 'TD_269426',
        'TD_100161', 'TD_100178', 'TD_100194', 'TD_261443', 'TD_100190', 'TD_100191',
        'TD_100189', 'TD_100196', 'TD_101828', 'TD_100343', 'TD_100345', 'TD_165029',
        'TD_103246', 'TD_103247', 'TD_102171', 'TD_102170', 'TD_103031', 'TD_164023',
        'TD_103040', 'TD_103960',
    ),
    # Shun Lee Tsuen Road southern connection via Hip Wo Street.
    (
        'TD_100178', '-TD_100177', 'TD_100321', 'TD_99992', 'TD_99997', 'TD_99996',
        'TD_99998', 'TD_100160', 'TD_100158',
    ),
    # Shun Lee Tsuen Road and Lee On Road return.
    (
        'TD_100178', '-TD_100177', 'TD_100321', 'TD_99992', 'TD_99997', 'TD_99993',
        'TD_100012', 'TD_100011', 'TD_100177', 'TD_100194',
    ),
)
