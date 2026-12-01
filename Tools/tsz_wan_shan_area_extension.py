"""Reviewed Transport Department connections around Chuk Yuen and Choi Hung."""

# Source order follows the pinned WGS84 centreline archive.
SOURCE_IDS = (
    'TD_102733', 'TD_103029', 'TD_103864', 'TD_103028', 'TD_102947', 'TD_102944',
    'TD_107775', 'TD_108011',
)
SOURCE_FEATURES_SHA256 = 'b961cb06ab3bcd151267f6bb5fea0fc27d02ff81cca4ad3ac91352c81df6a8b0'

# Preserve the retained Choi Hung buildings and Lion Rock Park paving.
WIDTHS = {'TD_103029': 8.0, 'TD_103028': 8.0, 'TD_108011': 9.5}

CONNECTION_PATHS = (
    # Connect Lung Cheung Road to Chuk Yuen Road via the Lion Rock Park slip road.
    ('TD_103772', 'TD_108011', 'TD_107775', 'TD_107841'),
    # Franchised buses connect Prince Edward Road East and the Choi Hung network.
    ('TD_103030', 'TD_103029', 'TD_103028', 'TD_103009'),
    ('TD_103828', 'TD_103864', 'TD_103028', 'TD_103009'),
    # Yin Hing Street to Choi Hung Road, and Sze Mei Street to Choi Yee Lane.
    ('TD_102734', 'TD_102733', 'TD_102743'),
    ('TD_261187', 'TD_102947', 'TD_102944', 'TD_102945'),
)
