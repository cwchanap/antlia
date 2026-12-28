"""Compile the legal direction of every retained road, and playable signs for the guided drives, from the native TD
digitisation. The authoring extracts stay intact."""
import argparse
import gzip
import hashlib
import json
import math
from pathlib import Path

from pyproj import Transformer
from shapely import LineString

from import_map import local

DATA = Path(__file__).resolve().parents[1] / 'Data'
SURVEY = 'drive-direction-survey.json.gz'
SHA256 = 'ae11bb04b870a95e1994d2111304a2425cf81ee77e8fd989e2f10dce513f6bb5'
OUTPUT = 'drive-directions.json'
SOURCES = ('cross-harbour-source.geojson', 'kowloon-area-source.geojson', 'sha-tin-road-source.geojson')
# TD's KMZ writes a one-way line against its traffic, and the game stores the lines in that order.
SIGNS = {'1': 0, '3': -1}
# TD made Yip Shing Street one-way on 9 November 2026, after the extract.
AMENDED = {'TD_60060': '3'}


def read(name):
    return json.loads((DATA / name).read_bytes())


def source_features():
    return {f['properties']['source_id']: f for name in SOURCES for f in read(name)['features']}


def survey_directions():
    raw = (DATA / SURVEY).read_bytes()
    if hashlib.sha256(raw).hexdigest() != SHA256:
        raise ValueError('Review the changed native direction and turn survey')
    survey = json.loads(gzip.decompress(raw))
    features = source_features()
    project = Transformer.from_crs(4326, survey['crs'], always_xy=True)
    signs = {}
    numbers = {}
    for key, (number, code, points) in survey['roads'].items():
        feature = features[key]
        attr = feature['properties']
        if int(attr['ROUTE_ID']) != number or str(code) != attr['TRAVEL_DIRECTION'] or code not in (1, 3):
            raise ValueError(f'Unrecognised TD section or direction for {key}')
        kmz = LineString([project.transform(*p[:2]) for p in feature['geometry']['coordinates']])
        native = LineString(points)
        # The Jordan Valley alignment changed by 3.06 m between the two releases.
        # Require one unique orientation, even around loops with coincident endpoints.
        tolerance = 3.1 if key == 'TD_284885' else .4

        def matches(reverse):
            return all(kmz.interpolate(i / 100, normalized=True).distance(
                native.interpolate((100 - i if reverse else i) / 100, normalized=True)) < tolerance
                       for i in range(101))

        forward, backward = matches(False), matches(True)
        if forward == backward:
            raise ValueError(f'Ambiguous native geometry for {key}')
        signs[key] = 0 if code == 1 else (-1 if backward else 1)
        numbers[key] = number
    blocked = {}
    for turn, members, include, exclude in survey['restrictions']:
        # The playable double-decker is a franchised bus. Honour part-time bans conservatively.
        if 'FB' not in exclude.split(',') and set(include.split(',')) & {'ALL', 'FB', 'BUS', 'NA', '&lt;Null&gt;'}:
            blocked[tuple(members)] = turn
    return signs, numbers, blocked


def retained_directions(surveyed):
    """The legal direction of every retained section along its stored points: -1 against them, 0 both ways."""
    codes = {key: f['properties']['TRAVEL_DIRECTION'] for key, f in source_features().items()} | AMENDED
    signs = {key: SIGNS[code] for key, code in sorted(codes.items())}
    if any(signs[key] != sign for key, sign in surveyed.items()):
        raise ValueError('A surveyed one-way line does not run against its traffic')
    return signs


def side_street_directions():
    """The same for the side streets of Nathan Road, in the order of nathan-road.json, which holds no section numbers."""
    def key(points):
        return tuple((round(x, 3), round(z, 3)) for x, z in points)

    codes = {key(map(local, f['geometry']['coordinates'])): f['properties']['travel_direction']
             for f in read('roads.geojson')['features']}
    return [SIGNS[codes[key(road['points'])]] for road in read('nathan-road.json')['side_roads']]


def reverse(path):
    return [s[1:] if s.startswith('-') else '-' + s for s in reversed(path)]


def orient(path, signs):
    orders = set()
    for member in path:
        key = member.lstrip('-')
        if key not in signs or member not in (key, '-' + key):
            raise ValueError(f'Missing direction survey for {member}')
        if signs[key]:
            orders.add(signs[key] * (-1 if member.startswith('-') else 1))
    if len(orders) > 1:
        raise ValueError(f'Mixed one-way directions in {path}')
    return reverse(path) if -1 in orders else path


def check_joins(path, roads):
    previous = None
    for member in path:
        points = roads[member.lstrip('-')]
        first, last = (points[-1], points[0]) if member.startswith('-') else (points[0], points[-1])
        # Sha Tin has 2D source coordinates. Godot fits and verifies the vertical joins.
        if previous is not None and math.dist(previous, (first[0], first[-1])) >= .12:
            raise ValueError(f'Open road join at {member}')
        previous = last[0], last[-1]


def check_turns(path, numbers, blocked, *, arms=False):
    ids = [numbers[v.lstrip('-')] for v in path]
    pieces = []
    start = 0
    for i in range(1, len(ids)):
        for j in range(max(start, i - 7), i):
            turn = blocked.get(tuple(ids[j:i + 1]))
            if turn:
                if not arms:
                    raise ValueError(f'Restricted turn {turn} at {path[j:i + 1]}')
                # Area coverage can end at a junction. Never publish a through movement there.
                pieces.append(path[start:i])
                start = i
                break
    pieces.append(path[start:])
    return pieces


def compile_paths():
    signs, numbers, blocked = survey_directions()
    base = read('cross-harbour-runtime.json')
    district = read('kowloon-area-roads.json')
    hills = read('sha-tin-roads.json')
    roads = {r['id']: r['points'] for r in
             base['roads'] + district['roads'] + district['reprofiled_roads'] + hills['roads']}
    areas = district['metadata']
    original = [r['source_ids'] for r in base['routes']]
    for row in read('northwest-drive-routes.json')['routes']:
        original[row['index']] = row['source_ids']
    original[6] = read('west-drive-route.json')['source_ids']
    original[17] = areas['stonecutters_route']
    kwun_tong = base['metadata']['kwun_tong_corridor']['return_source_ids']
    sha_tin = hills['physical_drive_paths']
    paths = {}

    def validate(path, *, arms=False):
        if not path or orient(path, signs) != path:
            raise ValueError(f'Wrong one-way travel in {path}')
        check_joins(path, roads)
        return check_turns(path, numbers, blocked, arms=arms)

    def store(source, path, *, arms=False):
        pieces = validate(path, arms=arms)
        key = ' '.join(source)
        if paths.setdefault(key, pieces) != pieces:
            raise ValueError(f'Conflicting paths for {key}')

    drives = [orient(p, signs) for p in original]
    # Keep the outbound presets on their original side of each tunnel.
    drives[0], drives[2] = drives[2], drives[0]
    store(sha_tin[0], orient(sha_tin[1], signs))
    store(sha_tin[1], orient(sha_tin[0], signs))

    # This two-way connector was flipped in the retained geometry only.
    drives[3][drives[3].index('ID_026889')] = '-ID_026889'

    # Central and Sham Shui Po bypass banned turns 8654 and 1926.
    def detour(index, first, last, via):
        p = drives[index]
        drives[index] = p[:p.index(first) + 1] + via.split() + p[p.index(last):]

    detour(4, '-TD_465', '-TD_916', '-TD_2722 -TD_5685 -TD_312 -TD_272649 -TD_1956 -TD_193 '
            '-TD_155 -TD_2936 -TD_1133 -TD_990 -TD_139')
    detour(7, 'TD_106364', 'TD_106344', '-TD_106365 -TD_106378 -TD_106367 -TD_106368 -TD_106705 '
            '-TD_106706 -TD_106369 -TD_106234 -TD_106313 -TD_106328 -TD_106316 -TD_106272 '
            'TD_106367 -TD_106366 TD_106365')
    # Start on Lai Yip Street, beyond turn 3606. Do not turn across Kwun Tong Road (2770).
    drives[24] = drives[24][drives[24].index('-TD_101449'):]
    inbound = orient(kwun_tong, signs)
    outward = inbound[:inbound.index('-TD_101742')]
    home = drives[21] + drives[20][1:]
    validate(outward + home)
    store(kwun_tong, home)
    drives[20] = outward
    for source, path in zip(original, drives):
        store(source, path)

    # Check joins across adjacent presets as well as within each stored drive.
    for legs in ((0, 1, 2), (0, 3, 2), (7, 5), (11, 10, 9), (15, 13, 12)):
        validate([section for i in legs for section in drives[i]])

    # These guides include an approach outside their stored itinerary.
    validate(['-TD_7415'] + drives[17])
    validate(['-TD_101192'] + drives[21])
    physical = areas['physical_drive_paths']
    for area in areas['areas']:
        for source in area['connection_paths']:
            path = orient(source, signs)
            if source[0] == 'TD_260974' and source in physical:
                # The eastern approach may not turn north (141617). Join from the western ramp.
                path = ['-TD_105631', '-TD_260907', '-TD_105608', '-TD_260961',
                        'TD_260964', '-TD_260969', '-TD_260974']
            if source[-1] == '-TD_266883':
                validate(['-TD_7415', '-TD_8040'] + path)
            store(source, path, arms=source not in physical)
    return {'survey_sha256': SHA256, 'directions': retained_directions(signs),
            'nathan_side_roads': side_street_directions(), 'paths': paths}


def check_output():
    result = compile_paths()
    if (DATA / OUTPUT).read_text() != json.dumps(result, separators=(',', ':')) + '\n':
        raise ValueError('Stale signed paths. Run Tools/import_drive_directions.py')
    return result


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    if args.check:
        result = check_output()
    else:
        result = compile_paths()
        (DATA / OUTPUT).write_text(json.dumps(result, separators=(',', ':')) + '\n')
    print(f"ANTILA_DIRECTIONS_OK: {len(result['directions'])} sections, {len(result['paths'])} inputs, "
          f"{sum(map(len, result['paths'].values()))} directed paths")
