"""Measure bundled Sham Shui Po coverage against official district and road data."""
import argparse
from collections import defaultdict
import hashlib
import json
import math
from pathlib import Path
import re
import xml.etree.ElementTree as ET
import zipfile

from shapely import union_all
from shapely.geometry import LineString, Point, Polygon, box, shape
from shapely.ops import transform

from check_kowloon_tong_roads import digest
from check_wong_tai_sin_district import check_turns, drive_points
from export_runtime_harbour import decode as decode_harbour, encode as encode_runtime_harbour, harbour_publication_lock
import import_kowloon_area as area_roads
import import_kowloon_area_public_spaces as area_parks
from import_kwun_tong import encode, kwun_tong_baseline
from import_map import NS, SOURCE, local
import import_sha_tin_roads as sha_tin_roads
from import_sham_shui_po_waterfront import (
    STONECUTTERS_ROUTE_INDEX, STONECUTTERS_ROUTE_NAME, build_waterfront, check_stonecutters_route,
    comparison_mainland_feature, district_boundary_feature, feature_digest,
)
from import_wong_tai_sin_connections import CONNECTION_KEY, connection_baseline

DATA = Path(__file__).resolve().parents[1] / 'Data'
CENTERLINE_SHA256 = 'ebdc7052bbd07fbc3f6f068012ba8354e62c9f3c21c080d6cd43f334b1169adf'
PRIOR_ROAD_COUNT = 7606
PRIOR_ROUTE_COUNT = STONECUTTERS_ROUTE_INDEX
PRIOR_ROADS_SHA256 = 'dce9ebf35db3cf60e6033e889549c58a7e7da76812eb1546ceec68ddf7cb9ae4'
PRIOR_SOURCE_SHA256 = '9dd9c4cde819dbf8c1f2035748a2cf8cd94b52ca25b65a9ae5d3e648a2f5d28c'
PRIOR_ROUTES_SHA256 = '7904d9f95d1fcbd11e1e277b0d7f8267d3861be7d363bab2c29c0715fe331985'
PRIOR_GROUND_COUNT = 10273
PRIOR_GROUND_SHA256 = 'd70de0b5e4c5fe8918fd9c2784575f989638a5bca8663ea90a48b8d3cc9e0c1a'
PRIOR_WALLS_SHA256 = 'ce76277f529c68646c1ff1afcbcaeaf8b0ceeb0011e91c3b7ef792a811959828'
PRIOR_COAST_SHA256 = '3d6e6344bab492649e03c8230adeb75a62416d8ada8bfd1023d1a08d8829e734'
PRIOR_WATER_SHA256 = '8c59a5d8b4b62e97395f3a863b04b957867d5a001ab6682bbc43b8affbb9267e'
WATERFRONT_KEY = 'sham_shui_po_waterfront'
WATERFRONT_ROAD_COUNT = 27
WATERFRONT_ROAD_END = PRIOR_ROAD_COUNT + WATERFRONT_ROAD_COUNT
WATERFRONT_ROADS_SHA256 = '6fc9dc8e41e16f061a5b69d1dcba2b53bbe2948f810c3acfc40b694685da1ba4'
WATERFRONT_SOURCE_SHA256 = 'fe9cf9ef134c6e6f31267cc7df3ea16ddfa8182e622bfa3a18d99d011457327a'
WATERFRONT_WALLS_SHA256 = '357840a1d1c71fef8619aaf9b277a722f1f32a46c9b56a6269cb029b383f6433'
WATERFRONT_COAST_SHA256 = 'fb4a3713c1f41eef78c56bbdf8cfdd1a21c8862d98b3333bd581fc35011f4868'
WATERFRONT_WATER_SHA256 = 'b4788f5455af550d333fc556cb39c1754a673359ec8c4789fed29248e6298658'
WATERFRONT_ITINERARY_SHA256 = '9cc02c318dfb41cf47aef249a41192dae01929e42343e1c305bbf2d875393f3b'
DRY_POCKET_PROBES = ((-3294.7165, -3744.5940), (-3473.4094, -3625.9205))
STREET_PROPERTIES = re.compile(r'<td>([A-Z_]+)</td>\s*<td>(.*?)</td>')


def project(geometry):
    return transform(lambda x, y, z=None: local((x, y)), geometry)


def district_boundary(data_path):
    feature = district_boundary_feature(data_path)
    wgs84 = shape(feature['geometry'])
    assert wgs84.geom_type == 'Polygon' and wgs84.is_valid
    assert len(wgs84.exterior.coords) == 393
    return wgs84, project(wgs84)


def installed_road_features(data_path, harbour, source, turn_archive=None):
    features = list(source['features'])
    installed = [road['id'] for road in harbour['roads']]
    assert installed == [f['properties']['source_id'] for f in features], 'Harbour road/source mismatch'
    known = set(installed)

    def add_compiled(package, survey):
        ids = {road['id'] for road in package['roads']}
        assert known.isdisjoint(ids), 'A new road duplicates an installed road ID'
        known.update(ids)
        features.extend(f for f in survey['features'] if f['properties']['source_id'] in ids)

    if any((data_path / name).exists() for name in (area_roads.ROADS_NAME, area_roads.SOURCE_NAME,
                                                     area_roads.TERRAIN_NAME)):
        _, package, survey = area_roads.read_area_roads_locked(data_path)
        add_compiled(package, survey)
        if 'stonecutters_route' in package['metadata']:
            from sham_shui_po_waterfront_roads import waterfront_reversed_digitization

            members = package['metadata']['stonecutters_route']
            reversed_ids = waterfront_reversed_digitization(data_path, features)
            points = check_stonecutters_route(
                harbour['routes'], {road['id']: road for road in harbour['roads']},
                {f['properties']['source_id']: f for f in features}, members, reversed_ids, turn_archive)
            metres = sum(math.dist(a, b) for a, b in zip(points, points[1:]))
            print(f'ANTILA_STONECUTTERS_NATIVE_ROUTE_OK: {len(members)} signed sections, {metres:,.1f} m '
                  'from Lin Cheung Road to Lai Po Road, including native-direction checks at both joins')

    roads_path, source_path = data_path / sha_tin_roads.ROADS_NAME, data_path / sha_tin_roads.SOURCE_NAME
    if roads_path.exists() or source_path.exists():
        assert (data_path / 'sha-tin-terrain.json').is_file(), 'Sha Tin roads need terrain to load in the game'
        survey = decode_harbour(source_path.read_bytes())
        expected_survey, package = sha_tin_roads.compile_roads(survey['features'], harbour['roads'])
        assert encode(survey) == encode(expected_survey), 'Stale Sha Tin road survey'
        assert encode(decode_harbour(roads_path.read_bytes())) == encode(package), 'Stale Sha Tin runtime roads'
        add_compiled(package, survey)
    return features


def district_recreation_sites(data_path, district):
    footprints = defaultdict(list)
    recreation = json.loads((data_path / 'east-kowloon-open-spaces.json').read_bytes())
    for garden in recreation['gardens']:
        footprints[str(garden['site'])].extend(Polygon(r[0], r[1:]) for r in garden['rings'])

    if (data_path / area_roads.ROADS_NAME).is_file():
        parks = json.loads((data_path / area_parks.TARGET).read_bytes())
        metadata = parks['metadata']
        roads = (data_path / area_roads.ROADS_NAME).read_bytes()
        layout = (data_path / area_parks.AREA_LAYOUT_NAME).read_bytes()
        survey = (data_path / area_parks.SOURCE).read_bytes()
        for key, payload in (('roads_sha256', roads), ('layout_sha256', layout), ('source_sha256', survey)):
            assert hashlib.sha256(payload).hexdigest() == metadata[key], f'Stale Kowloon area park {key}'
        expected = set(json.loads(survey)['metadata']['sites'])
        if json.loads(roads)['metadata'].get('lung_cheung_lung_kui'):
            assert metadata.get('lookout_sources_sha256') == area_parks.LOOKOUT_SOURCES
            for name, expected_hash in area_parks.LOOKOUT_SOURCES.items():
                assert hashlib.sha256((data_path / name).read_bytes()).hexdigest() == expected_hash, name
            expected.add(area_parks.LOOKOUT_ID)
        ids = [park['id'] for park in parks['parks']]
        assert len(ids) == len(expected) and set(ids) == expected, 'Area parks must match their surveyed site IDs'
        for park in parks['parks']:
            # Use fitted surfaces: the area layer's reservation rings omit interior holes.
            footprints[park['id']].extend(Polygon(triangle) for triangle in park['green'])
            if 'apron' in park:
                footprints[park['id']].extend(Polygon(triangle) for triangle in park['apron']['surface'])

    places = set()
    for ident, polygons in footprints.items():
        footprint = union_all(polygons)
        assert not footprint.is_empty and footprint.area > 0, f'Empty recreation site {ident}'
        if district.intersection(footprint).area > footprint.area / 2:
            places.add(ident)
    return places


def missing_roads(archive_path, mapped_ids, wgs84, district, ground, reviewed_features):
    with archive_path.open('rb') as stream:
        assert hashlib.file_digest(stream, 'sha256').hexdigest() == CENTERLINE_SHA256, \
            'Use the reviewed WGS84 Transport Department CENTERLINE archive'
    levels = defaultdict(list)
    surface_supported = []
    surface_unsupported = []
    records = 0
    verified = set()
    xmin, ymin, xmax, ymax = wgs84.bounds
    with zipfile.ZipFile(archive_path) as archive, archive.open('doc.kml') as stream:
        for _, element in ET.iterparse(stream, events=('end',)):
            if element.tag != f"{{{NS['k']}}}Placemark":
                continue
            records += 1
            props = dict(STREET_PROPERTIES.findall(element.findtext('k:description', '', NS)))
            ident = props['ROUTE_ID']
            if ident in reviewed_features or ident not in mapped_ids:
                coords = [tuple(map(float, word.split(',')))
                          for word in element.find('.//k:coordinates', NS).text.split()]
            if ident in reviewed_features:
                feature = reviewed_features[ident]
                assert feature['properties'] == dict(props, source_id='TD_' + ident,
                                                     source_sha256=CENTERLINE_SHA256), ident
                assert feature['geometry'] == {'type': 'LineString',
                                               'coordinates': [list(point) for point in coords]}, ident
                verified.add(ident)
            if ident not in mapped_ids:
                xs, ys = zip(*(point[:2] for point in coords))
                if max(xs) >= xmin and min(xs) <= xmax and max(ys) >= ymin and min(ys) <= ymax:
                    line = LineString([local(point) for point in coords])
                    distance = district.intersection(line).length
                    if distance > .001:
                        level = int(props['ELEVATION'])
                        levels[level].append(distance)
                        if level == 0 and props['TRAVEL_DIRECTION'] in ('1', '2', '3'):
                            # Check the full carriageway, including across the administrative line.
                            support = surface_supported if ground.covers(line.buffer(6.05)) else surface_unsupported
                            support.append(distance)
            element.clear()
    assert records == 36583
    assert verified == reviewed_features.keys(), 'Installed source rows are missing from their TD archive'
    print(f'ANTILA_SHAM_SHUI_PO_ROAD_SOURCE_OK: {len(verified):,} installed rows from the reviewed TD archive matched')
    return levels, surface_supported, surface_unsupported


def triangle_union(triangles, window=None):
    polygons = [Polygon(triangle) for triangle in triangles]
    if window is not None:
        polygons = [polygon for polygon in polygons if polygon.intersects(window)]
    return union_all(polygons)


def check_waterfront_ground(data_path, data, metadata, district, road_support, baseline_data):
    previous_triangles = data['ground_triangles'][:PRIOR_GROUND_COUNT]
    assert metadata['baseline_ground_triangle_count'] == len(previous_triangles) == PRIOR_GROUND_COUNT
    assert digest(previous_triangles) == metadata['baseline_ground_triangles_sha256'] == PRIOR_GROUND_SHA256, \
        'The earlier ground triangles changed'
    previous_ground = triangle_union(previous_triangles)
    patch, marine_edge, provenance = build_waterfront(previous_ground, data_dir=data_path,
                                                     road_support=road_support)
    assert feature_digest({key: metadata[key] for key in provenance}) == feature_digest(provenance), \
        'Waterfront source provenance changed'
    assert patch.is_valid and patch.geom_type == 'Polygon'
    district_patch = patch.intersection(district)
    road_apron = patch.difference(district)
    assert abs(district_patch.area - 1_366_033.8509) < .02, 'The reviewed main CEDD land component changed'
    assert abs(road_apron.area - 14_505.234) < .02, 'The reviewed dry road apron changed'
    assert road_apron.difference(box(-3600, -3910, -3140, -3500)).area < .01
    pockets = road_apron.difference(road_support.buffer(3.0))
    assert abs(pockets.area - 4_486.379) < .02 and all(pockets.covers(Point(p)) for p in DRY_POCKET_PROBES), \
        'Road support beyond its shoulder must follow the two reviewed dry pockets'
    addition = triangle_union(data['ground_triangles'][PRIOR_GROUND_COUNT:])
    assert addition.symmetric_difference(patch).area < .02, 'Compiled ground differs from the surveyed fill'
    assert addition.intersection(previous_ground).area < .01, 'New triangles overlap previous ground'
    seam = previous_ground.boundary.intersection(patch.boundary)
    assert abs(seam.length - 682.776) < .02, 'The surveyed mainland patch must join the old ground'

    window = patch.buffer(3).envelope
    water = triangle_union(data['water_triangles'], window)
    assert water.intersection(patch).area < .01, 'Compiled water overlaps the surveyed mainland extension'
    walls = union_all([LineString(points) for points in data['kowloon_boundary']])
    new_ground = previous_ground.union(addition)
    ground_boundary = new_ground.boundary
    assert walls.difference(ground_boundary.buffer(.35)).length < .05, \
        'An artificial wall lies outside the compiled ground boundary'
    interior_seam = seam.difference(ground_boundary.intersection(window).buffer(.35))
    assert walls.intersection(interior_seam.buffer(.02)).length < .05, 'An artificial wall crosses the old seam'
    assert walls.intersection(patch.buffer(-.35)).length < .05, 'An artificial wall crosses the new land'
    coast = union_all([LineString(points).intersection(window) for points in data['kowloon_coastline']])
    assert marine_edge.difference(coast.buffer(.02)).length < .05, 'The new surveyed waterfront is missing its shore'

    if baseline_data is not None:
        previous = decode_harbour((baseline_data / 'cross-harbour.json').read_bytes())
        assert previous['ground_triangles'] == previous_triangles, 'Ground changed from the supplied baseline'
        assert digest(previous['water_triangles']) == PRIOR_WATER_SHA256, 'The supplied earlier water changed'
        previous_water = triangle_union(previous['water_triangles'])
        expected_water = previous_water.difference(patch)
        assert triangle_union(data['water_triangles']).symmetric_difference(expected_water).area < .02, \
            'Water changed outside the surveyed mainland extension'
        assert digest(previous['kowloon_coastline']) == PRIOR_COAST_SHA256, 'The supplied earlier seawalls changed'
        old_coast = union_all([LineString(line) for line in previous['kowloon_coastline']])
        new_coast = union_all([LineString(line) for line in data['kowloon_coastline']])
        assert old_coast.difference(new_coast.buffer(.02)).length < .05, 'An earlier surveyed coastline changed'
        assert new_coast.difference(old_coast.union(marine_edge).buffer(.02)).length < .05, \
            'New coastline lies outside the reviewed survey'
        assert digest(previous['kowloon_boundary']) == PRIOR_WALLS_SHA256, 'The supplied earlier walls changed'
        old_walls = union_all([LineString(line) for line in previous['kowloon_boundary']])
        wall_edit = patch.buffer(.35)
        assert old_walls.difference(walls.buffer(.02)).difference(wall_edit).length < .05, \
            'An artificial boundary was removed away from the former waterfront seam'
        assert walls.difference(old_walls.buffer(.02)).difference(wall_edit).length < .05, \
            'An artificial boundary was added away from the new waterfront'
        earlier_west = shape(previous['kowloon_west_land'])
        assert shape(data['kowloon_west_land']).symmetric_difference(earlier_west.union(patch)).area < .02
        for key in ('bounds', 'island_land', 'island_coastline', 'island_boundary', 'kowloon_east_land',
                    'harbour_paving_triangles', 'tubes'):
            assert data[key] == previous[key], f'Waterfront changed unrelated compiled {key}'
    assert digest(data['kowloon_boundary']) == WATERFRONT_WALLS_SHA256, 'The reviewed artificial boundary changed'
    assert digest(data['kowloon_coastline']) == WATERFRONT_COAST_SHA256, 'The reviewed seawalls changed'
    print(f'ANTILA_SHAM_SHUI_PO_WATERFRONT_TERRAIN_OK: {district_patch.area:,.2f} m² surveyed district land; '
          f'{road_apron.area:,.2f} m² dry public road support outside the district; '
          f'{seam.length:,.2f} m joined seam; {marine_edge.length:,.2f} m new surveyed shore')


def check_waterfront_roads(data, source, metadata, ground, turn_archive):
    assert metadata['previous_road_count'] == PRIOR_ROAD_COUNT
    assert metadata['previous_source_count'] == PRIOR_ROAD_COUNT
    assert metadata['previous_route_count'] == PRIOR_ROUTE_COUNT
    route = data['routes'][PRIOR_ROUTE_COUNT]
    assert route['name'] == STONECUTTERS_ROUTE_NAME
    members = route['source_ids']
    assert digest(members) == WATERFRONT_ITINERARY_SHA256, 'The reviewed signed waterfront itinerary changed'
    roads = {road['id']: road for road in data['roads']}
    features = {feature['properties']['source_id']: feature for feature in source['features']}
    earlier_roads = {road['id'] for road in data['roads'][:PRIOR_ROAD_COUNT]}
    required = {member.lstrip('-') for member in members}
    added_ids = required - earlier_roads
    assert len(added_ids) == WATERFRONT_ROAD_COUNT
    assert set(list(roads)[PRIOR_ROAD_COUNT:WATERFRONT_ROAD_END]) == added_ids and metadata['added_road_ids'] == sorted(added_ids), \
        'The selected waterfront roads do not match the signed public itinerary'
    for ident in required:
        road, feature = roads[ident], features[ident]
        properties = feature['properties']
        assert road['name'] == properties['STREET_ENAME'] and properties['ELEVATION'] == '0', ident
        assert road['source_level'] == 0 and all(y == 0 for _, y, _ in road['points']), ident
        if ident in added_ids:
            assert ident == 'TD_' + properties['ROUTE_ID'] and properties['source_sha256'] == CENTERLINE_SHA256
            assert road['width'] == 12, ident
        centreline = LineString([(x, z) for x, _, z in road['points']])
        assert centreline.buffer(road['width'] / 2).difference(ground).area < .01, \
            (ident, 'Waterfront carriageway lacks ground')

    points, official_ids = drive_points(roads, features, members)
    assert points == route['points'], 'Runtime route samples do not follow its signed TD itinerary'
    assert math.dist(points[0], [-3303.883, 0, -4149.3852]) < .002
    assert math.dist(points[-1], [-2402.7942, 0, -3776.3562]) < .002
    _, connected_official_ids = drive_points(roads, features, ('TD_9002', *members, 'TD_7415'))
    if turn_archive is not None:
        check_turns(turn_archive, connected_official_ids, label='ANTILA_STONECUTTERS_ARCHIVE_TURNS_OK')
    length = sum(math.dist(a, b) for a, b in zip(points, points[1:]))
    print(f'ANTILA_STONECUTTERS_ARCHIVE_OK: {len(added_ids)} appended official roads; '
          f'{len(official_ids)} archived harbour itinerary sections and {length:,.1f} m')
    return {feature['properties']['ROUTE_ID']: feature for feature in source['features']
            if feature['properties']['source_id'] in added_ids}


def check(data_path=DATA, centerline_archive=None, baseline_data=None, turn_archive=None):
    wgs84, district = district_boundary(data_path)
    with harbour_publication_lock(data_path):
        data = decode_harbour((data_path / 'cross-harbour.json').read_bytes())
        source = decode_harbour((data_path / 'cross-harbour-source.geojson').read_bytes())
        runtime = data_path / 'cross-harbour-runtime.json'
        if runtime.exists() or WATERFRONT_KEY in data['metadata']:
            assert runtime.read_bytes() == encode_runtime_harbour(data).encode('utf-8'), 'The in-game harbour data is stale'
        installed_features = installed_road_features(data_path, data, source, turn_archive)
        places = district_recreation_sites(data_path, district)
    source, data = kwun_tong_baseline(source, data)
    assert digest(data['roads'][:PRIOR_ROAD_COUNT]) == PRIOR_ROADS_SHA256, 'An earlier road changed'
    assert digest(source['features'][:PRIOR_ROAD_COUNT]) == PRIOR_SOURCE_SHA256, 'An earlier road source changed'
    assert digest(data['routes'][:PRIOR_ROUTE_COUNT]) == PRIOR_ROUTES_SHA256, 'An earlier drive changed'
    assert source['metadata']['source'] == SOURCE and source['metadata']['source_crs'] == 'EPSG:4326'
    assert source['metadata']['source_sha256'] == CENTERLINE_SHA256
    assert [r['id'] for r in data['roads']] == [f['properties']['source_id'] for f in source['features']]
    waterfront = data['metadata'].get(WATERFRONT_KEY)
    assert waterfront == source['metadata'].get(WATERFRONT_KEY), 'Road and source waterfront markers disagree'
    expected_roads = PRIOR_ROAD_COUNT + (WATERFRONT_ROAD_COUNT if waterfront is not None else 0)
    expected_routes = PRIOR_ROUTE_COUNT + (1 if waterfront is not None else 0)
    connections = data['metadata'].get(CONNECTION_KEY)
    assert connections == source['metadata'].get(CONNECTION_KEY), 'Road and source district connection markers disagree'
    if connections is not None:
        assert waterfront is not None, 'The district connections require the reviewed waterfront prefix'
        connection_baseline(source, data)
        expected_roads += len(connections['source_ids'])
        expected_routes += len(connections['routes'])
    assert len(data['roads']) == len(source['features']) == expected_roads and len(data['routes']) == expected_routes, \
        'The waterfront marker disagrees with the road, source or route inventory'
    expected_water = PRIOR_WATER_SHA256 if waterfront is None else WATERFRONT_WATER_SHA256
    assert digest(data['water_triangles']) == expected_water, 'The reviewed water triangles changed'

    ground = triangle_union(data['ground_triangles'])
    cedd_feature = comparison_mainland_feature(data_path)
    mainland = project(shape(cedd_feature['geometry'])).intersection(district)
    mapped_area = district.intersection(ground).area
    unmapped_mainland = mainland.difference(ground)
    assert ground.is_valid and mapped_area > 0
    print(f'ANTILA_SHAM_SHUI_PO_TERRAIN: {district.area / 1e6:.6f} km² official district; '
          f'{mapped_area / 1e6:.6f} km² modeled ground; '
          f'{mainland.area / 1e6:.6f} km² CEDD mainland; '
          f'{unmapped_mainland.area / 1e6:.6f} km² unmapped CEDD mainland')
    if waterfront is not None:
        assert digest(data['roads'][PRIOR_ROAD_COUNT:WATERFRONT_ROAD_END]) == WATERFRONT_ROADS_SHA256, 'The reviewed sampled roads changed'
        assert digest(source['features'][PRIOR_ROAD_COUNT:WATERFRONT_ROAD_END]) == WATERFRONT_SOURCE_SHA256, 'The reviewed road sources changed'
        reviewed_features = check_waterfront_roads(data, source, waterfront, ground, turn_archive)
        road_support = union_all([LineString([local(point) for point in feature['geometry']['coordinates']])
                                  .buffer(6.05) for feature in reviewed_features.values()])
        check_waterfront_ground(data_path, data, waterfront, district, road_support, baseline_data)
    else:
        assert digest(data['ground_triangles']) == PRIOR_GROUND_SHA256, 'The earlier ground changed without a waterfront marker'
        assert digest(data['kowloon_boundary']) == PRIOR_WALLS_SHA256, 'The earlier walls changed without a waterfront marker'
        assert digest(data['kowloon_coastline']) == PRIOR_COAST_SHA256, 'The earlier seawalls changed without a waterfront marker'

    mapped_ids = set()
    road_lengths = []
    for feature in installed_features:
        mapped_ids.add(feature['properties']['ROUTE_ID'])
        line = LineString([local(point) for point in feature['geometry']['coordinates']])
        distance = district.intersection(line).length
        if distance > .001:
            road_lengths.append(distance)
    assert len(mapped_ids) == len(installed_features), 'A Transport Department road key is duplicated'
    print(f'ANTILA_SHAM_SHUI_PO_ROADS: {len(road_lengths):,} sections; '
          f'{sum(road_lengths) / 1000:.6f} km of modeled centerline inside the district')

    print(f'ANTILA_SHAM_SHUI_PO_PUBLIC_SPACES: {len(places)} surveyed recreation sites mostly inside the district')

    if centerline_archive is not None:
        archive_features = {feature['properties']['ROUTE_ID']: feature for feature in installed_features
                            if feature['properties'].get('source_sha256') == CENTERLINE_SHA256}
        levels, supported, unsupported = missing_roads(centerline_archive, mapped_ids, wgs84, district, ground,
                                                       archive_features)
        print('ANTILA_SHAM_SHUI_PO_UNMAPPED_TD: ' + '; '.join(
            f'level {level}: {len(distances)} sections / {sum(distances) / 1000:.6f} km'
            for level, distances in sorted(levels.items())))
        print(f'ANTILA_SHAM_SHUI_PO_UNMAPPED_SURFACE: {len(supported)} sections with a full terrain-supported '
              f'12 m carriageway / {sum(supported) / 1000:.6f} km; {len(unsupported)} sections with incomplete '
              f'terrain support / {sum(unsupported) / 1000:.6f} km')
    print(f'ANTILA_SHAM_SHUI_PO_DISTRICT_OK: {PRIOR_ROAD_COUNT:,} prior road and source records and '
          f'{PRIOR_ROUTE_COUNT} prior drives preserved')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--centerline-archive', type=Path, help='Reviewed WGS84 TD CENTERLINE.kmz')
    parser.add_argument('--turn-archive', type=Path, help='Reviewed WGS84 TD TURN.kmz')
    parser.add_argument('--baseline-data', type=Path, help='Data directory of the pre-waterfront map')
    args = parser.parse_args()
    check(centerline_archive=args.centerline_archive, baseline_data=args.baseline_data, turn_archive=args.turn_archive)
