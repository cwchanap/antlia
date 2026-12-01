"""Fit the surveyed Shun Lee mainland and open Austin Road West's approach cuts."""
import hashlib
import json

from shapely import get_parts, union_all
from shapely.geometry import LineString, Polygon, box, mapping

from government_map_sources import (
    CEDD_COASTLINE_FEATURE_SHA256, KWUN_TONG_BOUNDARY_FEATURE_SHA256, cedd_mainland_feature, kwun_tong_boundary_feature,
)
from import_kwun_tong import HARBOUR, nearby_triangles, payload_sha256
from import_kwun_tong_town_terrain import clip_water, extend_boundary, faces, surveyed_water
from import_shoreline import project_polygon

TERRAIN_NAME = 'kowloon-area-terrain.json'
LAND_WINDOW = (4900, -4320, 5910, -2730)
UNDERPASS_CEILING_Y = -.6


def compile_area_terrain(data, harbour):
    shoreline = json.loads((data / 'east-kowloon-shoreline.geojson').read_bytes())
    mainland = project_polygon(cedd_mainland_feature(shoreline['kai_tak_coast_sources']['reclamation'])['geometry'])
    district = project_polygon(kwun_tong_boundary_feature(json.loads((data / 'kwun-tong-district-boundary.geojson').read_bytes()))['geometry'])
    window = box(*LAND_WINDOW)
    old_ground = nearby_triangles(harbour['ground_triangles'], window.bounds)
    land = district.intersection(window).difference(old_ground)
    if (land.geom_type != 'Polygon' or land.is_empty or not mainland.buffer(-100).covers(land)
            or land.distance(surveyed_water(data)) < 100):
        raise ValueError('Shun Lee must extend the surveyed inland mainland inside Kwun Tong')
    walls = union_all([LineString(row) for row in harbour['kowloon_boundary']])
    seam = walls.intersection(land.boundary)
    if seam.length < 500 or land.boundary.intersection(old_ground.boundary).length - seam.length > .01:
        raise ValueError('The Shun Lee extension must remove the adjoining artificial map wall')
    boundary, removed_wall = extend_boundary(harbour['kowloon_boundary'], land, seam)

    town = json.loads((data / 'kwun-tong-town-backdrop.json').read_bytes())
    omitted = set(town['removed_water_indices'])
    render_water = [row for i, row in enumerate(harbour['water_triangles']) if i not in omitted]
    render_water += town['replacement_water_triangles']
    water_cover = land.intersection(nearby_triangles(render_water, land.bounds))
    clipped_water, removed_water = clip_water(render_water, water_cover)
    water_replacements = clipped_water[len(render_water) - len(removed_water):]
    bounds = [*harbour['bounds']]
    bounds[2] = LAND_WINDOW[2] + 80
    return {
        'metadata': {
            'base_harbour_sha256': hashlib.sha256((data / HARBOUR).read_bytes()).hexdigest(),
            'mainland_feature_sha256': CEDD_COASTLINE_FEATURE_SHA256,
            'district_feature_sha256': KWUN_TONG_BOUNDARY_FEATURE_SHA256,
            'land_window_m': LAND_WINDOW,
            'added_ground_m2': land.area,
            'former_render_water_m2': water_cover.area,
            'former_boundary_removed_m': seam.length,
            'render_water_sha256': payload_sha256(render_water),
        },
        'bounds': bounds,
        'land': mapping(land),
        'ground_triangles': faces(land),
        'boundary': boundary,
        'removed_boundary_rows': [index for index, _ in removed_wall],
        'removed_render_water_indices': [index for index, _ in removed_water],
        'render_water_replacements': water_replacements,
    }


def cut_underpass_ramps(terrain, harbour, underpasses):
    """Open the ground above the depressed approaches while keeping the road above the tunnel."""
    openings = []
    for road in underpasses:
        covered = set(road['covered_segments'])
        run = []
        for i, (a, b) in enumerate(zip(road['points'], road['points'][1:])):
            if i in covered:
                if max(a[1], b[1]) > UNDERPASS_CEILING_Y - 5.1:
                    raise ValueError(f'{road["id"]} has insufficient height beneath the covered underpass')
            elif min(a[1], b[1]) < 0:
                if not run:
                    run.append((a[0], a[2]))
                run.append((b[0], b[2]))
                continue
            if run:
                openings.append(LineString(run).buffer(road['width'] / 2 + .12, cap_style='flat', join_style='mitre'))
                run = []
        if run:
            openings.append(LineString(run).buffer(road['width'] / 2 + .12, cap_style='flat', join_style='mitre'))

    cut = union_all(openings)
    if cut.is_empty:
        raise ValueError('The underpass must have an open approach')
    land = nearby_triangles(harbour['ground_triangles'], cut.bounds)
    if cut.difference(land).area > .01:
        raise ValueError('The underpass opening leaves the playable mainland')
    indices, replacements = [], []
    removed_area = 0
    for i, triangle in enumerate(harbour['ground_triangles']):
        poly = Polygon(triangle)
        overlap = poly.intersection(cut).area
        if overlap > 0:
            indices.append(i)
            replacements.extend(faces(poly.difference(cut)))
            removed_area += overlap
    if abs(removed_area - cut.area) > .01:
        raise ValueError('The underpass openings do not remove the intended ground area')
    preserved_above = [LineString([(x, z) for x, _, z in road['points']]) for road in harbour['roads']
                        if not road['tunnel'] and not road['elevated']]
    if any(line.intersects(cut) for line in preserved_above):
        raise ValueError('The underpass opening crosses a retained surface road')
    terrain.update(underpass_cut=mapping(cut), removed_ground_indices=indices, ground_replacements=replacements,
                   underpass_ceiling_y=UNDERPASS_CEILING_Y)
    terrain['metadata']['underpass_cut_m2'] = cut.area
