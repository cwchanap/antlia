"""Surveyed Lung Cheung Road carriageways and the Lung Cheung Road Lookout approach."""
from native_road_directions import reversed_digitization as match_directions

SOURCE_IDS = (
    'TD_163988', 'TD_260864', 'TD_260840', 'TD_108074', 'TD_108073', 'TD_260859',
    'TD_260867', 'TD_260863', 'TD_260866', 'TD_108069', 'TD_260865',
)
SOURCE_FEATURES_SHA256 = 'e220cd40a44fb45f5778673f1e2301db5604a17f40d881b2bf49a8e99834de0b'
DIRECTION_SURVEY = 'beacon-hill-road-directions.json'
DIRECTION_SURVEY_SHA256 = '297eb7e14d183c1d5ea9255c8de0f5eb7d8c2b70107f9e46241ab533495a77fb'
WIDTHS = {}

# The signs refer to the sampled KMZ lines, including the retained approaches.
CONNECTION_PATHS = (
    ('-TD_107790', '-TD_260867', '-TD_108074', '-TD_108075'),
    ('-TD_107790', '-TD_260865', 'TD_260840', 'TD_108069', '-TD_163988',
     '-TD_108069', '-TD_260840', '-TD_260866', '-TD_108074', '-TD_108075'),
    ('-TD_260839', '-TD_260864', '-TD_107788'),
    ('-TD_260839', '-TD_260859', '-TD_108073', '-TD_260863', '-TD_260862', '-TD_107788'),
)
PHYSICAL_DRIVE_PATHS = CONNECTION_PATHS


def reversed_digitization(data, features):
    ids = {member.lstrip('-') for path in CONNECTION_PATHS for member in path}
    return match_directions(data, features, DIRECTION_SURVEY, ids)
