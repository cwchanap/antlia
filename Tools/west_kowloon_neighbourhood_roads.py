"""Surveyed connections through West Kowloon Station, Jordan and west Tai Kok Tsui."""

# Transport Department CENTERLINE archive order.
SOURCE_IDS = (
    'TD_105321', 'TD_109982', 'TD_109983', 'TD_109984', 'TD_109985', 'TD_109986', 'TD_106730',
    'TD_105828', 'TD_105416', 'TD_105426', 'TD_105896', 'TD_105819', 'TD_105920', 'TD_105925',
    'TD_105322', 'TD_105410', 'TD_105443', 'TD_163801', 'TD_105909', 'TD_105910', 'TD_105948',
    'TD_105949', 'TD_106953', 'TD_106767', 'TD_105389', 'TD_105392', 'TD_105396', 'TD_105407',
    'TD_105447', 'TD_105448', 'TD_105460', 'TD_106014', 'TD_106015', 'TD_107005', 'TD_106869',
    'TD_106979', 'TD_106980', 'TD_106989', 'TD_106959', 'TD_105491', 'TD_285608', 'TD_106901',
    'TD_106908', 'TD_105482', 'TD_105504', 'TD_106886', 'TD_105323', 'TD_105539', 'TD_105492',
    'TD_105393', 'TD_261015', 'TD_261286', 'TD_105449', 'TD_106876', 'TD_105459', 'TD_105514',
    'TD_105515', 'TD_106895', 'TD_106900', 'TD_105510', 'TD_106879', 'TD_106897', 'TD_106978',
    'TD_105944', 'TD_106894', 'TD_105950', 'TD_105942', 'TD_106898', 'TD_105946', 'TD_105897',
    'TD_105924', 'TD_106965', 'TD_105303', 'TD_105391', 'TD_105395', 'TD_105390', 'TD_106132',
)
SOURCE_FEATURES_SHA256 = 'ed81944f546869def1b71b51e933d8bc14e573010b3b781bb6eabfecd23316ed'

WIDTHS = {
    'TD_105491': 10.0,
    'TD_105514': 11.0,
    'TD_105515': 11.0,
}

CONNECTION_PATHS = (
    # Cherry to Tong Mi east approach.
    ('TD_106961', 'TD_106965', 'TD_106953', '-TD_106978', 'TD_106970'),
    # Ferry north approach.
    ('TD_105468', 'TD_105515', 'TD_106895', 'TD_106908', 'TD_163825'),
    # Ferry to Man Wui.
    ('TD_105411', 'TD_105426', 'TD_105395', 'TD_105433'),
    # Ferry to Jordan central.
    ('TD_105295', 'TD_106876', 'TD_105449', 'TD_105448', 'TD_106738'),
    # Ferry to Kansu.
    ('TD_105398', 'TD_105447', 'TD_105539', 'TD_285607'),
    # Ferry to west Jordan.
    ('TD_285612', 'TD_285608', 'TD_105323', 'TD_105416', '-TD_105447', 'TD_106738'),
    # Ferry near Yan Cheung.
    ('TD_105520', 'TD_105492', 'TD_105323', 'TD_105324'),
    # Ferry parallel return.
    ('-TD_106738', '-TD_105448', 'TD_105396', 'TD_105407', 'TD_105410', 'TD_105426', 'TD_105460',
     'TD_105459', '-TD_106876', '-TD_105295'),
    # Hoi Wang Lai Cheung east.
    ('-TD_106893', 'TD_106900', 'TD_106879', 'TD_105510', 'TD_106897', '-TD_106901', 'TD_106894',
     'TD_105511'),
    # Hoi Wang Lai Cheung west.
    ('TD_105503', 'TD_105482', 'TD_106886', 'TD_106901', 'TD_106898', 'TD_105609'),
    # Hoi Ting to Hoi Wang east.
    ('-TD_105642', 'TD_105504', 'TD_105503'),
    # Canton Austin exit.
    ('-TD_105422', 'TD_105392', 'TD_106873'),
    # Canton north to west approach.
    ('TD_105306', 'TD_105389', '-TD_105421'),
    # Austin to Canton.
    ('TD_105444', 'TD_105443', 'TD_106869', 'TD_105320'),
    # Kwun Chung to Austin.
    ('TD_105318', 'TD_105391', 'TD_106869', 'TD_105320'),
    # Kwun Chung via Min Street.
    ('TD_105310', 'TD_105303', 'TD_105390', 'TD_105311'),
    # Wui Cheung east connection.
    ('TD_130156', 'TD_105321', 'TD_105393', '-TD_105422'),
    # Wui Cheung west through Canton.
    ('-TD_105421', '-TD_105393', 'TD_105322', 'TD_261010'),
    # Wui Man south frontage.
    ('TD_261013', 'TD_261286', 'TD_261015', 'TD_261014'),
    # Fuk Tsun east.
    ('TD_137853', 'TD_105920', 'TD_109984', 'TD_105909', 'TD_105948', 'TD_109986', 'TD_106730',
     'TD_105943'),
    # Fuk Tsun west from Ivy.
    ('TD_105947', 'TD_105950', 'TD_105949', 'TD_109986', 'TD_109985', 'TD_105946', 'TD_105921'),
    # Anchor Ash.
    ('TD_137853', 'TD_105920', 'TD_109983', 'TD_105924', 'TD_105925', 'TD_105923'),
    # Anchor from Tong Mi.
    ('TD_106975', 'TD_106980', 'TD_163801', 'TD_106959', '-TD_106989', 'TD_105819', 'TD_105910',
     'TD_105925', 'TD_105923'),
    # West Tai Kok Tsui local grid.
    ('-TD_105943', 'TD_105942', 'TD_105944', 'TD_105897', '-TD_105909', 'TD_109982', 'TD_105924',
     'TD_105925', 'TD_105923'),
    # Bedford Fir Tong Mi.
    ('TD_106017', 'TD_106014', 'TD_107005', 'TD_105828', 'TD_105896', 'TD_106004'),
    # Tong Mi to Olympic.
    ('TD_137853', 'TD_106989', 'TD_106979', '-TD_106980', '-TD_106975'),
    # Tong Mi Street east.
    ('TD_106101', 'TD_106015', '-TD_106016'),
    # Mong Kok west via Sycamore.
    ('-TD_106075', 'TD_106767', 'TD_106766'),
    # Olympic Ching Ping.
    ('TD_105468', 'TD_105514', 'TD_105491', 'TD_274887'),
    # Hoi Fai Road.
    ('TD_106133', 'TD_106132', 'TD_284106'),
)
