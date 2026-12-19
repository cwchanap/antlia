"""Compile the Tai Wai station and Sun Tin Wai free drive from offline government surveys."""

import argparse
import hashlib
import json
import math
import random
import re
import zipfile
from pathlib import Path

import shapely
from pyproj import Transformer
from shapely.geometry import LineString, shape

from import_map import ROOT, local

DATA = ROOT / 'Data'
ROADS = '24d711827ca660e50255a1801aee483083885983a05bced43a6a246f7bcf5f84'
BUILDINGS = 'b86c48da8e05c0bcefd87777fa2c3f95a3cc8ba610b290db1a088522cb1c229d'

# The new extract follows CSDI's native order. Retained Lion Rock roads use KMZ order.
OUT = (58101, 164488, 164489, 164496, 268527, 164494, 268528, 164490, -58594, 58137,
       260532, 58592, 59973, 57240, 59043, 58100, 58566, 58126, -56804, 56950, 164234)
BACK = (164232, 58098, 59033, 64858, 57205, 58555, 56804, 59509, 58084, 58080,
        59966, -57240, -59973, 58138, -58137, 58594, 59920, 58561)
ROUNDABOUT = (-57689, -57207, -57663, -59041, -59038)
STATION = {164496, 268527, 164494, 268528}
ESTATE = {56950, 164234, 164232}


def source(kind, expected):
    raw = (DATA / f'sun-tin-wai-{kind}-source.geojson').read_bytes()
    if hashlib.sha256(raw).hexdigest() != expected:
        raise ValueError(f'Review updated Sun Tin Wai {kind} survey before rebuilding')
    return json.loads(raw)


def signed(i):
    return ('-' if i < 0 else '') + f'TD_{abs(i)}'


def check_archives(folder, metadata):
    """Replay the five TD restrictions and posting tables against the full movement."""
    drive = tuple(map(abs, OUT + BACK + ROUNDABOUT))
    # Include movements across the join, for drivers who continue into a second lap.
    sequences = {(drive + drive[:7])[i:i+n] for i in range(len(drive)) for n in range(2, 9)}
    new = set(map(abs, OUT + BACK))
    allowed = {}
    for table in ('TURN', 'PERMIT', 'PROHIBITION', 'VEHICLE_RESTRICTION', 'SPEED_LIMIT'):
        archive = folder / (table + '.kmz')
        if hashlib.sha256(archive.read_bytes()).hexdigest() != metadata['archive'][table]['sha256']:
            raise ValueError(f'Review updated {table} archive')
        with zipfile.ZipFile(archive) as kmz:
            for item in kmz.read('doc.kml').decode().split('<Placemark ')[1:]:
                row = dict(re.findall(r'<td>(\w+)</td>\s*<td>(.*?)</td>', item))
                if table == 'TURN':
                    seq = tuple(int(row[f'Edge{i}FID']) for i in range(1, 9) if row[f'Edge{i}FID'].isdigit())
                    if row['NO_TURN'].startswith('-') and seq in sequences:
                        raise ValueError(f'Prohibited movement {seq}')
                elif int(row['ROAD_ROUTE_ID']) in new:
                    if table != 'PROHIBITION' or row['EXC_VEH_TYPE'] != 'FB':
                        raise ValueError(f'Unexpected {table} record on {row["ROAD_ROUTE_ID"]}')
                    allowed[row['ROAD_ROUTE_ID']] = row['PROHIBITION_ID']
    if allowed != metadata['prohibitions']:
        raise ValueError('Missing franchised bus exceptions')
    print('ANTILA_SUN_TIN_WAI_ACCESS_OK: turns, restrictions and postings, two franchised bus exceptions')


def compile_roads(survey):
    features = {f['properties']['ROUTE_ID']: f for f in survey['features']}
    if set(features) != set(map(abs, OUT + BACK)) or len(features) != 34:
        raise ValueError('Unexpected road roster')
    existing = json.loads((DATA / 'sha-tin-roads.json').read_bytes())['roads']
    lines = {int(r['id'][3:]): LineString(r['points']) for r in existing}
    widths = {int(r['id'][3:]): r['width'] for r in existing}
    # Weld the joins to the original extract's last decimal place.
    joins = [lines[59038].coords[0], lines[59507].coords[-1], lines[57689].coords[-1]]
    roads = []
    project = Transformer.from_crs(2326, 4326, always_xy=True)
    for i, feature in features.items():
        a = feature['properties']
        if a['ELEVATION'] != 0 or a['TRAVEL_DIRECTION'] not in (1, 3):
            raise ValueError(f'Unexpected grade or direction on {i}')
        line = LineString([local(p) for p in feature['geometry']['coordinates']])
        native = LineString([local(project.transform(x, y)) for x, y in a['native_path_epsg2326']])
        deviation = max(line.interpolate(t/100, normalized=True).distance(native.interpolate(t/100, normalized=True))
                        for t in range(101))
        if deviation > survey['metadata']['max_deviation_m']:
            raise ValueError(f'Unexpected geometry or travel order on {i}')
        count = math.ceil(line.length / 3)
        points = [[round(x, 4) for x in line.interpolate(j/count, normalized=True).coords[0]]
                  for j in range(count + 1)]
        for end in (0, -1):
            for join in joins:
                if math.dist(points[end], join) < .01:
                    points[end] = list(join)
        lines[i] = LineString(points)
        name = a['STREET_ENAME']
        if i in STATION:
            name = 'TAI WAI STATION BUS TERMINUS'
        elif i in ESTATE:
            name = 'SUN TIN WAI BUS TERMINUS'
        elif not name or name == '-99':
            name = 'SHA TIN TAU ROAD'
        widths[i] = 12 if i in STATION | ESTATE or a['TRAVEL_DIRECTION'] == 1 else 10
        roads.append(dict(id=signed(i), name=name, source_level=0, width=widths[i],
                          direction=a['TRAVEL_DIRECTION'], points=points))

    previous = lines[abs(ROUNDABOUT[-1])].coords[0]
    for i in OUT + BACK + ROUNDABOUT:
        if i < 0 and -i in features and features[-i]['properties']['TRAVEL_DIRECTION'] != 1:
            raise ValueError(f'Against traffic on {i}')
        p = lines[abs(i)].coords
        start, previous_end = (p[0], p[-1]) if i > 0 else (p[-1], p[0])
        if math.dist(previous, start) > .001:
            raise ValueError(f'Open connection before {i}')
        previous = previous_end
    clear = shapely.union_all([line.buffer(widths[i]/2 + (5 if i in STATION | ESTATE else 3))
                               for i, line in lines.items() if line.bounds[1] < -7800])
    return roads, clear


def building_footprints(survey):
    for feature in survey['features']:
        polygon = shapely.transform(shape(feature['geometry']), lambda x, y: local((x, y)), interleaved=False)
        yield feature['properties'], shapely.make_valid(polygon).simplify(.32)


def compile_buildings(survey, estate, district, adjacent):
    # Reserve the new roads near the station before cutting the ground floor.
    vicinity = shapely.box(300, -9390, 1980, -7880)
    roads = [(LineString([(x, z) for x, _, z in road['points']]), road['width']) for road in district['roads']]
    clearance = shapely.union_all([estate, *(line.buffer(width/2 + 2.8) for line, width in roads if vicinity.intersects(line))])
    river = json.loads((DATA / 'sha-tin-landscape.json').read_bytes())['hydrography']
    water = shapely.union_all([shapely.Polygon(part[0], part[1:]) for r in river for part in r['rings']])
    buildings = []
    for a, footprint in building_footprints(survey):
        obj = a['OBJECTID']
        polygon = footprint.difference(water)
        # The Wai spans the interchange. Preserve the upper podium and fit its ground floor separately.
        for overhead in ([True, False] if obj == 305948 else [False]):
            fitted = polygon if overhead else polygon.difference(clearance)
            for part in shapely.get_parts(shapely.set_precision(fitted, .01)):
                if part.geom_type != 'Polygon' or part.area < 30:
                    continue
                if not overhead and part.intersection(clearance).area > 1:
                    raise ValueError(f'Building {obj} intrudes on the bus envelope')
                rings = [list(ring.coords)[:-1] for ring in [part.exterior, *part.interiors]]
                vertices = {p: i for i, p in enumerate(p for ring in rings for p in ring)}
                roof = [vertices[p] for tri in shapely.get_parts(shapely.constrained_delaunay_triangles(part))
                        for p in list(tri.exterior.coords)[:3]]
                if not roof:
                    raise ValueError(f'No roof on building {obj}')
                buildings.append(dict(id=obj, name=a['BuildingNameEN'], base=a['BaseHeight'], top=a['TopHeight'],
                                      overhead=overhead, rings=rings, roof=roof))
    # Seat towers on their matching podium. Require both a surveyed height join
    # and near-full footprint coverage to distinguish adjacent buildings.
    buildings.sort(key=lambda b: b['base'])
    occupied = [shapely.Polygon(b['rings'][0], b['rings'][1:]) for b in buildings]
    for index, building in enumerate(buildings):
        footprint = occupied[index]
        for j, below in enumerate(buildings[:index]):
            if below['top'] != building['base'] or (below['id'] == 305948 and not below['overhead']):
                continue
            if footprint.intersection(occupied[j]).area > .99 * footprint.area:
                building['support'] = j
                break
    # Authored street trees avoid the cut roads, the covered interchange and the river.
    # New tower footprints can extend into the original planting area.
    for *_, rings in adjacent:
        polygon = shapely.Polygon(rings[0], rings[1:])
        if vicinity.intersects(polygon):
            occupied.append(polygon)
    obstacles = shapely.STRtree([*occupied, water, clearance])
    rng = random.Random(58561)
    trees = []
    for x in range(595, 1730, 13):
        for z in range(-8970, -8160, 13):
            at = [round(t+rng.uniform(-4, 4), 2) for t in (x, z)]
            if rng.random() < .44 or math.dist(at, (658, -8507)) < 24:
                continue
            point = shapely.Point(at)
            if not obstacles.query(point, predicate="dwithin", distance=5).size and estate.distance(point) < 100:
                trees.append(at)
    return buildings, trees


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--check', action='store_true')
    parser.add_argument('--td-dir', type=Path, help='Folder with the five reviewed TD KMZ tables')
    args = parser.parse_args()
    survey = source('road', ROADS)
    if args.td_dir:
        check_archives(args.td_dir, survey['metadata'])
    roads, clear = compile_roads(survey)
    district_inputs = {}

    def read_district(filename, source_metadata):
        raw = (DATA / filename).read_bytes()
        district_inputs[filename] = dict(sha256=hashlib.sha256(raw).hexdigest(), source_metadata=source_metadata)
        return json.loads(raw)

    district = read_district('sha-tin-district.json', 'sha-tin-district-source.json#/metadata')
    adjacent = read_district('sha-tin-district-building-source.json', 'sha-tin-district-building-source.json#/metadata')
    buildings, trees = compile_buildings(source('building', BUILDINGS), clear, district, adjacent['buildings'])
    result = dict(metadata=dict(version=1, road_source_sha256=ROADS, building_source_sha256=BUILDINGS,
                                district_inputs=district_inputs, speed_limit_kmh=50), roads=roads,
                  outward=list(map(signed, OUT)), returning=list(map(signed, BACK + ROUNDABOUT)),
                  buildings=buildings, trees=trees)
    target = DATA / 'sun-tin-wai.json'
    payload = (json.dumps(result, ensure_ascii=False, separators=(',', ':')) + '\n').encode()
    if args.check:
        if target.read_bytes() != payload:
            raise ValueError('Stale Sun Tin Wai layout')
    else:
        target.write_bytes(payload)
    print(f'ANTILA_SUN_TIN_WAI_OK: {len(roads)} sections, {len(buildings)} building parts, {len(trees)} street trees')


if __name__ == '__main__':
    main()
