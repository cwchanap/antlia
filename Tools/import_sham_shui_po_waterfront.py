"""Compile the selected Stonecutters mainland patch from bundled government survey sources."""
import gzip
import hashlib
import json
import math

from shapely import get_parts, make_valid, union_all
from shapely.geometry import Point, Polygon, box, shape
from shapely.ops import transform

from import_map import ROOT, local
from import_tunnel import STONECUTTERS_RETURN_LOOP

SOURCE_NAME = 'sham-shui-po-waterfront-source.geojson.gz'
SOURCE_SHA256 = 'ec84eba53f836ef5aa7a72a89ed68dca8d40886eb61f7285521fa53d5e07c72e'
DISTRICT_NAME = 'sham-shui-po-district-boundary.geojson'
DISTRICT_PROVIDER = 'Home Affairs Department, HKSAR Government'
DISTRICT_SOURCE = 'https://www.had.gov.hk/psi/hong-kong-administrative-boundaries/hksar_18_district_boundary.json'
DISTRICT_SOURCE_CRS = 'EPSG:4326'
DISTRICT_FEATURE_SHA256 = 'd8c5ae7359a5aa34b3341f4e98f273898abacf58d1f2ea16f095d2330000eab3'
MAINLAND_SOURCE = ('https://portal.csdi.gov.hk/csdi-webpage/file-api?'
                   'dataset_id=cedd_rcd_1636520962284_7237&format=geojson&layer_name=Coastline')
MAINLAND_RESPONSE_SHA256 = '64d311e189366a5f839fec5e358f7f0bf255a5c6951ddb33c8ae5e4df96e6a94'
MAINLAND_FEATURE_SHA256 = '7cf801cace96e957576d9afa7fe5adfffc4504fea34d75aab8d7900925ea8519'
SURVEY_CROP = (-4460, -4050, -2250, -1950)
MAIN_COMPONENT = Point(-3600, -3300)
MAIN_COMPONENT_CONTEXT_M = 90
SEA_FILL_IDS = {1210018209, 1210018214, 1210018219, 1210018227}
PUBLIC_ROAD_SUPPORT_WINDOW = (-3600, -3910, -3140, -3500)
PUBLIC_ROAD_SUPPORT_MARGIN_M = 3
PUBLIC_ROAD_DRY_POCKET_PROBES = (Point(-3294.716, -3744.594), Point(-3473.409, -3625.920))
STONECUTTERS_ROUTE_NAME = 'Stonecutters Island return loop'
STONECUTTERS_ROUTE_INDEX = 17
# The original harbour snapshot stored this trip in reverse native digitization.
STONECUTTERS_NATIVE_ROUTE = tuple(member[1:] if member.startswith('-') else '-' + member
                                 for member in reversed(STONECUTTERS_RETURN_LOOP))


def corrected_stonecutters_route(routes):
    if len(routes) <= STONECUTTERS_ROUTE_INDEX:
        raise ValueError('Stonecutters correction requires its retained harbour route')
    route = routes[STONECUTTERS_ROUTE_INDEX]
    if (route['name'] != STONECUTTERS_ROUTE_NAME
            or tuple(route['source_ids']) not in (tuple(STONECUTTERS_RETURN_LOOP), STONECUTTERS_NATIVE_ROUTE)):
        raise ValueError('Stonecutters correction requires its reviewed 31-section harbour itinerary')
    return list(STONECUTTERS_NATIVE_ROUTE)


def check_stonecutters_route(routes, roads, features, members, reversed_digitization, turn_archive=None):
    from check_wong_tai_sin_district import check_turns, drive_points

    if list(members) != corrected_stonecutters_route(routes):
        raise ValueError('Stonecutters route differs from the surveyed Lin Cheung to Lai Po itinerary')
    points, _ = drive_points(roads, features, members, reversed_digitization=reversed_digitization)
    original = routes[STONECUTTERS_ROUTE_INDEX]
    expected = original['points'] if tuple(original['source_ids']) == STONECUTTERS_NATIVE_ROUTE else original['points'][::-1]
    if len(points) != len(expected) or any(math.dist(a, b) > .001 for a, b in zip(points, expected)):
        raise ValueError('Corrected Stonecutters route does not follow the existing paved loop')
    _, joined_ids = drive_points(roads, features, ('-TD_7415', *members, '-TD_9002'),
                                 reversed_digitization=reversed_digitization)
    if turn_archive is not None:
        check_turns(turn_archive, joined_ids, label='ANTILA_STONECUTTERS_NATIVE_TURNS_OK')
    return points


def feature_digest(feature):
    encoded = json.dumps(feature, ensure_ascii=False, sort_keys=True, separators=(',', ':'), allow_nan=False)
    return hashlib.sha256(encoded.encode()).hexdigest()


def district_boundary_feature(data_dir):
    source = json.loads((data_dir / DISTRICT_NAME).read_bytes())
    feature, = source['features']
    properties = feature['properties']
    metadata = source['metadata']
    if (properties.get('地區號碼') != 'F' or properties.get('District') != 'Sham Shui Po District' or
            metadata.get('provider') != DISTRICT_PROVIDER or metadata.get('source') != DISTRICT_SOURCE or
            metadata.get('source_crs') != DISTRICT_SOURCE_CRS or
            metadata.get('feature_sha256') != DISTRICT_FEATURE_SHA256 or
            feature_digest(feature) != DISTRICT_FEATURE_SHA256):
        raise ValueError('Invalid pinned Sham Shui Po district boundary')
    return feature


def comparison_mainland_feature(data_dir):
    shoreline = json.loads((data_dir / 'east-kowloon-shoreline.geojson').read_bytes())
    source = shoreline['kai_tak_coast_sources']['reclamation']
    features = source['features']
    metadata = source['metadata']
    if metadata.get('source') != MAINLAND_SOURCE:
        raise ValueError('Unexpected pinned comparison mainland source URL')
    if (len(features) != 1 or metadata.get('response_sha256') != MAINLAND_RESPONSE_SHA256 or
            feature_digest(features[0]) != MAINLAND_FEATURE_SHA256):
        raise ValueError('Unexpected pinned comparison mainland feature')
    return features[0]


def local_shape(feature):
    return transform(lambda longitude, latitude, height=None: local((longitude, latitude)), shape(feature['geometry']))


def mapped_polygons(features):
    return union_all([p for feature in features for p in get_parts(make_valid(local_shape(feature)))
                      if p.geom_type == 'Polygon'])


def build_waterfront(existing_land, data_dir=ROOT / 'Data', *, road_support=None):
    """Return the principal new land polygon, its surveyed marine edge and source provenance.

    Call with the retained pre-waterfront mainland. The returned patch excludes
    this mainland and its marine edge excludes both land cuts and the shared seam.
    Optional road support is the approved public carriageway polygons. The dry
    shoulders and enclosed traffic islands outside the district are derived here.
    """
    source_bytes = (data_dir / SOURCE_NAME).read_bytes()
    source_sha256 = hashlib.sha256(source_bytes).hexdigest()
    if source_sha256 != SOURCE_SHA256:
        raise ValueError('Unexpected pinned Sham Shui Po waterfront survey digest')
    source = json.loads(gzip.decompress(source_bytes))
    sea_rows = source['features']
    if (len(sea_rows) != len(SEA_FILL_IDS) or
            {f['properties']['FEATURE_ID'] for f in sea_rows} != SEA_FILL_IDS or
            any(f['properties']['FEATURECODE'] != 'SEF' or f['properties']['DATASTATUS'] != 'E' for f in sea_rows)):
        raise ValueError('Expected the four existing iB1000 sea-fill polygons')

    district = local_shape(district_boundary_feature(data_dir))
    if not district.is_valid:
        raise ValueError('Invalid Sham Shui Po district geometry')

    mainland_feature = comparison_mainland_feature(data_dir)
    coarse_mainland = mapped_polygons((mainland_feature,)).intersection(district)
    coarse_gap = coarse_mainland.difference(existing_land)
    main_gap = next((part for part in get_parts(coarse_gap) if part.covers(MAIN_COMPONENT)), None)
    if main_gap is None or main_gap.geom_type != 'Polygon':
        raise ValueError('Cannot locate the existing Stonecutters mainland gap')

    crop = box(*SURVEY_CROP)
    sea = mapped_polygons(sea_rows).intersection(crop)
    government_land = crop.difference(sea)
    scoped_land = government_land.intersection(district).intersection(
        main_gap.buffer(MAIN_COMPONENT_CONTEXT_M, quad_segs=4)).difference(existing_land)
    patch = next((part for part in get_parts(scoped_land) if part.covers(MAIN_COMPONENT)), None)
    if patch is None or patch.geom_type != 'Polygon' or not patch.is_valid:
        raise ValueError('Cannot locate the surveyed Stonecutters component')

    district_land_m2 = patch.area
    support_m2 = carriageway_m2 = dry_pockets_m2 = 0
    if road_support is not None:
        if road_support.geom_type not in ('Polygon', 'MultiPolygon') or not road_support.is_valid:
            raise ValueError('Stonecutters public road support requires valid carriageway polygons')
        missing = road_support.difference(existing_land.union(patch))
        window = box(*PUBLIC_ROAD_SUPPORT_WINDOW)
        if missing.difference(government_land.intersection(window)).area > .001 or missing.intersection(district).area > .001:
            raise ValueError('Stonecutters carriageway needs support outside the reviewed dry road window')
        apron = missing.buffer(PUBLIC_ROAD_SUPPORT_MARGIN_M, quad_segs=4).intersection(window).difference(
            union_all([existing_land, district, sea]))
        patch = patch.union(apron)
        if (patch.geom_type != 'Polygon' or not patch.is_valid or
                road_support.difference(existing_land.union(patch)).area > .001):
            raise ValueError('Stonecutters dry road support must join the principal mainland and cover the carriageway')

        # The two pockets are enclosed by the district land and the road apron.
        # The survey confirms dry land throughout both traffic islands.
        pockets = [Polygon(ring) for ring in patch.interiors]
        reviewed_pockets = [pocket for pocket in pockets
                            if any(pocket.covers(probe) for probe in PUBLIC_ROAD_DRY_POCKET_PROBES)]
        if (len(reviewed_pockets) != len(PUBLIC_ROAD_DRY_POCKET_PROBES) or
                any(not window.covers(pocket) or not government_land.covers(pocket) or
                    pocket.intersection(district).area > .001 for pocket in reviewed_pockets)):
            raise ValueError('Stonecutters traffic islands must stay inside the surveyed dry road window')
        dry_pockets = union_all(reviewed_pockets)
        patch = patch.union(dry_pockets)
        dry_pockets_m2 = dry_pockets.area
        support_m2, carriageway_m2 = apron.area + dry_pockets_m2, missing.area

    west, south, east, north = source['metadata']['bbox_wgs84']
    xmin, zmax = local((west, south))
    xmax, zmin = local((east, north))
    if not box(xmin, zmin, xmax, zmax).covers(patch) or sea.intersection(patch).area > .001:
        raise ValueError('Stonecutters ground leaves the surveyed envelope or enters surveyed sea')

    marine_edge = union_all([part for part in get_parts(patch.boundary.intersection(sea.boundary))
                             if part.geom_type == 'LineString'])
    join = patch.boundary.intersection(existing_land.boundary)
    land_cut = patch.boundary.difference(union_all([marine_edge, join]))
    if join.length < 1 or marine_edge.is_empty or patch.intersection(existing_land).area > .001:
        raise ValueError('Stonecutters patch must join previously modeled ground without replacing it')

    line_source = source['shoreline_crosscheck']
    independent_lines = union_all([local_shape(f) for f in line_source['features']
                                   if f['properties']['CARTOHYDROLINETYPE'] in ('SW', 'HW')])
    corroborated = marine_edge.intersection(independent_lines.buffer(1)).length
    if corroborated < .9 * marine_edge.length:
        raise ValueError('The sea-fill shoreline disagrees with the independent seawall and high-water survey')

    return patch, marine_edge, {
        'survey_path': f'Data/{SOURCE_NAME}',
        'survey_sha256': source_sha256,
        'survey_source': source['metadata'],
        'shoreline_crosscheck_source': line_source['metadata'],
        'district_source': DISTRICT_SOURCE,
        'district_feature_sha256': DISTRICT_FEATURE_SHA256,
        'comparison_mainland_source': MAINLAND_SOURCE,
        'comparison_mainland_response_sha256': MAINLAND_RESPONSE_SHA256,
        'comparison_mainland_feature_sha256': MAINLAND_FEATURE_SHA256,
        'surveyed_sea_ids': sorted(SEA_FILL_IDS),
        'bounds': patch.bounds,
        'added_land_m2': round(patch.area, 3),
        'district_land_m2': round(district_land_m2, 3),
        'public_road_support_m2': round(support_m2, 3),
        'public_road_support_carriageway_m2': round(carriageway_m2, 3),
        'public_road_support_dry_pockets_m2': round(dry_pockets_m2, 3),
        'public_road_support_window': PUBLIC_ROAD_SUPPORT_WINDOW,
        'public_road_support_margin_m': PUBLIC_ROAD_SUPPORT_MARGIN_M,
        'surveyed_marine_edge_m': round(marine_edge.length, 3),
        'corroborated_marine_edge_m': round(corroborated, 3),
        'land_cut_m': round(land_cut.length, 3),
        'baseline_land_join_m': round(join.length, 3),
        'coarse_false_land_m2': round(main_gap.intersection(sea).area, 3),
        'processing': ('Add the principal missing land within the official district with the detailed sea-fill complement. '
                       'The comparison mainland component bounds the review extent. Preserve the mapped mainland and secondary fragments. '
                       'Marine edge follows the surveyed sea boundary. Land-side district cuts are authored. '
                       'Outside-district support covers the verified dry public road corridor, shoulders and enclosed traffic islands.'),
    }
