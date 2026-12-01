"""Transport Department Austin Road West to Lin Cheung Road underpass connection."""

# Transport Department CENTERLINE archive order.
SOURCE_IDS = (
    'TD_260977', 'TD_260982', 'TD_260985', 'TD_260975', 'TD_260936',
    'TD_260935', 'TD_260889', 'TD_260898', 'TD_260983',
)
SOURCE_FEATURES_SHA256 = '269772711be57833e5c76a21128753e6099c3b99177c7d62e2d72612e182d466'
SURVEY_SHA256 = {'austin-road-underpass-survey.geojson': '98cfb3f624b58d28a01bf10e818838eb6a80a6ba0de181027d94b4206f44cdad'}

WIDTHS = dict.fromkeys(SOURCE_IDS, 10.5)

CONNECTION_PATHS = (
    ('TD_105320', 'TD_260935', 'TD_260936', 'TD_260889', 'TD_260898',
     'TD_260983', 'TD_260985', 'TD_260982', 'TD_260977', 'TD_260975', 'TD_106874'),
)

# The Transport Department archive gives relative levels and no usable elevations.
# The authored floor follows the EPD's depressed road and lower through-underpass
# layout (AEIAR-141/2009, sections 2.3–2.5). TD notice 85246 confirms the signed
# Austin Road West to Lin Cheung Road northbound movement.
# Each pair is source chainage and game height in metres, in source order.
UNDERPASS_PROFILES = {
    'TD_260889': ((0.0, 0.0), (10.0, 0.0), (137.906, -6.2)),
    'TD_260898': ((0.0, -6.2), (35.0224, -6.2)),
    'TD_260983': ((0.0, -6.2), (191.0286, -6.2)),
    'TD_260985': ((0.0, -6.2), (61.4521, -6.2)),
    'TD_260982': ((0.0, -6.2), (94.0, -6.2), (224.0, 0.0), (248.9333, 0.0)),
}

# Portal stations are authored within the government alignment to clear the retained scene.
COVERED_RANGES = {
    'TD_260898': ((0.0, 35.0224),),
    'TD_260983': ((0.0, 191.0286),),
    'TD_260985': ((0.0, 61.4521),),
    'TD_260982': ((0.0, 94.0),),
}
