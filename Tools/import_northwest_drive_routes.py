"""Check the corrected northwest itineraries against the reviewed TD archives."""
import hashlib
import math

from shapely.geometry import LineString

from check_wong_tai_sin_district import TURN_SHA256, check_turns
from export_runtime_harbour import encode as encode_runtime_harbour
from import_kwun_tong import encode, extract_td_features
from import_map import local
from import_tunnel import WONG_TAI_SIN_CENTERLINE_SHA256


ROUTES_NAME = 'northwest-drive-routes.json'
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


def compile_routes(harbour, centerline_archive, turn_archive):
    routes = []
    for index, first, last, replacement in REPLACEMENTS:
        original = harbour['routes'][index]
        members = original['source_ids']
        start = members.index(first)
        end = members.index(last, start)
        signed = members[:start] + list(replacement) + members[end + 1:]
        routes.append({'index': index, 'name': original['name'], 'source_ids': signed})

    # The map already loads every section. Validate their current source directions and alignment.
    preceding_members = harbour['routes'][routes[0]['index'] - 1]['source_ids']
    preceding = [member.lstrip('-') for member in preceding_members[-7:]]
    selected = set(preceding) | {member.lstrip('-') for route in routes for member in route['source_ids']}
    official = {f['properties']['source_id']: f for f in extract_td_features(centerline_archive, selected)}
    roads = {road['id']: road for road in harbour['roads'] if road['id'] in selected}
    if roads.keys() != official.keys():
        raise ValueError('The corrected northwest drives require existing road sections')

    for ident, road in roads.items():
        source = LineString([local(point) for point in official[ident]['geometry']['coordinates']])
        sampled = LineString([(x, z) for x, _, z in road['points']])
        if (sampled.hausdorff_distance(source) > 1
                or any(math.dist(sampled.coords[i], source.coords[i]) >= .12 for i in (0, -1))):
            raise ValueError(f'The retained northwest road differs from the reviewed TD alignment: {ident}')

    turn_path = [official[ident]['properties']['ROUTE_ID'] for ident in preceding]
    for route in routes:
        previous = None
        for member in route['source_ids']:
            reverse = member.startswith('-')
            ident = member.lstrip('-')
            properties = official[ident]['properties']
            if properties['TRAVEL_DIRECTION'] not in (('1', '2') if reverse else ('1', '3')):
                raise ValueError(f'The corrected northwest drive goes against the TD direction: {member}')
            points = roads[ident]['points']
            first, last = (points[-1], points[0]) if reverse else (points[0], points[-1])
            if previous is None:
                start = first
            elif math.dist(previous, first) >= .12:
                raise ValueError(f'The corrected northwest drive has an open join: {member}')
            previous = last
            turn_path.append(properties['ROUTE_ID'])
        old = harbour['routes'][route['index']]['points']
        if math.dist(start, old[0]) >= .12 or math.dist(previous, old[-1]) >= .12:
            raise ValueError(f'The corrected northwest drive changes its endpoints: {route["name"]}')
    check_turns(turn_archive, turn_path, label='ANTILA_NORTHWEST_DRIVE_TURNS_OK')

    return encode({
        'metadata': {
            'version': 1,
            'base_runtime_sha256': hashlib.sha256(encode_runtime_harbour(harbour).encode()).hexdigest(),
            'centerline_archive_sha256': WONG_TAI_SIN_CENTERLINE_SHA256,
            'turn_archive_sha256': TURN_SHA256,
        },
        'routes': routes,
    })
