"""Regression tests for native road order, surveyed bus turns and directed joins."""
import math
import unittest

from import_drive_directions import check_joins, check_output, check_turns, orient, read
from import_map import local

SOURCES = ('cross-harbour-source.geojson', 'kowloon-area-source.geojson', 'sha-tin-road-source.geojson')


def retained_lines():
    """The stored points of every road that the older extracts gave the game, by section."""
    area = read('kowloon-area-roads.json')
    rows = read('cross-harbour-runtime.json')['roads'] + area['roads'] + area['reprofiled_roads'] + read('sha-tin-roads.json')['roads']
    return {r['id']: [(p[0], p[-1]) for p in r['points']] for r in rows}


class DriveDirectionsTest(unittest.TestCase):
    def test_orientation(self):
        signs = {'a': -1, 'b': 0, 'c': -1}
        self.assertEqual(orient(['a', '-b', 'c'], signs), ['-c', 'b', '-a'])
        self.assertEqual(orient(['-b'], signs), ['-b'])
        for path in (['a', '-c'], ['a', 'unknown'], ['--a']):
            with self.subTest(path=path), self.assertRaises(ValueError):
                orient(path, signs)

    def test_never_publish_a_restricted_through_movement(self):
        numbers = {'a': 1, 'b': 2, 'c': 3}
        blocked = {(1, 2, 3): '127'}
        path = ['-a', '-b', 'c']
        with self.assertRaisesRegex(ValueError, '127'):
            check_turns(path, numbers, blocked)
        self.assertEqual(check_turns(path, numbers, blocked, arms=True), [['-a', '-b'], ['c']])

    def test_joins_use_travel_order_and_horizontal_coordinates(self):
        roads = {'a': [[1, 2], [0, 0]], 'b': [[1, 8, 2], [7, 8, 2]]}
        check_joins(['-a', 'b'], roads)
        with self.assertRaisesRegex(ValueError, 'Open road join'):
            check_joins(['a', 'b'], roads)

    def test_every_retained_road_has_its_legal_direction(self):
        directions = read('drive-directions.json')['directions']
        self.assertEqual(directions.keys(), retained_lines().keys())
        one_way = {f['properties']['source_id'] for name in SOURCES for f in read(name)['features']
                   if f['properties']['TRAVEL_DIRECTION'] == '3'}
        # TD made Yip Shing Street one-way after the extract.
        self.assertEqual({key for key, way in directions.items() if way}, one_way | {'TD_60060'})
        # TD's KMZ writes a one-way line against its traffic, and the game stores the lines in that order.
        self.assertEqual({way for way in directions.values() if way}, {-1})

    def test_stored_lines_run_in_the_order_of_the_extract(self):
        """A direction counts along the stored points, so a rebuilt line must not turn around."""
        source = {f['properties']['source_id']: [local(p) for p in f['geometry']['coordinates']]
                  for name in SOURCES for f in read(name)['features']}

        def early(line):
            """The point a third of the way along. It tells the order of a loop too."""
            left = sum(map(math.dist, line, line[1:])) / 3
            for a, b in zip(line, line[1:]):
                step = math.dist(a, b)
                if step >= left:
                    return a[0] + (b[0]-a[0])*left/step, a[1] + (b[1]-a[1])*left/step
                left -= step

        turned = {key for key, line in retained_lines().items()
                  if math.dist(early(line), early(source[key])) > math.dist(early(line), early(source[key][::-1]))}
        # A two-way connector that the harbour package flipped.
        self.assertEqual(turned, {'ID_026889'})

    def test_side_streets_of_nathan_road_have_their_legal_direction(self):
        """RoadMap draws these from Data/nathan-road.json, which has no section numbers."""
        def key(points):
            return tuple((round(x, 3), round(z, 3)) for x, z in points)

        code = {key(map(local, f['geometry']['coordinates'])): f['properties']['travel_direction'] for f in read('roads.geojson')['features']}
        expected = [{'1': 0, '3': -1}[code[key(road['points'])]] for road in read('nathan-road.json')['side_roads']]
        self.assertEqual(read('drive-directions.json')['nathan_side_roads'], expected)
        self.assertEqual((expected.count(-1), expected.count(0)), (357, 80))

    def test_compiled_data_and_tunnel_approaches(self):
        data = check_output()
        paths = data['paths']
        base = read('cross-harbour-runtime.json')
        areas = read('kowloon-area-roads.json')['metadata']
        def drive(source):
            result, = paths[' '.join(source)]
            return result

        for i, tube in ((0, '-ID_06075'), (2, '-ID_010882')):
            self.assertIn(tube, drive(base['routes'][i]['source_ids']))
        for path, tube in zip(read('sha-tin-roads.json')['physical_drive_paths'], ('-TD_107937', '-TD_107936'), strict=True):
            self.assertIn(tube, drive(path))
        ramp = drive(read('west-drive-route.json')['source_ids'])[-2:]
        self.assertEqual(ramp, ['-TD_105631', '-TD_260907'])
        physical = [drive(path) for path in areas['physical_drive_paths']]
        self.assertTrue(any(p[:2] == ramp and '-TD_260895' in p for p in physical))
        self.assertTrue(any(p[:2] == ramp and p[-1] == '-TD_260974' for p in physical))
        for area in areas['areas']:
            for path in area['connection_paths']:
                self.assertIn(' '.join(path), paths)


if __name__ == '__main__':
    unittest.main()
