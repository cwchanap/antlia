"""Reviewed public approach to Hong Kong West Kowloon Station."""

# Transport Department CENTERLINE archive order.
SOURCE_IDS = (
    'TD_260882', 'TD_261006', 'TD_261007', 'TD_261010', 'TD_261011', 'TD_105431', 'TD_261012',
)
SOURCE_FEATURES_SHA256 = 'e81a75abe50757262cf906f8c596640c275db888544ed1d03a3625088ee0a29e'
WIDTHS = {}

ITINERARIES = (
    ('West Kowloon Station approach', [
        'TD_105306', 'TD_105431', 'TD_261010', '-TD_261012', 'TD_261011', 'TD_260882',
        'TD_261006', '-TD_261007', 'TD_261004', 'TD_261069', 'TD_106872', 'TD_105437',
        'TD_105618', 'TD_106917',
    ]),
)
