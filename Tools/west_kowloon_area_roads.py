"""Reviewed surface streets around West Kowloon Station and Austin Road."""

# Transport Department CENTERLINE archive order.
SOURCE_IDS = (
    'TD_106873', 'TD_105304', 'TD_105310', 'TD_105320', 'TD_105424', 'TD_105427', 'TD_105444',
    'TD_261005', 'TD_261017', 'TD_130156', 'TD_105623', 'TD_106871', 'TD_105417', 'TD_105430', 'TD_164076',
)
SOURCE_FEATURES_SHA256 = '5128131edc5e6401fc7b62d6ba04a3b51d5ff21a4972847ec02bcd3fd44d2349'

WIDTHS = {}

CONNECTION_PATHS = (
    # Public station exit from Jordan via Wui Man and Wui Cheung to Canton, Austin and Shanghai.
    ('TD_109956', 'TD_106874', '-TD_261004', 'TD_261007', 'TD_261017', 'TD_261005', '-TD_261011',
     'TD_261012', 'TD_130156', 'TD_105430', 'TD_106873', 'TD_164076', 'TD_105417', '-TD_105320',
     'TD_106871', 'TD_105427', '-TD_105444', 'TD_105304', 'TD_105310', 'TD_105424', 'TD_106740'),
    # Austin Road West's missing surface connection by Kowloon Station.
    ('TD_260908', 'TD_105623', 'TD_105634', 'TD_105633', 'TD_105632'),
)
