"""Reviewed Transport Department roads between Choi Hung and Choi Wan."""

# TD prohibition 17001 applies to public light buses on the signed TD_270323 leg.
NORTH_SOURCE_IDS = (
    'TD_270803', 'TD_103875', 'TD_274343', 'TD_274483', 'TD_164022', 'TD_103933',
    'TD_103427', '-TD_103248', '-TD_103246', 'TD_141093', 'TD_141092', 'TD_141085',
    'TD_141084', 'TD_260648', '-TD_141098', 'TD_141104', '-TD_141105', '-TD_141106',
    'TD_141108', '-TD_164724', 'TD_141109', '-TD_271748', '-TD_141111', '-TD_270323',
    'TD_141356', '-TD_116077', '-TD_261499', '-TD_103239', 'TD_103252', 'TD_103251',
    'TD_103934', 'TD_260178', 'TD_260177', 'TD_260176', 'TD_103053', 'TD_103052',
    'TD_103967', 'TD_103966', 'TD_265782',
)

ITINERARIES = (
    ('Choi Hung → Choi Wan via New Clear Water Bay Road', list(NORTH_SOURCE_IDS)),
)

# Selected records in the pinned WGS84 archive's order.
SOURCE_IDS = (
    'TD_103933', 'TD_141356', 'TD_141109', 'TD_164724', 'TD_116077', 'TD_103246',
    'TD_103248', 'TD_103427', 'TD_141084', 'TD_141085', 'TD_141092', 'TD_141093',
    'TD_141098', 'TD_141104', 'TD_141105', 'TD_141106', 'TD_260648', 'TD_141108',
    'TD_103239', 'TD_274343', 'TD_274483', 'TD_103875', 'TD_164022', 'TD_270323',
    'TD_271748', 'TD_141111', 'TD_261499',
)
SOURCE_FEATURES_SHA256 = '8e7ce1373a72233c26db20604fb693697a16d74134896ab332412194a6775e74'

WIDTHS = {}
