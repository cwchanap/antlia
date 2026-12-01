"""Compile the inland Kwun Tong terrain without changing the surveyed shore."""
import gzip
import hashlib
import json

from shapely import constrained_delaunay_triangles, get_parts, union_all
from shapely.geometry import LineString, Polygon, box

from government_map_sources import (
    CEDD_COASTLINE_FEATURE_SHA256, KWUN_TONG_BOUNDARY_FEATURE_SHA256, cedd_mainland_feature, kwun_tong_boundary_feature,
)
from import_shoreline import project_polygon

TOWN_KEY = 'kwun_tong_town_centre'
LAND_KEY = 'kwun_tong_town_land'
LAND_BOUNDS = (4900, -2350, 5670, -1825)
GROUND_SOURCE = 'kwun-tong-town-ground-source'
GROUND_ARCHIVE_SHA256 = '7fc47fb72c81ebc7c69ad87e7fc4a46f5cb0e78a7e49902a0d85660fda2c88c3'
GROUND_MANIFEST_SHA256 = '8b36abb959277cfbb659611a941983b94a861b78ae001f2638bd336c0623f6e9'
MAINLAND_MARGIN_M = 100
AREA_TOLERANCE_M2 = .01


def ground_survey(data_path):
    archive = (data_path / f'{GROUND_SOURCE}.json.gz').read_bytes()
    manifest = (data_path / f'{GROUND_SOURCE}.manifest.json').read_bytes()
    if (hashlib.sha256(archive).hexdigest() != GROUND_ARCHIVE_SHA256
            or hashlib.sha256(manifest).hexdigest() != GROUND_MANIFEST_SHA256):
        raise ValueError('The bundled Kwun Tong ground survey differs from the reviewed CEDD archive')
    return json.loads(gzip.decompress(archive))


def surveyed_water(data_path):
    return project_polygon(ground_survey(data_path)['sea_fill_feature']['geometry'])


def faces(geometry):
    triangles = constrained_delaunay_triangles(geometry).geoms
    if abs(sum(triangle.area for triangle in triangles) - geometry.area) > AREA_TOLERANCE_M2:
        raise ValueError('Kwun Tong terrain triangulation does not cover its polygon')
    return [[list(point) for point in triangle.exterior.coords[:3]] for triangle in triangles]


def clip_water(rows, land):
    kept = []
    removed = []
    replacements = []
    inundated = []
    for index, points in enumerate(rows):
        triangle = Polygon(points)
        overlap = triangle.intersection(land)
        if overlap.area:
            removed.append([index, points])
            inundated.append(overlap)
            replacements.extend(faces(triangle.difference(land)))
        else:
            kept.append(points)
    if land.difference(union_all(inundated)).area > AREA_TOLERANCE_M2:
        raise ValueError('The new Kwun Tong ground is outside the existing water frame')
    return kept + replacements, removed


def extend_boundary(rows, land, seam):
    kept = []
    removed = []
    replacements = [land.boundary.difference(seam)]
    cut_length = 0
    for index, points in enumerate(rows):
        wall = LineString(points)
        cut = wall.intersection(seam).length
        if cut:
            removed.append([index, points])
            cut_length += cut
            replacements.append(wall.difference(seam))
        else:
            kept.append(points)
    if abs(cut_length - seam.length) > .001:
        raise ValueError('The surveyed Kwun Tong extension must join the former artificial wall')
    return kept + [[list(point) for point in line.coords] for item in replacements for line in get_parts(item)
                   if line.geom_type == 'LineString' and line.length > 0], removed


def expand_terrain(harbour, data_path):
    from import_kwun_tong import nearby_triangles

    west, north, east, south = LAND_BOUNDS
    land = box(*LAND_BOUNDS)
    seam = LineString([(west, north), (west, south)])
    shoreline = json.loads((data_path / 'east-kowloon-shoreline.geojson').read_bytes())
    mainland_feature = cedd_mainland_feature(shoreline['kai_tak_coast_sources']['reclamation'])
    mainland = project_polygon(mainland_feature['geometry'])
    district_source = json.loads((data_path / 'kwun-tong-district-boundary.geojson').read_bytes())
    district = project_polygon(kwun_tong_boundary_feature(district_source)['geometry'])
    coastline = union_all([LineString(row) for row in harbour['kowloon_coastline']])
    official_water = surveyed_water(data_path)
    if (not district.covers(land) or not mainland.buffer(-MAINLAND_MARGIN_M).covers(land)
            or land.distance(coastline) < MAINLAND_MARGIN_M or land.distance(official_water) < MAINLAND_MARGIN_M):
        raise ValueError('The Kwun Tong extension leaves the reviewed inland survey envelope')

    ground = nearby_triangles(harbour['ground_triangles'], land.bounds)
    if (ground.intersection(land).area > AREA_TOLERANCE_M2
            or ground.boundary.intersection(seam).length < seam.length - .001):
        raise ValueError('The Kwun Tong extension must join the retained ground without overlapping it')
    water, water_removed = clip_water(harbour['water_triangles'], land)
    boundary, walls_removed = extend_boundary(harbour['kowloon_boundary'], land, seam)
    bounds = list(harbour['bounds'])
    bounds[2] = east + 80
    fields = {
        'bounds': bounds,
        'ground_triangles': harbour['ground_triangles'] + faces(land),
        'water_triangles': water,
        'kowloon_boundary': boundary,
        LAND_KEY: {'type': 'Polygon', 'coordinates': [[list(point) for point in land.exterior.coords]]},
    }
    provenance = {
        'land_bounds_m': list(LAND_BOUNDS),
        'added_ground_m2': land.area,
        'former_inland_boundary_removed_m': seam.length,
        'mainland_feature_sha256': CEDD_COASTLINE_FEATURE_SHA256,
        'district_feature_sha256': KWUN_TONG_BOUNDARY_FEATURE_SHA256,
        'prior_bounds': harbour['bounds'],
        'prior_ground_count': len(harbour['ground_triangles']),
        'prior_water_count': len(harbour['water_triangles']),
        'prior_wall_count': len(harbour['kowloon_boundary']),
        'prior_water_rows': water_removed,
        'prior_wall_rows': walls_removed,
    }
    return fields, provenance


def restore_rows(rows, previous_count, removed):
    """Restore the affected previous rows before verifying the prior edition hash."""
    previous = rows[:previous_count - len(removed)]
    last_index = -1
    for index, points in removed:
        if type(index) is not int or not last_index < index <= len(previous):
            raise ValueError('Invalid retained Kwun Tong terrain row index')
        previous.insert(index, points)
        last_index = index
    if len(previous) != previous_count:
        raise ValueError('The retained Kwun Tong terrain row count changed')
    return previous


def restore_terrain(harbour, provenance):
    previous = dict(harbour)
    del previous[LAND_KEY]
    previous.update(bounds=provenance['prior_bounds'],
                    ground_triangles=harbour['ground_triangles'][:provenance['prior_ground_count']],
                    water_triangles=restore_rows(harbour['water_triangles'], provenance['prior_water_count'], provenance['prior_water_rows']),
                    kowloon_boundary=restore_rows(harbour['kowloon_boundary'], provenance['prior_wall_count'], provenance['prior_wall_rows']))
    return previous
