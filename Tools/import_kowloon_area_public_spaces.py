"""Fit CEDD recreation parcels and sports outlines onto the Kowloon driving map."""
import argparse
from collections import defaultdict
from hashlib import sha256
import json
from pathlib import Path

from shapely import STRtree, line_merge, union_all
from shapely.geometry import LineString, Point, Polygon, shape
from shapely.ops import nearest_points, polylabel, split

from export_runtime_harbour import harbour_publication_lock
from import_east_open_spaces import geometry_polygons, geometry_rings, polygon_triangles, source_local
from import_kowloon_area import centreline, effective_area_roads, read_area_roads_locked
from import_kwun_tong import DATA, encode, nearby_triangles, read_harbour
from import_map import local
from import_tunnel import publish_harbour
from kowloon_area_terrain import TERRAIN_NAME
from kowloon_infill_building_inputs import AREA_LAYOUT_NAME, LAYOUT_NAME, LEGACY_LAYOUTS, read_reviewed_layout

SOURCE = 'kowloon-area-public-spaces-source.geojson'
TARGET = 'kowloon-area-public-spaces.json'
SOURCE_SHA256 = '2974f18f61e6164db42689816df1d7df179ad0a6013913bd1c7fb03626cc9daa'
LOOKOUT_ID = '1503005454'
LOOKOUT_SOURCES = {
    'lung-cheung-lookout-site.geojson': 'ea0a3f60d78487f5df0462749db1f87b5e1c48c827ed4dc1db349289eaf2fa76',
    'lung-cheung-lookout-road-margins.geojson': '64b9a845c863af68be3ab2fec5e79a036bb0f34762b0e48ff9c01e04158e1275',
}


def lookout_survey(data, road):
    def features(name):
        raw = (data / name).read_bytes()
        if sha256(raw).hexdigest() != LOOKOUT_SOURCES[name]:
            raise ValueError(f'Lung Cheung Road Lookout survey differs for {name}')
        return json.loads(raw)['features']

    site, = features('lung-cheung-lookout-site.geojson')
    margin_parts = [LineString([local(point) for point in row['geometry']['coordinates']])
                    for row in features('lung-cheung-lookout-road-margins.geojson')
                    if row['properties']['CARTOTRANSPORTATIONLINEID'] in (1100906707, 1810170182)]
    # These adjoining CEDD road margins separate the pedestrian terrace from the turnaround.
    parcels = list(split(source_local(site), line_merge(union_all(margin_parts))).geoms)
    vehicle_side = [part for part in parcels if part.intersection(road).length > 1]
    if len(parcels) != 2 or len(vehicle_side) != 1:
        raise ValueError('The surveyed lookout requires a distinct pedestrian terrace and turning apron')
    return site, vehicle_side[0]


def polygons(geometry, minimum_area):
    return [polygon for polygon in geometry_polygons(geometry) if polygon.area >= minimum_area]


def footprints(data):
    result = []
    area_layout = read_reviewed_layout(data, area=True)
    for name in sorted((*LEGACY_LAYOUTS, LAYOUT_NAME, AREA_LAYOUT_NAME)):
        layout = area_layout if name == AREA_LAYOUT_NAME else json.loads((data / name).read_bytes())
        for row in layout.get('buildings', ()):
            rings = row.get('underpass_supports', ()) if row.get('base_height', 0) > 4.3 else [row['rings']]
            result.extend(Polygon(item[0], item[1:]) for item in rings)
    # The open-sided Ping Shek structure has no surveyed height. Reserve its footprint for the park fit.
    source = json.loads((data / 'kwun-tong-area-buildings-source.geojson').read_bytes())
    shelter, = (feature for feature in source['features'] if feature['properties']['OBJECTID'] == 245530)
    return STRtree([*result, source_local(shelter)])


def nearby(tree, polygon, margin=0):
    return [tree.geometries[index] for index in tree.query(polygon, predicate='dwithin', distance=margin)]


def layout_path(part, approaches):
    """Fit a walkway from the street or public path nearest the parcel edge."""
    seat = polylabel(part, tolerance=.25)
    if seat.distance(part.boundary) < 1.5 or approaches.is_empty:
        return Polygon(), None
    edge, _ = nearest_points(part.exterior, approaches)
    perimeter = part.exterior
    approach_points = [edge, *(perimeter.interpolate(distance) for distance in range(0, int(perimeter.length), 6))]
    allowed = part.buffer(.02)
    candidates = (LineString([point, seat]) for point in sorted(approach_points, key=approaches.distance))
    line = next((candidate for candidate in candidates if candidate.length >= 1.5 and allowed.covers(candidate)), None)
    if line is None:
        return Polygon(), None
    path = part.intersection(line.buffer(1.15))
    # Keep the bench beside the walk, with free space in front of it.
    clear = part.buffer(-1.2).difference(path.buffer(.85))
    if clear.is_empty:
        return path, None
    bench, _ = nearest_points(clear, seat)
    return path, bench


def build(data, check):
    # Keep the geometry and receipts on the same edition through publication.
    with harbour_publication_lock(data):
        _build_locked(data, check)


def _build_locked(data, check):
    raw = (data / SOURCE).read_bytes()
    if sha256(raw).hexdigest() != SOURCE_SHA256:
        raise ValueError('Kowloon public-space source differs from the reviewed CEDD selection')
    source = json.loads(raw)
    metadata = source['metadata']
    _, harbour = read_harbour(data)
    road_bytes, area, _ = read_area_roads_locked(data)
    lookout_apron = None
    if area['metadata'].get('lung_cheung_lung_kui') is True:
        loop, = [road for road in area['roads'] if road['id'] == 'TD_163988']
        lookout, lookout_apron = lookout_survey(data, centreline(loop))
        source['features'].append(lookout)
        metadata['sites'][LOOKOUT_ID] = 'Lung Cheung Road Lookout'
    ground_triangles = harbour['ground_triangles']
    if 'terrain_sha256' in area['metadata']:
        ground_triangles += json.loads((data / TERRAIN_NAME).read_bytes())['ground_triangles']
    street_tree = STRtree([centreline(road).buffer(road['width'] / 2)
                           for road in effective_area_roads(harbour['roads'], area)
                           if not road['tunnel'] and min(point[1] for point in road['points']) < 2])
    lots = footprints(data)
    recreation = json.loads((data / 'east-kowloon-open-spaces.json').read_bytes())
    old_parks = STRtree([Polygon(rings[0], rings[1:]) for garden in recreation['gardens']
                        for category in ('rings', 'access') for rings in garden[category]])
    path_links = metadata.get('path_links', {})
    linked_parks = {ident for ids in path_links.values() for ident in ids}
    retained_paths = {garden['site']: union_all([Polygon(r[0], r[1:]) for r in garden['paths'] + garden['access']])
                      for garden in recreation['gardens'] if garden['site'] in linked_parks}
    relief = shape(json.loads((data / 'wong-tai-sin-relief-footprint.geojson').read_bytes())['geometry']).buffer(2)
    sports = defaultdict(list)
    for feature in source['features']:
        props = feature['properties']
        if 'BUILTSTRUCTUREPOLYGONID' in props:
            ident = str(props['BUILTSTRUCTUREPOLYGONID'])
            sports[metadata['sports_sites'][ident]].append((ident, props['USAGETYPE'], source_local(feature)))

    parks = []
    for feature in source['features']:
        props = feature['properties']
        if 'SITEID' not in props:
            continue
        ident = str(props['SITEID'])
        site = source_local(feature)
        name = metadata['sites'][ident]
        ground = nearby_triangles(ground_triangles, site.bounds)
        asphalt = nearby_triangles(harbour['surface_triangles'], site.bounds)
        streets = union_all(nearby(street_tree, site, 18))
        approaches = union_all([streets, *(retained_paths[link] for link in path_links.get(ident, ()))])
        if approaches.is_empty and ident in metadata.get('internal_path_sites', ()):
            approaches = site.boundary
        reserved = union_all([asphalt.buffer(.7), streets.buffer(.7), relief,
                              *(lot.buffer(.7) for lot in nearby(lots, site, .7)),
                              *(park.buffer(.15) for park in nearby(old_parks, site, .15))])
        if ident == LOOKOUT_ID:
            approaches = lookout_apron
            reserved = reserved.union(lookout_apron)
        safe = site.intersection(ground).difference(reserved)
        parts = polygons(safe, 6)
        if not parts:
            raise ValueError(f'{name} has no usable public-space surface')

        sport_faces = []
        for uid, usage, outline in sports[ident]:
            if outline.difference(safe).area > .05:
                raise ValueError(f'{name} sport {uid} crosses existing roads, lots, or ground limits')
            marking = outline.difference(outline.buffer(-.12))
            sport_faces.append({'source_id': uid, 'usage': usage,
                                'triangles': [tri for part in geometry_polygons(outline) for tri in polygon_triangles(part)],
                                'markings': [tri for part in geometry_polygons(marking) for tri in polygon_triangles(part)]})
        clear = safe.difference(union_all([outline.buffer(1.2) for _, _, outline in sports[ident]]))
        pads, benches, trees = [], [], []
        for part in sorted(polygons(clear, 12), key=lambda item: item.area, reverse=True)[:4]:
            path, bench = layout_path(part, approaches)
            pads.extend(tri for section in polygons(path, .1) for tri in polygon_triangles(section))
            if bench is not None:
                benches.append(list(bench.coords[0]))
            planting = part.buffer(-2).difference(path.buffer(1.5))
            if bench is not None:
                planting = planting.difference(bench.buffer(3))
            if planting.area > 8:
                trees.append(list(polylabel(max(geometry_polygons(planting), key=lambda item: item.area),
                                            tolerance=.5).coords[0]))
        parks.append({'id': ident, 'name': name, 'rings': [geometry_rings(part)[0] for part in parts],
                      'green': [tri for part in parts for tri in polygon_triangles(part)],
                      'walks': pads, 'benches': benches, 'trees': trees, 'sports': sport_faces,
                      'sample': list(max(parts, key=lambda item: item.area).representative_point().coords[0])})
        if ident == LOOKOUT_ID:
            if area['metadata'].get('waterfront_native_directions'):
                # The terrain mask feathers the carriageway edges, including those inside the paved apron.
                if lookout_apron.difference(ground).area > .01:
                    raise ValueError('The surveyed lookout apron requires continuous ground support')
                parks[-1]['apron'] = {'version': 2, 'ring': geometry_rings(lookout_apron)[0],
                                      'surface': polygon_triangles(lookout_apron),
                                      'sample': list(polylabel(lookout_apron, tolerance=.1).coords[0])}
            else:
                # The first Beacon Hill edition filled only the gaps beside the road mask.
                infill = lookout_apron.intersection(ground).difference(union_all([streets, asphalt]))
                parks[-1]['apron'] = {'ring': geometry_rings(lookout_apron)[0],
                                      'surface': [tri for part in polygons(infill, .01) for tri in polygon_triangles(part)],
                                      'sample': list(polylabel(max(geometry_polygons(infill), key=lambda p: p.area),
                                                               tolerance=.1).coords[0])}
        print(f'{name}: {sum(part.area for part in parts):,.0f} m², {len(sport_faces)} sport outlines, {len(pads)} path triangles')

    receipts = {'version': 1, 'source_sha256': SOURCE_SHA256, 'roads_sha256': sha256(road_bytes).hexdigest(),
                'layout_sha256': sha256((data / AREA_LAYOUT_NAME).read_bytes()).hexdigest()}
    if lookout_apron is not None:
        receipts['lookout_sources_sha256'] = LOOKOUT_SOURCES
    body = encode({'metadata': receipts, 'parks': parks})
    path = data / TARGET
    if not path.is_file() or path.read_bytes() != body.encode():
        if check:
            raise ValueError('Published Kowloon area parks differ from the surveyed replay')
        publish_harbour([(path, body)])
    print(f'ANTILA_KOWLOON_AREA_PARKS_DATA_OK: {len(parks)} parks and '
          f'{sum(len(park["sports"]) for park in parks)} surveyed sports outlines')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--data', type=Path, default=DATA)
    parser.add_argument('--check', action='store_true')
    args = parser.parse_args()
    build(args.data, args.check)
