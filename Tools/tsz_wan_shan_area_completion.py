"""Reviewed public connections at Choi Hung Road and Lung Cheung Road."""

# Source order follows the pinned Transport Department centreline archive.
SOURCE_IDS = (
    'TD_102853', 'TD_103846', 'TD_102854', 'TD_102855', 'TD_103840',
)
SOURCE_FEATURES_SHA256 = 'c469897ca9573006a3cbc421e6e049c16f618ca2abbc02a6c35e0b127e6a78e0'
WIDTHS = {}

CONNECTION_PATHS = (
    ('TD_103838', 'TD_103840', 'TD_102857'),
    ('-TD_102857', '-TD_102855', 'TD_102854', 'TD_102961'),
    ('TD_103862', 'TD_103846', 'TD_102853', 'TD_102855', '-TD_102858'),
)
