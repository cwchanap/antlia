"""Surveyed Hing Wah Street West, Lai Po Road and Lin Cheung Road connections."""
from import_tunnel import STONECUTTERS_RETURN_LOOP
from native_road_directions import reversed_digitization as match_directions

SOURCE_IDS = (
    'TD_7988', 'TD_9631', 'TD_112051', 'TD_8659', 'TD_8330', 'TD_9648',
    'TD_9616', 'TD_9622', 'TD_7403', 'TD_8316', 'TD_7404', 'TD_9321',
)
SOURCE_FEATURES_SHA256 = 'fd26fc267e453c7cdf982ff8548c59d42dc14624fdbd228ad783093faa5f9f2d'

DIRECTION_SURVEY = 'sham-shui-po-road-directions.json'
DIRECTION_SURVEY_SHA256 = 'dc27ab613fa8f053fd224f2fd487fe7cb1f234e2450ea2578bffa522241c76b8'

# An 8 m carriageway preserves the building setback on the eastern approach.
WIDTHS = {'TD_9622': 8.0}

# Signs select the orientation of the packaged KMZ samples.
CONNECTION_PATHS = (
    ('-TD_8691', '-TD_8316', '-TD_9631', '-TD_112051', '-TD_7988', '-TD_8330',
     '-TD_111688', '-TD_7404', '-TD_9616', '-TD_9648', '-TD_266883'),
    ('-TD_7997', '-TD_8022', '-TD_9622', '-TD_7403', '-TD_8666'),
    ('-TD_111688', '-TD_7404', '-TD_9321', '-TD_8022', '-TD_9622', '-TD_7403', '-TD_8666'),
    ('-TD_8691', '-TD_8659', '-TD_9619'),
)
PHYSICAL_DRIVE_PATHS = CONNECTION_PATHS
# The 603-road and first 614-road editions used these unsigned KMZ paths in reverse order.
LEGACY_CONNECTION_PATHS = tuple(tuple(member.removeprefix('-') for member in reversed(path))
                                for path in CONNECTION_PATHS)


def waterfront_reversed_digitization(data, features):
    required = {member.lstrip('-') for path in CONNECTION_PATHS for member in path}
    required.update(member.lstrip('-') for member in STONECUTTERS_RETURN_LOOP)
    required.update(('TD_7415', 'TD_8040', 'TD_9002'))
    return match_directions(data, features, DIRECTION_SURVEY, required)


def stonecutters_itineraries(loop):
    """Cover TD turn restrictions across the guide's forks and subsequent merges."""
    through, shipyard, roundabout, lin_cheung = CONNECTION_PATHS
    main = ('-TD_7415', *loop, '-TD_9002')
    waterfront = ('-TD_7415', '-TD_8040', *through)
    join = main.index(through[-1])
    waterfront_return = waterfront + main[join + 1:]
    return [
        main,
        main[:main.index(shipyard[0])] + shipyard + main[main.index(shipyard[-1]) + 1:],
        waterfront_return,
        waterfront_return[:waterfront_return.index(shipyard[0])] + shipyard + main[main.index(shipyard[-1]) + 1:],
        waterfront[:waterfront.index(roundabout[0])] + roundabout + main[main.index(roundabout[-1]) + 1:],
        ('-TD_7415', '-TD_8040', *lin_cheung),
    ]
