"""Reviewed Transport Department street connections in Wong Tai Sin and Tsz Wan Shan."""

# Source order follows the pinned WGS84 centreline archive.
SOURCE_IDS = (
    'TD_103364', 'TD_103285', 'TD_103268', 'TD_103331', 'TD_261452', 'TD_103838',
    'TD_283206', 'TD_102962', 'TD_103839', 'TD_103286', 'TD_296300',
)
SOURCE_FEATURES_SHA256 = '2856d62abc84dda38d67aab33f137ebdfd832cd8b6f6b467433b816102b5c0d1'

# Keep the narrow terminal and estate lanes clear of their surveyed buildings.
WIDTHS = {'TD_261452': 8.0, 'TD_103286': 9.0, 'TD_296300': 11.5}

CONNECTION_PATHS = (
    # Chuk Yuen bus terminus and Po Kong Village Road public bus turn.
    ('TD_269064', 'TD_103268', 'TD_103299'),
    ('TD_103306', 'TD_103331', 'TD_103311'),
    # South terminus departure from Yuk Wah Street to eastbound Po Kong Village Road.
    ('TD_103283', 'TD_103282', 'TD_103364', 'TD_103285', 'TD_296300', 'TD_103286', 'TD_103290', 'TD_103289'),
    # The Lung Cheung Road bus lane rejoins the existing Choi Hung Road network.
    ('TD_103841', 'TD_102962', 'TD_283206', 'TD_103838', 'TD_103839', 'TD_102871'),
    # Routes 20, 37A and 37M use this connector between branches of Sheung Fung Street.
    ('TD_104118', 'TD_261452', 'TD_260164'),
    ('TD_260162', '-TD_261452', '-TD_104118'),
)
