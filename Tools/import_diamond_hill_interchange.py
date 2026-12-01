"""Compile the lower Plaza Hollywood supports around the three surveyed interchange lanes."""
import argparse
import hashlib
import json
from pathlib import Path
from tempfile import NamedTemporaryFile

from shapely import get_parts, union_all
from shapely.geometry import LineString, Point, Polygon, shape
from shapely.geometry.polygon import orient
from shapely.ops import transform

from import_map import ROOT, local

PLAZA_HOLLYWOOD_ID = 323260
DIAMOND_HILL_PTI_ROADS = {'TD_165034', 'TD_104067', 'TD_104128'}
PLAN_PATH = 'diamond-hill-interchange.json'
CEILING_M = 5.8
WALL_CLEARANCE_M = 3.5
TURN_CENTRE = (3104, -5057)
TURN_RADIUS_M = 26
TURN_WALL_CLEARANCE_M = 5.5


def encode(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'), allow_nan=False).encode()


def checksum(value):
    return hashlib.sha256(encode(value)).hexdigest()


def compile_plan(road_path, centreline_path, layout_path, building_path):
    map_data = json.loads(road_path.read_bytes())
    centres = json.loads(centreline_path.read_bytes())
    roads = {road['id']: road for road in map_data['roads'] if road['id'] in DIAMOND_HILL_PTI_ROADS}
    surveyed = {f['properties']['source_id']: f for f in centres['features']
                if f['properties']['source_id'] in DIAMOND_HILL_PTI_ROADS}
    if set(roads) != DIAMOND_HILL_PTI_ROADS or set(surveyed) != DIAMOND_HILL_PTI_ROADS:
        raise ValueError('The Diamond Hill interchange needs all three reviewed Transport Department lanes')

    layout = json.loads(layout_path.read_bytes())['buildings']
    plaza, = [b for b in layout if b['id'] == PLAZA_HOLLYWOOD_ID]
    building_source = json.loads(building_path.read_bytes())
    source, = [f for f in building_source['features'] if f['properties']['OBJECTID'] == PLAZA_HOLLYWOOD_ID]
    if (source['properties']['BuildingCSUID'] != '3883422415T20050430' or
            plaza['name'] != 'Plaza Hollywood' or plaza.get('base_height', 0) != 0 or plaza['height'] <= CEILING_M):
        raise ValueError('The reviewed Plaza Hollywood upper footprint is missing')
    footprint = Polygon(plaza['rings'][0], plaza['rings'][1:])
    surveyed_outline = transform(lambda x, y, z=None: local((x, y)), shape(source['geometry']))
    if footprint.symmetric_difference(surveyed_outline).area > .01:
        raise ValueError('The Plaza Hollywood upper footprint must preserve its surveyed source')

    carriageways = []
    openings = []
    turn_zone = Point(TURN_CENTRE).buffer(TURN_RADIUS_M)
    for ident, road in sorted(roads.items()):
        official = surveyed[ident]
        if (official['properties']['ELEVATION'] != '0' or road['tunnel'] or road['elevated'] or
                any(y != 0 for _, y, _ in road['points'])):
            raise ValueError(f'{ident} must stay on the interchange ground floor')
        actual = LineString([(x, z) for x, _, z in road['points']])
        centre = LineString([local(point) for point in official['geometry']['coordinates']])
        if actual.hausdorff_distance(centre) > 1:
            raise ValueError(f'{ident} no longer follows the reviewed interchange centreline')
        half_width = road['width'] / 2
        for line in (actual, centre):
            carriageways.append(line.buffer(half_width + .05))
            openings.append(line.buffer(half_width + WALL_CLEARANCE_M))
            if ident == 'TD_104067':
                # The bus's outside front corner sweeps wider at this surveyed hairpin.
                openings.append(line.intersection(turn_zone).buffer(half_width + TURN_WALL_CLEARANCE_M))

    traffic = union_all(carriageways)
    for building in layout:
        if building['id'] == PLAZA_HOLLYWOOD_ID:
            continue
        neighbour = Polygon(building['rings'][0], building['rings'][1:])
        if neighbour.intersection(traffic).area > .01:
            raise ValueError(f"The Diamond Hill interchange carriageway reaches building {building['id']}")

    lower = footprint.difference(union_all(openings))
    if lower.is_empty or not lower.is_valid or lower.intersection(traffic).area > .01:
        raise ValueError('The lower Plaza Hollywood walls must leave all surveyed carriageways open')
    supports = []
    for polygon in get_parts(lower):
        bounded = orient(polygon, sign=1)
        supports.append([list(ring.coords)[:-1] for ring in (bounded.exterior, *bounded.interiors)])
    return {
        'metadata': {
            'building_object_id': PLAZA_HOLLYWOOD_ID,
            'building_csuid': source['properties']['BuildingCSUID'],
            'building_source': building_source['metadata']['source'],
            'building_feature_sha256': checksum(source),
            'upper_layout_sha256': checksum([plaza['rings'], plaza['roof'], plaza['height']]),
            'roads_sha256': checksum(roads),
            'survey_road_features_sha256': checksum(surveyed),
            'road_source': centres['metadata']['source'],
            'road_ids': sorted(roads),
            'floor_m': 0,
            'clear_height_m': CEILING_M,
            'wall_clearance_m': WALL_CLEARANCE_M,
            'turn_wall_clearance_m': TURN_WALL_CLEARANCE_M,
            'turn_centre_xz': TURN_CENTRE,
            'turn_radius_m': TURN_RADIUS_M,
            'opened_area_m2': round(footprint.difference(lower).area, 3),
        },
        'support_rings': supports,
    }


if __name__ == '__main__':
    data = ROOT / 'Data'
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--roads', type=Path, default=data / 'cross-harbour.json')
    parser.add_argument('--centrelines', type=Path, default=data / 'cross-harbour-source.geojson')
    parser.add_argument('--layout', type=Path, default=data / 'east-kowloon-layout.json')
    parser.add_argument('--buildings', type=Path, default=data / 'east-kowloon-buildings.geojson')
    parser.add_argument('--output', type=Path, default=data / PLAN_PATH)
    args = parser.parse_args()
    plan = compile_plan(args.roads, args.centrelines, args.layout, args.buildings)
    pending = NamedTemporaryFile(dir=args.output.parent, delete=False)
    stage = Path(pending.name)
    try:
        with pending:
            pending.write(encode(plan))
        stage.replace(args.output)
    finally:
        stage.unlink(missing_ok=True)
    print('ANTILA_DIAMOND_HILL_INTERCHANGE_PLAN_OK:', plan['metadata'])
