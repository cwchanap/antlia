"""Check the corrected northwest itineraries against the reviewed TD archives."""
import hashlib
import math

from shapely.geometry import LineString

from check_wong_tai_sin_district import TURN_SHA256, check_turns
from export_runtime_harbour import encode as encode_runtime_harbour
from import_kwun_tong import encode, extract_td_features
from import_map import local
from import_tunnel import WONG_TAI_SIN_CENTERLINE_SHA256
from native_road_directions import reversed_digitization
from import_drive_directions import orient, survey_directions


ROUTES_NAME = 'northwest-drive-routes.json'
DIRECTION_SURVEY = 'northwest-drive-road-directions.json'
DIRECTION_SURVEY_SHA256 = '582942b3366c1d3225564b43b0bfb5ed916db12637910c42451b5cdbd48f8078'
NORTHWEST_INDEX = 8
NORTHWEST_PATH = (
    '-TD_106300', 'TD_106342', '-TD_106291', '-TD_106088', '-TD_106089', '-TD_106094',
    '-TD_106034', '-TD_106260', '-TD_106296', '-TD_106293', '-TD_106330', 'TD_106373',
    'TD_106375', '-TD_272324', '-TD_107090', '-TD_106632', '-TD_106633', '-TD_106634',
    '-TD_106549', '-TD_9003', '-TD_7659', 'TD_7370', '-TD_9004', '-TD_7364', '-TD_8345',
    'TD_9375', '-TD_7413', '-TD_7684', '-TD_7995', '-TD_7379', '-TD_9350', '-TD_7721',
    '-TD_8974', '-TD_9613', '-TD_8327', '-TD_116396', '-TD_8024', '-TD_9383', '-TD_9654',
    '-TD_272311', '-TD_9021', '-TD_7675', '-TD_9000', '-TD_272312', '-TD_9626', '-TD_9040',
)
REPLACEMENTS = (
    (9, 'TD_59597', 'TD_58626', (
        'TD_59597', 'TD_58238', 'TD_57308', 'TD_58641', 'TD_56881', 'TD_60023',
        'TD_57741', '-TD_57285', 'TD_58718', 'TD_59173', 'TD_59140', 'TD_60080',
        '-TD_58246', 'TD_59623', 'TD_58626',
    )),
    (10, 'TD_58683', '-TD_93342', (
        'TD_58683', 'TD_60035', 'TD_96023', 'TD_93253', 'TD_93038', '-TD_272365',
        '-TD_93223', '-TD_93097', '-TD_272366', '-TD_93095', '-TD_93093', 'TD_93089',
        'TD_92985', 'TD_92983', '-TD_93396', '-TD_93342',
    )),
    (11, 'TD_93201', 'TD_96551', (
        'TD_93421', 'TD_93225', 'TD_93117', 'TD_96549', 'TD_96548', 'TD_96551',
    )),
)


def compile_routes(harbour, centerline_archive, turn_archive, data):
    northwest = harbour['routes'][NORTHWEST_INDEX]
    northwest_ids = {member.lstrip('-') for member in NORTHWEST_PATH}
    routes = [{'index': NORTHWEST_INDEX, 'name': northwest['name'], 'source_ids': list(NORTHWEST_PATH)}]
    for index, first, last, replacement in REPLACEMENTS:
        original = harbour['routes'][index]
        members = original['source_ids']
        start = members.index(first)
        end = members.index(last, start)
        signed = members[:start] + list(replacement) + members[end + 1:]
        routes.append({'index': index, 'name': original['name'], 'source_ids': signed})

    # All itinerary sections are in the retained harbour map.
    selected = {member.lstrip('-') for route in routes for member in route['source_ids']}
    official = {f['properties']['source_id']: f for f in extract_td_features(centerline_archive, selected)}
    roads = {road['id']: road for road in harbour['roads'] if road['id'] in selected}
    if roads.keys() != official.keys():
        raise ValueError('The corrected northwest drives require existing road sections')
    if hashlib.sha256((data / DIRECTION_SURVEY).read_bytes()).hexdigest() != DIRECTION_SURVEY_SHA256:
        raise ValueError('Use the reviewed TD native digitization for the Lai Chi Kok drive')
    native_reversed = reversed_digitization(data, official.values(), DIRECTION_SURVEY, northwest_ids)

    for ident, road in roads.items():
        source = LineString([local(point) for point in official[ident]['geometry']['coordinates']])
        sampled = LineString([(x, z) for x, _, z in road['points']])
        if (sampled.hausdorff_distance(source) > 1
                or any(math.dist(sampled.coords[i], source.coords[i]) >= .12 for i in (0, -1))):
            raise ValueError(f'The retained northwest road differs from the reviewed TD alignment: {ident}')

    # Preserve the original authoring endpoints in the intermediate package.
    # Validate travel and turns in the surveyed order used by the playable guides.
    signs, _, _ = survey_directions()
    turn_paths = []
    for route in routes:
        directed = orient(route['source_ids'], signs)
        turn_path = []
        for member in directed:
            ident = member.lstrip('-')
            properties = official[ident]['properties']
            if properties['TRAVEL_DIRECTION'] != ('1' if signs[ident] == 0 else '3'):
                raise ValueError('Changed travel direction at ' + ident)
            if ident in northwest_ids and signs[ident] and (ident in native_reversed) != member.startswith('-'):
                raise ValueError('Conflicting native direction surveys for ' + ident)
            turn_path.append(str(properties['ROUTE_ID']))
        turn_paths.append(turn_path)
        previous = None
        for member in route['source_ids']:
            reverse = member.startswith('-')
            ident = member.lstrip('-')
            points = roads[ident]['points']
            first, last = (points[-1], points[0]) if reverse else (points[0], points[-1])
            if previous is None:
                start = first
            elif math.dist(previous, first) >= .12:
                raise ValueError(f'The corrected northwest drive has an open join: {member}')
            previous = last
        old = harbour['routes'][route['index']]['points']
        if math.dist(start, old[0]) >= .12 or math.dist(previous, old[-1]) >= .12:
            raise ValueError(f'The corrected northwest drive has an unexpected endpoint: {route["name"]}')
    check_turns(turn_archive, *turn_paths, label='ANTILA_NORTHWEST_DRIVE_TURNS_OK')

    return encode({
        'metadata': {
            'version': 1,
            'base_runtime_sha256': hashlib.sha256(encode_runtime_harbour(harbour).encode()).hexdigest(),
            'centerline_archive_sha256': WONG_TAI_SIN_CENTERLINE_SHA256,
            'turn_archive_sha256': TURN_SHA256,
            'native_direction_survey_sha256': DIRECTION_SURVEY_SHA256,
        },
        'routes': routes,
    })
