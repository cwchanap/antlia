"""Reviewed surface links from West Kowloon Station to Jordan, Yau Ma Tei and Olympic."""

# Transport Department CENTERLINE archive order.
SOURCE_IDS = (
    'TD_105420', 'TD_105421', 'TD_105422', 'TD_105423', 'TD_106870', 'TD_260673', 'TD_105319',
    'TD_285612', 'TD_105656', 'TD_261008', 'TD_268285', 'TD_273263', 'TD_273264', 'TD_261067',
    'TD_105732', 'TD_105733', 'TD_105734', 'TD_105737', 'TD_105738', 'TD_105524', 'TD_109965',
    'TD_105528', 'TD_105529', 'TD_105503', 'TD_261020', 'TD_261021', 'TD_105311', 'TD_105318',
    'TD_105520', 'TD_105543', 'TD_133676', 'TD_106973', 'TD_106948', 'TD_106957', 'TD_106961',
    'TD_261013', 'TD_261014', 'TD_261016', 'TD_105752', 'TD_271754', 'TD_261022', 'TD_105481',
    'TD_105511', 'TD_260674', 'TD_260675', 'TD_105531', 'TD_105532', 'TD_105659', 'TD_105577',
    'TD_105578', 'TD_105745', 'TD_105751', 'TD_105530',
)
SOURCE_FEATURES_SHA256 = 'eb21a07485782d52997c8fe35c182b82012f3e86df4856e63430dc75da1bc359'

WIDTHS = {}

CONNECTION_PATHS = (
    # Canton Road northbound to Jordan Road and the Bowring Street link to Shanghai Street.
    ('-TD_105417', 'TD_106870', 'TD_105423', 'TD_105422', 'TD_105421', 'TD_105420', 'TD_106866'),
    ('-TD_105417', 'TD_106870', 'TD_105319', 'TD_105318', 'TD_105311', 'TD_105310'),
    # Wui Man Road northbound carriageway outside the railway station.
    ('TD_261017', 'TD_261016', 'TD_261014', '-TD_261013', 'TD_261011'),
    # Both Jordan Road approaches via Hoi Wang Road to Yan Cheung Road and Kansu Street.
    ('TD_261068', 'TD_261067', 'TD_261020', 'TD_261022', 'TD_260673', '-TD_260674', 'TD_260675',
     'TD_105520', 'TD_285612', 'TD_105543', 'TD_285607'),
    ('-TD_260879', 'TD_261008', 'TD_261021', 'TD_261020', 'TD_261022', 'TD_260673', '-TD_260674',
     'TD_260675', 'TD_105520', 'TD_285612', 'TD_105543', 'TD_285607'),
    # Hoi Ting Road in both directions from the retained street network.
    ('TD_105739', '-TD_105745', '-TD_105751', '-TD_271754', '-TD_105752', '-TD_105659',
     'TD_105577', 'TD_105530', 'TD_105532', 'TD_105642'),
    ('-TD_105642', '-TD_105532', '-TD_105530', 'TD_105531', 'TD_105578', 'TD_105659', 'TD_105752',
     'TD_271754', 'TD_105751', 'TD_105745', 'TD_105656', 'TD_105677'),
    # Cherry Street's eastbound and westbound carriageways.
    ('TD_106975', 'TD_133676', 'TD_106973', 'TD_106948', 'TD_106956'),
    ('TD_106962', 'TD_106961', 'TD_106957', '-TD_106975'),
    # Hoi Wang Road by Olympian City and its Lai Cheung Road exit.
    ('-TD_105642', '-TD_105532', 'TD_105528', 'TD_105737', 'TD_273263', 'TD_268285', 'TD_105733',
     'TD_105732', '-TD_105739'),
    ('TD_105678', '-TD_105656', '-TD_105732', 'TD_105734', 'TD_109965', 'TD_273264', 'TD_105738',
     '-TD_105528', '-TD_105529', 'TD_105524', 'TD_105503', 'TD_105481', 'TD_105511', 'TD_105609'),
)
