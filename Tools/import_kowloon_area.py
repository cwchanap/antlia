"""Compile surveyed neighbourhood streets into the existing Kowloon driving map."""
import argparse
from bisect import bisect_right
from collections import deque
import hashlib
import json
import math
from pathlib import Path

from shapely import STRtree, union_all
from shapely.geometry import LineString, Point, Polygon, box, shape

from check_wong_tai_sin_district import TURN_SHA256
from export_runtime_harbour import decode, harbour_publication_lock
from import_kowloon_infill import infill_baseline
from import_kwun_tong import (
    DATA, DEFAULT_WIDTH_M, RUNTIME, assemble_corridor, encode, extract_td_features,
    nearby_triangles, payload_sha256, read_harbour, sample_surface_road,
)
from import_shoreline import project_polygon
from import_sham_shui_po_waterfront import STONECUTTERS_NATIVE_ROUTE, check_stonecutters_route
from import_tunnel import WONG_TAI_SIN_CENTERLINE_SHA256, local, publish_harbour
from kowloon_area_terrain import TERRAIN_NAME, compile_area_terrain, cut_underpass_ramps
from kowloon_infill_building_inputs import AREA_LAYOUT_NAME, LAYOUT_NAME, LEGACY_LAYOUTS
import lung_cheung_lung_kui_roads
import sham_shui_po_waterfront_roads as waterfront_roads
import sham_shui_po_local_roads

SOURCE_NAME = 'kowloon-area-source.geojson'
ROADS_NAME = 'kowloon-area-roads.json'
BASE_RUNTIME_SHA256 = 'afb1dd8de7bf5ce143ecbd33521b16cfc05637d85d1c52146e6f2d6df79fb9e3'
BASE_ROAD_COUNT = 7852
ENDPOINT_TOLERANCE_M = .12
MAX_PROFILE_GRADE = .12
GRADE_TOLERANCE = 1e-9
EDITION_KEY = 'kowloon_area'
SO_UK_TAI_PO_AREA = 'So Uk and Tai Po crossings'


def area_specifications(*, full_coverage=True, grade_separation=False, return_connections=False, sham_shui_po=False,
                        lung_cheung_lung_kui=False, sham_shui_po_local=False, ching_cheung=False,
                        so_uk_tai_po=False):
    if so_uk_tai_po and not ching_cheung:
        raise ValueError('The So Uk and Tai Po crossings require the preceding Ching Cheung corridor')
    if ching_cheung and not sham_shui_po_local:
        raise ValueError('The Ching Cheung westbound corridor requires the preceding Sham Shui Po local connections')
    if sham_shui_po_local and not lung_cheung_lung_kui:
        raise ValueError('The Sham Shui Po local connections require the Beacon Hill streets')
    if lung_cheung_lung_kui and not sham_shui_po:
        raise ValueError('The Beacon Hill roads require the preceding waterfront edition')
    if sham_shui_po and not (full_coverage and grade_separation and return_connections):
        raise ValueError('The Sham Shui Po waterfront requires the complete preceding Kowloon area edition')
    import kowloon_bay_area_extension
    import kowloon_bay_area_roads
    import kwun_tong_area_extension
    import kwun_tong_area_roads
    import tsz_wan_shan_area_extension
    import tsz_wan_shan_area_roads
    import west_kowloon_area_extension
    import west_kowloon_area_roads

    previous = (
        ('West Kowloon', west_kowloon_area_roads),
        ('Wong Tai Sin and Tsz Wan Shan', tsz_wan_shan_area_roads),
        ('Kai Tak and Kowloon Bay', kowloon_bay_area_roads),
        ('Choi Wan and upper Kwun Tong', kwun_tong_area_roads),
        ('Jordan and Tai Kok Tsui', west_kowloon_area_extension),
        ('Chuk Yuen and Choi Hung', tsz_wan_shan_area_extension),
        ('Kai Cheung Road and Kowloon Bay waterfront', kowloon_bay_area_extension),
        ('Choi Hing, Choi Wing and Jordan Valley', kwun_tong_area_extension),
    )
    if not full_coverage:
        return previous
    import kai_tak_bridge_area_roads
    import shun_lee_area_roads
    import tsz_wan_shan_area_completion
    import west_kowloon_neighbourhood_roads

    expanded = previous + (
        ('West Kowloon Station, Jordan and west Tai Kok Tsui', west_kowloon_neighbourhood_roads),
        ('Choi Hung Road and Lung Cheung Road connections', tsz_wan_shan_area_completion),
        ('Kai Tak Bridge Road', kai_tak_bridge_area_roads),
        ('Shun Lee and Sau Mau Ping', shun_lee_area_roads),
    )
    if not grade_separation:
        return expanded
    import austin_road_underpass_roads
    import shun_lee_crossing_roads

    separated = expanded + (
        ('Austin Road West underpass', austin_road_underpass_roads),
        ('Direct Shun Lee crossing', shun_lee_crossing_roads),
    )
    if not return_connections:
        return separated
    import austin_road_southbound_roads
    import austin_road_westbound_roads
    import shun_lee_westbound_roads

    returns = separated + (
        ('Lin Cheung Road southbound to Austin Road West', austin_road_southbound_roads),
        ('Austin Road West straight underpass', austin_road_westbound_roads),
        ('Westbound Shun Lee crossing', shun_lee_westbound_roads),
    )
    if not sham_shui_po:
        return returns
    waterfront = returns + (('Sham Shui Po waterfront', waterfront_roads),)
    if not lung_cheung_lung_kui:
        return waterfront
    beacon_hill = waterfront + (('Lung Cheung Road and Lung Kui Road', lung_cheung_lung_kui_roads),)
    if not sham_shui_po_local:
        return beacon_hill
    local_connections = beacon_hill + (('Sham Shui Po local connections', sham_shui_po_local_roads),)
    if not ching_cheung:
        return local_connections
    import ching_cheung_roads

    ching_cheung_corridor = local_connections + (('Lung Cheung Road and Ching Cheung Road', ching_cheung_roads),)
    if not so_uk_tai_po:
        return ching_cheung_corridor
    import so_uk_tai_po_crossings_roads

    return ching_cheung_corridor + ((SO_UK_TAI_PO_AREA, so_uk_tai_po_crossings_roads),)


def so_uk_asphalt_boundary(data, terminal_feature, width):
    survey = data / sham_shui_po_local_roads.SO_UK_SURFACE_SURVEY
    payload = survey.read_bytes()
    if hashlib.sha256(payload).hexdigest() != sham_shui_po_local_roads.SO_UK_SURFACE_SURVEY_SHA256:
        raise ValueError(f'So Uk asphalt differs from the reviewed {survey.name}')
    feature, = decode(payload)['features']
    properties = feature['properties']
    if (properties['FEATURE_ID'], properties['FEATURECODE'], properties['DATALEVEL']) != (1210002332, 'ROD', 'OG'):
        raise ValueError('So Uk asphalt requires the surveyed at-grade CEDD roadway')
    polygon = project_polygon(feature['geometry'])
    line = LineString([local(point) for point in terminal_feature['geometry']['coordinates']])
    # Keep only the boundary around this stroke, well past the asphalt feather at both junctions.
    boundary = polygon.intersection(box(*line.buffer(width / 2 + 6).bounds))
    if boundary.geom_type != 'Polygon' or not boundary.covers(line):
        raise ValueError('The CEDD asphalt boundary must cover the full So Uk terminus centreline')
    return [[[round(x, 4), round(z, 4)] for x, z in ring.coords]
            for ring in (boundary.exterior, *boundary.interiors)]


def specification(features, terrain_sha256=None, *, data=DATA, grade_separation=False, return_connections=False, sham_shui_po=False,
                  lung_cheung_lung_kui=False, waterfront_native_directions=False, sham_shui_po_local=False,
                  ching_cheung=False, fitted_deck_edges=False, so_uk_tai_po=False):
    if waterfront_native_directions and not lung_cheung_lung_kui:
        raise ValueError('The native waterfront directions require the preceding Beacon Hill edition')
    if sham_shui_po_local and not waterfront_native_directions:
        raise ValueError('The Sham Shui Po local connections require the corrected waterfront directions')
    if fitted_deck_edges and not ching_cheung:
        raise ValueError('Fitted deck edges require the Ching Cheung westbound corridor')
    if so_uk_tai_po and not fitted_deck_edges:
        raise ValueError('The So Uk and Tai Po crossings require the fitted Ching Cheung decks')
    rows = {feature['properties']['source_id']: feature for feature in features}
    found = set()
    widths = {}
    profiles = {}
    tunnels = {}
    cover = {}
    crossings = {}
    land_deck_ids = set()
    survey_digests = {}
    reprofiled = set()
    physical_paths = []
    drive_guides = []
    junctions = []
    shared_tunnel_walls = []
    areas = []
    for name, district in area_specifications(full_coverage=terrain_sha256 is not None, grade_separation=grade_separation,
                                              return_connections=return_connections, sham_shui_po=sham_shui_po,
                                              lung_cheung_lung_kui=lung_cheung_lung_kui, sham_shui_po_local=sham_shui_po_local,
                                              ching_cheung=ching_cheung, so_uk_tai_po=so_uk_tai_po):
        ids = list(district.SOURCE_IDS)
        district_ids = set(ids)
        replacements = set(getattr(district, 'REPROFILED_IDS', ()))
        official_ids = district_ids | replacements
        modeled_approaches = found & getattr(district, 'DECK_PROFILES', {}).keys()
        if (not ids or len(ids) != len(district_ids) or district_ids & replacements or found & official_ids
                or not official_ids <= rows.keys() or not district.WIDTHS.keys() <= (official_ids | modeled_approaches)):
            raise ValueError(f'Invalid or overlapping road inventory for {name}')
        official = [feature for feature in features if feature['properties']['source_id'] in official_ids]
        if payload_sha256(official) != district.SOURCE_FEATURES_SHA256:
            raise ValueError(f'{name} source rows differ from the reviewed Transport Department selection')
        connections = district.CONNECTION_PATHS
        physical = getattr(district, 'PHYSICAL_DRIVE_PATHS', ())
        if district is waterfront_roads and not waterfront_native_directions:
            connections = physical = waterfront_roads.LEGACY_CONNECTION_PATHS
        paths = [list(path) for path in connections]
        connection_sources = official_ids if name == SO_UK_TAI_PO_AREA else district_ids
        if not paths or any(len(path) < 2 or not set(member.lstrip('-') for member in path).intersection(connection_sources)
                            for path in paths):
            raise ValueError(f'{name} needs reviewed signed connections to its new streets')
        if any(type(width) not in (int, float) or not math.isfinite(width) or width <= 0
               for width in district.WIDTHS.values()):
            raise ValueError(f'{name} has an invalid carriageway width')
        found.update(official_ids)
        reprofiled.update(replacements)
        widths.update(district.WIDTHS)
        profiles.update(getattr(district, 'DECK_PROFILES', {}))
        tunnels.update(getattr(district, 'UNDERPASS_PROFILES', {}))
        cover.update(getattr(district, 'COVERED_RANGES', {}))
        district_crossings = getattr(district, 'LAND_DECK_CROSSINGS', {})
        if district_crossings:
            crossings.update(district_crossings)
            land_deck_ids.update(district.DECK_PROFILES)
        survey_digests.update(getattr(district, 'SURVEY_SHA256', {}))
        for path in physical:
            if list(path) not in paths:
                raise ValueError(f'{name} needs a signed connection for each physical drive')
            physical_paths.append(list(path))
        drive_guides.extend(getattr(district, 'PHYSICAL_DRIVE_GUIDES', ()))
        junctions.extend(getattr(district, 'ROAD_JUNCTIONS', ()))
        shared_tunnel_walls.extend(getattr(district, 'SHARED_TUNNEL_WALLS', ()))
        areas.append({'name': name, 'source_ids': ids, 'connection_paths': paths})
    if found != rows.keys() or len(rows) != len(features):
        raise ValueError('The Kowloon area source contains extra or duplicate rows')
    metadata = {
        'version': 1,
        'previous_road_count': BASE_ROAD_COUNT,
        'base_runtime_sha256': BASE_RUNTIME_SHA256,
        'building_layout': True,
        'centerline_archive_sha256': WONG_TAI_SIN_CENTERLINE_SHA256,
        'turn_archive_sha256': TURN_SHA256,
        'source_rows_sha256': payload_sha256(features),
        'carriageway_widths_m': widths,
        'areas': areas,
    }
    if sham_shui_po:
        metadata['sham_shui_po_waterfront'] = True
    if lung_cheung_lung_kui:
        metadata['lung_cheung_lung_kui'] = True
        metadata['direction_surveys_sha256'] = {lung_cheung_lung_kui_roads.DIRECTION_SURVEY:
                                               lung_cheung_lung_kui_roads.DIRECTION_SURVEY_SHA256}
    if waterfront_native_directions:
        metadata['waterfront_native_directions'] = True
        metadata['stonecutters_route'] = list(STONECUTTERS_NATIVE_ROUTE)
        metadata['direction_surveys_sha256'][waterfront_roads.DIRECTION_SURVEY] = waterfront_roads.DIRECTION_SURVEY_SHA256
    if sham_shui_po_local:
        metadata['sham_shui_po_local_connections'] = True
        metadata['direction_surveys_sha256'][sham_shui_po_local_roads.DIRECTION_SURVEY] = sham_shui_po_local_roads.DIRECTION_SURVEY_SHA256
        terminal = sham_shui_po_local_roads.SO_UK_TERMINAL
        metadata['asphalt_surveys_sha256'] = {sham_shui_po_local_roads.SO_UK_SURFACE_SURVEY:
                                               sham_shui_po_local_roads.SO_UK_SURFACE_SURVEY_SHA256}
        metadata['asphalt_boundaries'] = {terminal: so_uk_asphalt_boundary(data, rows[terminal], widths[terminal])}
    if ching_cheung:
        import ching_cheung_roads

        metadata['ching_cheung_westbound'] = True
        metadata['direction_surveys_sha256'][ching_cheung_roads.DIRECTION_SURVEY] = ching_cheung_roads.DIRECTION_SURVEY_SHA256
        metadata['ching_cheung_deck_ids'] = sorted(ching_cheung_roads.DECK_PROFILES)
        if fitted_deck_edges:
            edges = ching_cheung_roads.DECK_EDGE_PROFILES
            if not edges or not edges.keys() <= ching_cheung_roads.DECK_PROFILES.keys():
                raise ValueError('Each fitted edge needs a Ching Cheung raised carriageway')
            metadata['deck_edge_profiles_m'] = dict(edges)
    if so_uk_tai_po:
        import so_uk_tai_po_crossings_roads as crossings_roads

        deck_ids = crossings_roads.DECK_PROFILES.keys()
        edges = getattr(crossings_roads, 'DECK_EDGE_PROFILES', {})
        crossing_ids = set(crossings_roads.SOURCE_IDS) | set(crossings_roads.REPROFILED_IDS)
        if not deck_ids or not deck_ids <= crossing_ids or not edges.keys() <= deck_ids:
            raise ValueError('The So Uk and Tai Po fitted edges require reviewed crossing or approach decks')
        driven_ids = {member.lstrip('-') for path in getattr(crossings_roads, 'PHYSICAL_DRIVE_PATHS', ()) for member in path}
        if undriven := deck_ids - driven_ids:
            raise ValueError(f'The So Uk and Tai Po decks need signed physical drives for {sorted(undriven)}')
        metadata['so_uk_tai_po_crossings'] = True
        metadata['so_uk_tai_po_deck_ids'] = sorted(deck_ids)
        metadata['direction_surveys_sha256'][crossings_roads.DIRECTION_SURVEY] = crossings_roads.DIRECTION_SURVEY_SHA256
        context_survey = getattr(crossings_roads, 'CONTEXT_DIRECTION_SURVEY', None)
        context_sha256 = getattr(crossings_roads, 'CONTEXT_DIRECTION_SURVEY_SHA256', None)
        if (context_survey is None) != (context_sha256 is None):
            raise ValueError('The So Uk and Tai Po direction context needs a survey and its digest')
        if context_survey is not None:
            metadata['direction_surveys_sha256'][context_survey] = context_sha256
        metadata['deck_edge_profiles_m'].update(edges)
        land_deck_ids.update(deck_ids)
    if terrain_sha256 is not None:
        import kai_tak_bridge_area_roads as bridge

        if not profiles or not profiles.keys() <= found:
            raise ValueError('The expanded Kowloon edition needs reviewed raised carriageways')
        metadata.update(terrain_sha256=terrain_sha256, deck_ids=sorted(profiles), deck_profiles_m=profiles,
                        bridge_surveys_sha256={bridge.SPOT_HEIGHT_SOURCE_FILE: bridge.SPOT_HEIGHT_SOURCE_SHA256,
                                               bridge.OPEN_STRUCTURE_SOURCE_FILE: bridge.OPEN_STRUCTURE_SOURCE_SHA256})
    if grade_separation:
        if (not tunnels or not crossings or not tunnels.keys() <= found or not crossings.keys() <= profiles.keys()
                or not cover.keys() <= tunnels.keys() or tunnels.keys() & profiles.keys()):
            raise ValueError('Invalid reviewed underpass and flyover inventory')
        metadata.update(underpass_ids=sorted(tunnels), underpass_profiles_m=tunnels,
                        covered_ranges_m=cover, land_deck_crossings=crossings,
                        land_deck_ids=sorted(land_deck_ids), grade_separation_surveys_sha256=survey_digests)
    if return_connections:
        if not physical_paths or not reprofiled <= (profiles.keys() | tunnels.keys()):
            raise ValueError('Grade-separated returns need reviewed replacement profiles and physical drives')
        metadata.update(reprofiled_ids=sorted(reprofiled), physical_drive_paths=physical_paths)
        if drive_guides:
            guides = {tuple(guide['source_ids']) for guide in drive_guides}
            if (len(guides) != len(drive_guides) or not guides <= {tuple(path) for path in physical_paths}
                    or any(len(guide['points']) < 2 or any(len(point) != 3 or not all(map(math.isfinite, point))
                                                         for point in guide['points']) for guide in drive_guides)):
                raise ValueError('Each physical drive guide must follow a reviewed signed connection')
            metadata['physical_drive_guides'] = drive_guides
        if junctions:
            modeled = profiles.keys() | tunnels.keys()
            if (len({junction['name'] for junction in junctions}) != len(junctions)
                    or any(len(junction['ends']) < 3 or junction['ends'].keys() != junction['trim_m'].keys()
                           or not junction['ends'].keys() <= modeled for junction in junctions)):
                raise ValueError('Grade-separated junctions must join reviewed modeled roads')
            metadata['road_junctions'] = junctions
        if shared_tunnel_walls:
            if any(len(group) < 2 or not set(group) <= cover.keys() for group in shared_tunnel_walls):
                raise ValueError('Shared tunnel walls require reviewed covered intervals')
            metadata['shared_tunnel_walls'] = shared_tunnel_walls
    return metadata, widths


def check_survey_hashes(data, metadata):
    for key in ('bridge_surveys_sha256', 'grade_separation_surveys_sha256', 'direction_surveys_sha256'):
        for name, expected in metadata.get(key, {}).items():
            if hashlib.sha256((data / name).read_bytes()).hexdigest() != expected:
                raise ValueError(f'Kowloon road survey differs from the reviewed {name}')


def require_base(data, harbour=None):
    runtime = (data / RUNTIME).read_bytes()
    if hashlib.sha256(runtime).hexdigest() != BASE_RUNTIME_SHA256:
        raise ValueError('Kowloon area streets require the reviewed 7,852-road harbour runtime')
    if harbour is not None and len(harbour['roads']) != BASE_ROAD_COUNT:
        raise ValueError('The Kowloon area predecessor road inventory changed')


def area_package(metadata, roads, replacements=()):
    package = {'metadata': metadata, 'roads': roads}
    if 'reprofiled_ids' in metadata:
        package['reprofiled_roads'] = list(replacements)
    return package


def reprofile_base_roads(base, replacements):
    revised = {road['id']: road for road in replacements}
    originals = {road['id']: road for road in base if road['id'] in revised}
    if len(revised) != len(replacements) or originals.keys() != revised.keys():
        raise ValueError('Each grade-separated replacement must match one retained road ID')
    for ident, replacement in revised.items():
        original = originals[ident]
        if (original['name'] != replacement['name'] or original['tunnel'] or original['elevated']
                or any(math.hypot(a[0] - b[0], a[2] - b[2]) > ENDPOINT_TOLERANCE_M
                       for a, b in ((original['points'][0], replacement['points'][0]),
                                    (original['points'][-1], replacement['points'][-1])))):
            raise ValueError(f'{ident} replacement changes the retained road alignment or level type')
    return [revised.get(road['id'], road) for road in base]


def effective_area_roads(base, area):
    return reprofile_base_roads(base, area.get('reprofiled_roads', ())) + area['roads']


def read_area_roads(data):
    """Validate the independently packaged road rows for offline consumers."""
    with harbour_publication_lock(data):
        payload, document, _ = read_area_roads_locked(data)
    return payload, document


def read_area_roads_locked(data):
    """Return the verified runtime and survey from the caller's locked publication."""
    require_base(data)
    payload = (data / ROADS_NAME).read_bytes()
    document = decode(payload)
    source = decode((data / SOURCE_NAME).read_bytes())
    terrain_hash = document['metadata'].get('terrain_sha256')
    if (terrain_hash is not None) != (data / TERRAIN_NAME).is_file():
        raise ValueError('Kowloon area terrain and its road metadata must belong to the same edition')
    if terrain_hash is not None and hashlib.sha256((data / TERRAIN_NAME).read_bytes()).hexdigest() != terrain_hash:
        raise ValueError('Kowloon area roads require their reviewed terrain geometry')
    metadata, widths = specification(source['features'], terrain_hash, data=data,
                                     grade_separation='underpass_ids' in document['metadata'],
                                     return_connections='physical_drive_paths' in document['metadata'],
                                     sham_shui_po='sham_shui_po_waterfront' in document['metadata'],
                                     lung_cheung_lung_kui='lung_cheung_lung_kui' in document['metadata'],
                                     waterfront_native_directions='waterfront_native_directions' in document['metadata'],
                                     sham_shui_po_local='sham_shui_po_local_connections' in document['metadata'],
                                     ching_cheung='ching_cheung_westbound' in document['metadata'],
                                     fitted_deck_edges='deck_edge_profiles_m' in document['metadata'],
                                     so_uk_tai_po='so_uk_tai_po_crossings' in document['metadata'])
    check_survey_hashes(data, metadata)
    if source['type'] != 'FeatureCollection' or encode(source['metadata']) != encode(metadata):
        raise ValueError('The Kowloon area source metadata differs from the reviewed selection')
    revised = set(metadata.get('reprofiled_ids', ()))
    profiles = metadata.get('deck_profiles_m', {})
    underpasses = metadata.get('underpass_profiles_m', {})
    roads, replacements = [], []
    for feature in source['features']:
        road = compiled_road(feature, widths, profiles, underpasses, metadata.get('covered_ranges_m', {}),
                             edge_profiles=metadata.get('deck_edge_profiles_m'))
        (replacements if road['id'] in revised else roads).append(road)
    check_profile_joins((path for area in metadata['areas'] for path in area['connection_paths']), profiles | underpasses)
    if encode(document) != encode(area_package(metadata, roads, replacements)):
        raise ValueError('The Kowloon area road package differs from the compiled source')
    return payload, document, source


def compiled_road(feature, widths, profiles, underpasses=None, cover=None, *, edge_profiles=None):
    ident = feature['properties']['source_id']
    tunnel = bool(underpasses and ident in underpasses)
    elevated = ident in profiles
    road, line = sample_surface_road(feature, widths.get(ident, DEFAULT_WIDTH_M), profiled=tunnel or elevated)
    if not (elevated or tunnel):
        return road
    controls = underpasses[ident] if tunnel else profiles[ident]
    if (len(controls) < 2 or any(not isinstance(knot, (list, tuple)) or len(knot) not in (2, 3)
                                 or any(type(value) not in (int, float) or not math.isfinite(value) for value in knot)
                                 for knot in controls)):
        raise ValueError(f'{ident} has an invalid grade-separated profile')
    profile = [(knot[0], knot[1], knot[2] if len(knot) == 3 else 0) for knot in controls]
    direction = -1 if tunnel else 1
    if (profile[0][0] != 0 or abs(profile[-1][0] - line.length) > .02
            or max(y * direction for _, y, _ in profile) <= 0
            or any(y * direction < 0 for _, y, _ in profile)):
        raise ValueError(f'{ident} has an invalid grade-separated profile')
    profile[-1] = (line.length, *profile[-1][1:])
    if any(not valid_profile_segment(a, b) for a, b in zip(profile, profile[1:])):
        raise ValueError(f'{ident} has an excessively steep, unordered or nonmonotonic grade-separated profile')
    knots = [distance for distance, _, _ in profile]
    stops = list(knots)
    if cover and ident in cover:
        for start, end in cover[ident]:
            if not (0 <= start < end <= line.length + .02):
                raise ValueError(f'{ident} has an invalid covered distance range')
            for station in (start, min(end, line.length)):
                if all(abs(station - distance) >= .001 for distance in stops):
                    stops.append(station)
    stops += [i * 4 for i in range(1, math.ceil(line.length / 4))
              if all(abs(i * 4 - distance) >= .001 for distance in stops)]
    stops.sort()
    points = []
    for distance in stops:
        index = min(bisect_right(knots, distance), len(knots) - 1)
        start, low, start_grade = profile[index - 1]
        end, high, end_grade = profile[index]
        fraction = (distance - start) / (end - start)
        height = low + (high - low) * fraction * fraction * (3 - 2 * fraction)
        if start_grade or end_grade:
            remaining = 1 - fraction
            height += (end - start) * fraction * remaining * (remaining * start_grade - fraction * end_grade)
        x, z = line.interpolate(distance).coords[0]
        points.append([round(x, 4), round(height, 4), round(z, 4)])
    result = dict(road, elevated=elevated, tunnel=tunnel,
                  ramp=any(point[1] != points[0][1] for point in points), points=points)
    if edge_profiles and ident in edge_profiles:
        edges = edge_profiles[ident]
        check_deck_edge_profile(result, edges)
        result['deck_edge_profiles_m'] = edges
    if tunnel:
        ranges = (cover or {}).get(ident, ())
        result['covered_segments'] = [i for i, (a, b) in enumerate(zip(stops, stops[1:]))
                                      if any(start <= (a + b) / 2 <= end for start, end in ranges)]
    return result


def valid_profile_segment(start, end):
    length = end[0] - start[0]
    if length <= 0:
        return False
    rise = end[1] - start[1]
    first, last = start[2], end[2]
    if not first and not last:
        return 1.5 * abs(rise) <= MAX_PROFILE_GRADE * length

    # The Hermite derivative is quadratic in the normalized segment station.
    mean = rise / length
    if max(abs(mean), abs(first), abs(last)) > MAX_PROFILE_GRADE + GRADE_TOLERANCE:
        return False
    linear = 6 * mean - 4 * first - 2 * last
    quadratic = 3 * (first + last - 2 * mean)
    grades = [first, last]
    if quadratic:
        extremum = -linear / (2 * quadratic)
        if 0 < extremum < 1:
            grades.append(first + extremum * (linear + extremum * quadratic))
    minimum = -MAX_PROFILE_GRADE if rise < 0 else 0
    maximum = MAX_PROFILE_GRADE if rise > 0 else 0
    return all(minimum - GRADE_TOLERANCE <= grade <= maximum + GRADE_TOLERANCE for grade in grades)


def check_profile_joins(paths, profiles):
    def signed_grade(member, entering):
        profile = profiles.get(member.lstrip('-'))
        if not profile:
            return 0
        backwards = member.startswith('-')
        control = profile[0 if entering != backwards else -1]
        grade = control[2] if len(control) == 3 else 0
        return -grade if backwards else grade

    for path in paths:
        for a, b in zip(path, path[1:]):
            if abs(signed_grade(a, False) - signed_grade(b, True)) > GRADE_TOLERANCE:
                raise ValueError(f'The itinerary grades disagree at the join from {a} to {b}')


def check_deck_edge_profile(road, edges):
    ident = road['id']
    if not road['elevated'] or not isinstance(edges, dict) or not edges or not edges.keys() <= {'left', 'right'}:
        raise ValueError(f'{ident} needs a raised road and a stored left or right side for each fitted deck edge')
    points = road['points']
    length = math.fsum(math.dist(a, b) for a, b in zip(points, points[1:]))
    nominal = road['width'] / 2
    for side, controls in edges.items():
        if (not isinstance(controls, (list, tuple)) or len(controls) < 3
                or any(not isinstance(control, (list, tuple)) or len(control) != 2
                       or any(type(value) not in (int, float) or not math.isfinite(value) for value in control)
                       for control in controls)):
            raise ValueError(f'{ident} has invalid {side} deck edge controls')
        if (tuple(controls[0]) != (0, nominal) or controls[-1][1] != nominal or controls[-1][0] > length
                or min(half_width for _, half_width in controls) == nominal
                or any(not 0 < half_width <= nominal for _, half_width in controls)
                or any(end <= start for (start, _), (end, _) in zip(controls, controls[1:]))):
            raise ValueError(f'{ident} needs ordered {side} deck edge controls inside its length and nominal half width')


def centreline(road):
    return LineString([(x, z) for x, _, z in road['points']])


def check_deck_support(harbour, decks):
    coast = union_all([LineString(row) for row in harbour['kowloon_coastline']]).buffer(.31)
    for road in decks:
        width = road['width'] / 2
        ground = nearby_triangles(harbour['ground_triangles'], centreline(road).buffer(width).bounds)
        water_length = 0
        for a, b in zip(road['points'], road['points'][1:]):
            segment = LineString([(a[0], a[2]), (b[0], b[2])])
            surface = segment.buffer(width, cap_style='flat')
            floor = min(a[1], b[1])
            water_length += segment.difference(ground).length
            if surface.difference(ground).area > .05 and floor < 1.1:
                raise ValueError(f'{road["id"]} lacks a raised deck over the water')
            if surface.intersects(coast) and floor < 1.15:
                raise ValueError(f'{road["id"]} ramp would collide with the seawall')
        if water_length < 30:
            raise ValueError(f'{road["id"]} does not span the reviewed waterway')


def check_land_decks(data, harbour, roads, deck_ids, crossings):
    source = json.loads((data / 'shun-lee-lower-centrelines.geojson').read_bytes())
    lower_roads = {feature['properties']['source_id']: LineString([local(point) for point in feature['geometry']['coordinates']])
                   for feature in source['features'] if feature['properties']['ELEVATION'] == '0'}
    structures = json.loads((data / 'shun-lee-deck-structures.geojson').read_bytes())
    footprints = {f['properties']['STR_NO']: project_polygon(f['geometry']) for f in structures['features']}
    structure_by_road = {'TD_101783': 'K50', 'TD_101784': 'K50', 'TD_101781': 'K51', 'TD_101782': 'K51'}
    by_id = {road['id']: road for road in roads}
    for ident in deck_ids:
        road = by_id[ident]
        axis = centreline(road)
        pavement = axis.buffer(road['width'] / 2)
        ground = nearby_triangles(harbour['ground_triangles'], pavement.bounds)
        if pavement.difference(ground).area > .01:
            raise ValueError(f'{ident} leaves the verified ground beneath the flyover')
        if ident in crossings and not footprints[structure_by_road[ident]].buffer(.5).covers(axis):
            raise ValueError(f'{ident} leaves the surveyed Shun Lee bridge footprint')
        for lower in crossings.get(ident, ()):
            if (not axis.intersects(lower_roads[lower])
                    or min(y for _, y, _ in road['points']) - .65 < 4.55):
                raise ValueError(f'{ident} lacks sufficient separation over {lower}')


def check_austin_underpass(data, roads, opening):
    source = json.loads((data / 'austin-road-underpass-survey.geojson').read_bytes())
    polygons = {f['id']: project_polygon(f['geometry']) for f in source['features'] if f['geometry']['type'] == 'Polygon'}
    structure = polygons[77].buffer(.5)  # Highways Department structure KU16
    underground = polygons[6608].buffer(.5)  # CEDD underground roadway
    for road in roads:
        for i in road['covered_segments']:
            segment = LineString([(x, z) for x, _, z in road['points'][i:i + 2]])
            if not structure.covers(segment):
                raise ValueError(f'{road["id"]} leaves the surveyed Austin Road West structure')
            # The north outlet is tagged as a road by CEDD and runs inside the larger KU16 footprint.
            if road['source_level'] == -1 and road['id'] != 'TD_260982' and not underground.covers(segment):
                raise ValueError(f'{road["id"]} leaves the surveyed underground carriageway')
    legacy = json.loads((data / 'roads.geojson').read_bytes())
    upper = next(f for f in legacy['features'] if f['properties']['source_id'] == 'ID_031401')
    upper_axis = LineString([local(point) for point in upper['geometry']['coordinates']])
    # CEDD's separately surveyed upper roadway stays clear of the opening. The retained
    # centerline also has room for two game lanes through the previously flat approach.
    if upper_axis.buffer(3.25).intersects(opening) or polygons[7295].intersection(opening).area > .01:
        raise ValueError('The portal opening enters the retained upper Austin Road West carriageway')


def check_network(previous, added):
    endpoints = [Point(x, z) for road in added for x, _, z in (road['points'][0], road['points'][-1])]
    prior_endpoints = STRtree([Point(x, z) for road in previous if not road['tunnel'] and not road['elevated']
                               for x, y, z in (road['points'][0], road['points'][-1]) if abs(y) < .05])
    new_endpoints = STRtree(endpoints)
    reachable = {index // 2 for index, _ in zip(*prior_endpoints.query(
        endpoints, predicate='dwithin', distance=ENDPOINT_TOLERANCE_M))}
    pending = deque(reachable)
    while pending:
        current = pending.popleft()
        neighbors = {index // 2 for _, index in zip(*new_endpoints.query(
            endpoints[2 * current:2 * current + 2], predicate='dwithin', distance=ENDPOINT_TOLERANCE_M))}
        unseen = neighbors - reachable
        pending.extend(unseen)
        reachable.update(unseen)
    if len(reachable) != len(added):
        isolated = [road['id'] for index, road in enumerate(added) if index not in reachable]
        raise ValueError(f'Kowloon area roads do not join the retained street network: {isolated}')


def check_clearance(data, roads, surface_patch):
    import kai_tak_bridge_area_roads as bridge

    pavement = union_all([centreline(road).buffer(road['width'] / 2) for road in roads])
    new_surface = union_all([Polygon(triangle) for triangle in surface_patch])
    tree = STRtree(list(pavement.geoms) if pavement.geom_type == 'MultiPolygon' else [pavement])
    south_bridge = next((road for road in roads if road['id'] == 'TD_266684' and road['elevated']), None)
    checked_bridge_structure = False
    layouts = (*LEGACY_LAYOUTS, LAYOUT_NAME)
    if (data / AREA_LAYOUT_NAME).is_file():
        layouts += (AREA_LAYOUT_NAME,)
    for name in layouts:
        layout = json.loads((data / name).read_bytes())
        for part in layout.get('buildings', ()):
            footprints = part.get('underpass_supports', ()) if part.get('base_height', 0) > 4.3 else (part['rings'],)
            if south_bridge and name == 'east-kowloon-layout.json' and part['id'] == bridge.OPEN_STRUCTURE_ID:
                underside, roof = bridge.open_structure_elevations(data)
                outline = Polygon(part['rings'][0], part['rings'][1:])
                if (checked_bridge_structure or part['type'] != 'Open-sided Structure' or
                        part.get('base_height') != underside or part['height'] != roof or
                        footprints != bridge.open_structure_supports() or
                        any(not outline.covers(Polygon(rings[0], rings[1:])) for rings in footprints) or
                        underside - max(y for _, y, _ in south_bridge['points']) < 4.55):
                    raise ValueError('Kai Tak Bridge Road needs surveyed overhead clearance and open-sided supports')
                checked_bridge_structure = True
            for rings in footprints:
                footprint = Polygon(rings[0], rings[1:])
                if any(footprint.intersection(tree.geometries[index]).area > .05
                       for index in tree.query(footprint, predicate='intersects')):
                    raise ValueError(f'Area pavement enters building {part["id"]} in {name}')
    if south_bridge and not checked_bridge_structure:
        raise ValueError('Kai Tak Bridge Road needs its surveyed open-sided structure')
    recreation = json.loads((data / 'east-kowloon-open-spaces.json').read_bytes())
    for fixture in recreation['fixtures']:
        if len(tree.query(Point(fixture['position']), predicate='dwithin', distance=fixture['radius'] - .01)):
            raise ValueError(f'Area street enters a recreation fixture at {fixture["site"]}')
    added_pavement = STRtree(list(new_surface.geoms) if new_surface.geom_type == 'MultiPolygon' else [new_surface])
    for triangle in recreation['paving']:
        polygon = Polygon(triangle)
        if any(polygon.intersection(added_pavement.geometries[index]).area > .05
               for index in added_pavement.query(polygon, predicate='intersects')):
            raise ValueError('Area street enters retained public-space paving')
    for part in recreation['surfaces']:
        polygon = Polygon(part['rings'][0], part['rings'][1:])
        if any(polygon.intersection(tree.geometries[index]).area > .05
               for index in tree.query(polygon, predicate='intersects')):
            raise ValueError(f'Area street enters retained sports surface {part["source_id"]}')
    relief = shape(json.loads((data / 'wong-tai-sin-relief-footprint.geojson').read_bytes())['geometry'])
    if pavement.distance(relief) < 1:
        raise ValueError('An area street enters the surveyed hillside relief')
    return new_surface.area


def build(centerline_archive, turn_archive, data, *, check):
    with harbour_publication_lock(data):
        # A verification command reproduces the installed edition. A rebuild installs the latest vetted roads.
        installed = decode((data / ROADS_NAME).read_bytes())['metadata'] if check else {}
        ching_cheung = not check or 'ching_cheung_westbound' in installed
        fitted_deck_edges = not check or 'deck_edge_profiles_m' in installed
        so_uk_tai_po = not check or 'so_uk_tai_po_crossings' in installed
        districts = area_specifications(grade_separation=True, return_connections=True, sham_shui_po=True,
                                        lung_cheung_lung_kui=True, sham_shui_po_local=True, ching_cheung=ching_cheung,
                                        so_uk_tai_po=so_uk_tai_po)
        selected = {ident for _, district in districts
                    for ident in (*district.SOURCE_IDS, *getattr(district, 'REPROFILED_IDS', ()))}
        features = extract_td_features(centerline_archive, selected)
        source, harbour = read_harbour(data)
        require_base(data, harbour)
        infill_baseline(source, harbour)
        terrain = compile_area_terrain(data, harbour)
        metadata, widths = specification(features, '', data=data, grade_separation=True, return_connections=True, sham_shui_po=True,
                                         lung_cheung_lung_kui=True, waterfront_native_directions=True, sham_shui_po_local=True,
                                         ching_cheung=ching_cheung, fitted_deck_edges=fitted_deck_edges, so_uk_tai_po=so_uk_tai_po)
        check_survey_hashes(data, metadata)
        profiles = metadata['deck_profiles_m']
        underpasses = metadata['underpass_profiles_m']
        profiled = {feature['properties']['source_id']: compiled_road(feature, widths, profiles, underpasses,
                    metadata['covered_ranges_m'], edge_profiles=metadata.get('deck_edge_profiles_m')) for feature in features
                    if feature['properties']['source_id'] in profiles or feature['properties']['source_id'] in underpasses}
        deck_roads = {ident: profiled[ident] for ident in profiles}
        underpass_roads = {ident: profiled[ident] for ident in underpasses}
        replacement_ids = set(metadata['reprofiled_ids'])
        replacements = [profiled[feature['properties']['source_id']] for feature in features
                        if feature['properties']['source_id'] in replacement_ids]
        additions = [feature for feature in features if feature['properties']['source_id'] not in replacement_ids]
        replacement_features = {feature['properties']['source_id']: feature for feature in features
                                if feature['properties']['source_id'] in replacement_ids}
        source = dict(source, features=[replacement_features.get(feature['properties']['source_id'], feature)
                                       for feature in source['features']])
        base_ground = harbour['ground_triangles']
        harbour = dict(harbour, roads=reprofile_base_roads(harbour['roads'], replacements),
                       ground_triangles=base_ground + terrain['ground_triangles'])
        land_decks = set(metadata['land_deck_ids'])
        ching_cheung_decks = metadata.get('ching_cheung_deck_ids', ())
        crossing_decks = metadata.get('so_uk_tai_po_deck_ids', ())
        check_deck_support(harbour, (road for ident, road in deck_roads.items() if ident not in land_decks))
        check_land_decks(data, harbour, deck_roads.values(), land_decks.difference(ching_cheung_decks, crossing_decks),
                         metadata['land_deck_crossings'])
        paths = [path for area in metadata['areas'] for path in area['connection_paths']]
        check_profile_joins(paths, profiles | underpasses)
        # Check multi-section turn restrictions spanning a Stonecutters fork or its subsequent merge.
        all_features = source['features'] + additions
        reversed_ids = (lung_cheung_lung_kui_roads.reversed_digitization(data, all_features)
                        | waterfront_roads.waterfront_reversed_digitization(data, all_features)
                        | sham_shui_po_local_roads.reversed_digitization(data, all_features))
        if ching_cheung:
            import ching_cheung_roads

            reversed_ids.update(ching_cheung_roads.reversed_digitization(data, all_features))
        if so_uk_tai_po:
            import so_uk_tai_po_crossings_roads as crossings_roads

            reversed_ids.update(crossings_roads.reversed_digitization(data, all_features))
        check_stonecutters_route(harbour['routes'], {r['id']: r for r in harbour['roads']},
                                 {f['properties']['source_id']: f for f in source['features']},
                                 metadata['stonecutters_route'], reversed_ids)
        checks_from_start = waterfront_roads.stonecutters_itineraries(metadata['stonecutters_route'])
        _, expanded = assemble_corridor(
            source, harbour, additions, EDITION_KEY, {'carriageway_widths_m': widths, 'routes': []}, turn_archive,
            turn_label='ANTILA_KOWLOON_AREA_TURNS_OK', connecting_paths=paths + checks_from_start, deck_roads=deck_roads,
            underpass_roads=underpass_roads, reversed_digitization=reversed_ids,
        )
        roads = expanded['roads'][BASE_ROAD_COUNT:]
        if ching_cheung:
            ching_cheung_roads.check_deck_support(data, expanded, [deck_roads[ident] for ident in ching_cheung_decks])
        if so_uk_tai_po:
            crossings_roads.check_deck_support(data, expanded, [deck_roads[ident] for ident in crossing_decks])
        # The crossings also reach the retained network through their reprofiling approaches.
        crossing_approaches = [road for road in replacements if road['id'] in crossing_decks]
        check_network(harbour['roads'], roads + crossing_approaches)
        area = check_clearance(data, roads + replacements,
                               expanded['surface_triangles'][len(harbour['surface_triangles']):])
        cut_underpass_ramps(terrain, dict(harbour, roads=expanded['roads'], ground_triangles=base_ground),
                            underpass_roads.values())
        check_austin_underpass(data, underpass_roads.values(), shape(terrain['underpass_cut']))
        terrain_payload = encode(terrain)
        metadata['terrain_sha256'] = hashlib.sha256(terrain_payload.encode()).hexdigest()
        outputs = ((data / TERRAIN_NAME, terrain_payload),
                   (data / SOURCE_NAME, encode({'type': 'FeatureCollection', 'metadata': metadata, 'features': features})),
                   (data / ROADS_NAME, encode(area_package(metadata, roads, replacements))))
        pending = [(path, body) for path, body in outputs if not path.is_file() or path.read_bytes() != body.encode()]
        if pending and check:
            raise ValueError('The published Kowloon area package differs from the reviewed archives')
        if pending:
            publish_harbour(pending)
    for group in metadata['areas']:
        group_roads = set(group['source_ids'])
        distance = sum(centreline(road).length for road in roads if road['id'] in group_roads)
        print(f'{group["name"]}: {len(group_roads)} new sections, {distance / 1000:.2f} km')
    print(f'ANTILA_KOWLOON_AREA_TERRAIN_OK: {terrain["metadata"]["added_ground_m2"]:,.0f} m² of inland ground')
    print(f'ANTILA_KOWLOON_AREA_DATA_OK: {len(roads)} sections, {len(paths)} signed connections, {area:,.0f} m² added pavement')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('centerline', type=Path, help='Reviewed Transport Department CENTERLINE.kmz')
    parser.add_argument('--turn-archive', required=True, type=Path, help='Reviewed Transport Department TURN.kmz')
    parser.add_argument('--data', type=Path, default=DATA)
    parser.add_argument('--check', action='store_true', help='Replay the published package without writing')
    args = parser.parse_args()
    build(args.centerline, args.turn_archive, args.data, check=args.check)
