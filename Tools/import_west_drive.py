"""Rebuild the West Kowloon guide from the retained roads and native TD direction surveys."""
import argparse
import hashlib
import json
import math
from pathlib import Path

from check_wong_tai_sin_district import check_turns
from native_road_directions import reversed_digitization
from import_drive_directions import check_output
from import_northwest_drive_routes import DIRECTION_SURVEY, DIRECTION_SURVEY_SHA256

DATA = Path(__file__).resolve().parents[1] / 'Data'
SURVEY = 'west-drive-road-directions.json'
SURVEY_SHA = '554b42ae54823c6501467038fc1a5cffff80f91fce7aa6b7fafa3ab049a6c739'
TURN_SHA = '4a807ef2565a8a6b06c0f4743a9aa7bb9c735f3cd7467d6bc77e779d3541881c'
# Reversing the old last turn would enter Lai Chi Kok Road against turn record 411.
# Continue via Yee Kuk and Kweilin streets to join the same signed road as N.
APPROACH = ['-TD_106377', '-TD_107074', '-TD_106376', 'TD_106363', '-TD_106315', '-TD_106362',
            'TD_106361', '-TD_106294', '-TD_106293', '-TD_106330', 'TD_106373', 'TD_106375',
            '-TD_272324', '-TD_107090', '-TD_106632']


def build(turn_archive):
    base = (DATA / 'cross-harbour-runtime.json').read_bytes()
    runtime = json.loads(base)
    routes = [row['source_ids'] for row in runtime['routes']]
    for row in json.loads((DATA / 'northwest-drive-routes.json').read_bytes())['routes']:
        routes[row['index']] = row['source_ids']
    old = routes[6]
    routes[6] = APPROACH + [s[1:] if s.startswith('-') else '-' + s for s in reversed(old[:old.index('TD_106632')])]
    roads = {row['id']: row for row in runtime['roads']}
    features = {row['properties']['source_id']: row for row in
                json.loads((DATA / 'cross-harbour-source.geojson').read_bytes())['features']}
    flipped = set()
    for file, digest, index in [(SURVEY, SURVEY_SHA, 6), (DIRECTION_SURVEY, DIRECTION_SURVEY_SHA256, 8)]:
        if hashlib.sha256((DATA / file).read_bytes()).hexdigest() != digest:
            raise ValueError('Changed direction survey: ' + file)
        ids = {s.lstrip('-') for s in routes[index]}
        # Three Museum Drive curves differ by 0.09–0.35 m between TD releases.
        tolerances = {i: .4 for i in ('TD_267587', 'TD_267588', 'TD_267590')} if index == 6 else {}
        flipped.update(reversed_digitization(DATA, features.values(), file, ids, tolerances=tolerances))
    for index in (6, 8):
        for member in routes[index]:
            ident = member.lstrip('-')
            reverse = member.startswith('-') != (ident in flipped)
            if features[ident]['properties']['TRAVEL_DIRECTION'] not in ('1', '2' if reverse else '3'):
                raise ValueError(f'Wrong direction in itinerary {index}: {member}')
    last = runtime['routes'][6]['points'][-1]
    for member in routes[6]:
        points = roads[member.lstrip('-')]['points']
        start, end = (points[-1], points[0]) if member.startswith('-') else (points[0], points[-1])
        if math.dist(start, last) >= .12:
            raise ValueError('Open join at ' + member)
        last = end
    if math.dist(last, runtime['routes'][6]['points'][0]) >= .12:
        raise ValueError('The corrected L drive must finish on the Austin ramp')
    if turn_archive:
        check_turns(turn_archive, [features[s.lstrip('-')]['properties']['ROUTE_ID'] for s in routes[6]],
                    label='ANTILA_WEST_TURNS_OK', expected_sha256=TURN_SHA)
    return json.dumps({'base_runtime_sha256': hashlib.sha256(base).hexdigest(), 'direction_sha256': SURVEY_SHA,
                       'turn_sha256': TURN_SHA, 'source_ids': routes[6]}, indent=2) + '\n'


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--turn-archive', type=Path)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    if not args.check and not args.turn_archive:
        parser.error('Rebuilding requires the reviewed TURN.kmz')
    output = DATA / 'west-drive-route.json'
    result = build(args.turn_archive)
    if args.check:
        if result != output.read_text():
            raise ValueError('Stale West Kowloon itinerary')
        check_output()
        print('ANTILA_DRIVE_DIRECTIONS_OK: checked all playable paths, returns and area connections')
    else:
        output.write_text(result)
    print('ANTILA_WEST_ROUTE_OK: connected L itinerary and native directions for L and N')
