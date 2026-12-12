"""Regression tests for native road order, surveyed bus turns and directed joins."""
import unittest

from import_drive_directions import check_joins, check_output, check_turns, orient, read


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
