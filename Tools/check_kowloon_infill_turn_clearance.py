"""Verify swept bus clearance through the tight bends in the Kowloon infill."""
import argparse
import json
import math
from pathlib import Path

import numpy as np
from scipy.ndimage import gaussian_filter1d
from shapely import STRtree, covers, distance, intersects, polygons, union_all
from shapely.geometry import LineString, Polygon, box

from import_kwun_tong import DATA, nearby_triangles
from kowloon_bay_roads import ITINERARIES as KOWLOON_BAY, RETURN_SOURCE_IDS
from kwun_tong_north_roads import ITINERARIES as CHOI_WAN

STEP = .5
BUS_HALF_LENGTH = 10.55 / 2
BUS_HALF_WIDTH = 2.48 / 2
# BusController uses a six-metre wheelbase and a maximum steering angle of 32 degrees.
MIN_RADIUS = 6 / math.tan(math.radians(32))
RETURN_NAME = 'Kowloon Bay return'
# Each tuple specifies the drivable line through a previously missed corner.
# Chainage and smoothing distances are metres along the sampled centreline.
TURNS = (
    ('Choi Ha Road', CHOI_WAN[0][0], 1262, 1452, 1349.8, 12, -3),
    ('Hoi Bun Road outward', KOWLOON_BAY[0][0], 1995, 2185, 2082.4, 8, -2.4),
    ('Hoi Bun Road return', RETURN_NAME, 609, 799, 696.85, 10, -3),
    ('Kowloon Bay return launch', RETURN_NAME, 0, 137, 34, 12, -3),
)


def unit_directions(points):
    forward = np.gradient(points, axis=0)
    forward /= np.linalg.norm(forward, axis=1)[:, None]
    return forward, np.column_stack((-forward[:, 1], forward[:, 0]))


def check_turn(name, route, start, end, bend, smoothing, offset, harbour, buildings):
    if end - STEP > route.length:
        raise ValueError(f'{name} is outside the compiled route')
    chainage = np.arange(start, end, STEP)
    samples = np.array([route.interpolate(s).coords[0] for s in chainage])
    weight = np.exp(-((chainage - bend) / 20) ** 4)[:, None]
    nominal = gaussian_filter1d(samples, 8 / STEP, axis=0, mode='nearest', truncate=3)
    fitted = gaussian_filter1d(samples, smoothing / STEP, axis=0, mode='nearest', truncate=3)
    line = nominal * (1 - weight) + fitted * weight
    _, lateral = unit_directions(line)
    centres = line + lateral * (-1.8 + weight * (offset + 1.8))
    forward, lateral = unit_directions(centres)

    # Omit the filter's outer ten metres. Each rectangle encloses the physical bus body.
    inner = (chainage > start + 10) & (chainage < end - STEP - 10)
    corners = ((1, -1), (1, 1), (-1, 1), (-1, -1))
    bodies = polygons(np.stack([
        centres[inner] + x * BUS_HALF_LENGTH * forward[inner] + z * BUS_HALF_WIDTH * lateral[inner]
        for x, z in corners
    ], axis=1))
    before = centres[1:-1] - centres[:-2]
    after = centres[2:] - centres[1:-1]
    cross = np.abs(before[:, 0] * after[:, 1] - before[:, 1] * after[:, 0])
    radii = (np.linalg.norm(before, axis=1) * np.linalg.norm(after, axis=1)
             * np.linalg.norm(before + after, axis=1) / np.maximum(2 * cross, 1e-10))
    radius = float(radii[inner[1:-1]].min())

    window = box(*LineString(samples).buffer(25).bounds)
    asphalt = nearby_triangles(harbour['surface_triangles'], window.bounds)
    lots = union_all(buildings.geometries[buildings.query(window, predicate='intersects')])
    if (not math.isfinite(radius) or radius < MIN_RADIUS or not covers(asphalt, bodies).all()
            or intersects(lots, bodies).any()):
        raise ValueError(f'{name} lacks swept bus clearance on its reviewed turning line')
    clearance = min(float(distance(asphalt.boundary, bodies).min()),
                    float(distance(lots, bodies).min()) if not lots.is_empty else math.inf)
    print(f'ANTILA_KOWLOON_INFILL_TURN_CLEARANCE_OK: {name}; {len(bodies)} poses, '
          f'{radius:.3f} m turn radius, {clearance:.3f} m clearance')


def check(data):
    harbour = json.loads((data / 'cross-harbour.json').read_bytes())
    routes = {route['name']: route['points'] for route in harbour['routes']}
    roads = {road['id']: road['points'] for road in harbour['roads']}
    reciprocal = []
    for signed in RETURN_SOURCE_IDS:
        points = roads[signed.lstrip('-')]
        if signed.startswith('-'):
            points = points[::-1]
        reciprocal.extend(points[bool(reciprocal):])
    routes[RETURN_NAME] = reciprocal
    footprints = []
    for path in sorted(data.glob('*layout.json')):
        for part in json.loads(path.read_bytes()).get('buildings', ()):
            supported = part.get('underpass_supports', ()) if part.get('base_height', 0) > 4.3 else (part['rings'],)
            footprints.extend(Polygon(rings[0], rings[1:]) for rings in supported)
    buildings = STRtree(footprints)
    for name, route, *turn in TURNS:
        check_turn(name, LineString([(x, z) for x, _, z in routes[route]]), *turn, harbour, buildings)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--data', type=Path, default=DATA, help='Compiled map and building layouts')
    check(parser.parse_args().data)
