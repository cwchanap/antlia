"""Verify the reviewed Kowloon area buildings against their survey and clearance inputs."""
import argparse
import math
from pathlib import Path

from shapely import union_all
from shapely.geometry import LineString, Point, Polygon, box

from export_runtime_harbour import harbour_publication_lock
from import_buildings import (
    PARK, building_road_clearance, infill_building_boundary, local_geometry, read_infill_harbour_locked,
)
from kowloon_infill_building_inputs import (
    AREA_MODEL_NAME, AREA_SOURCE_SHA256, OPEN_SIDED_TYPE, read_area_ground, read_reviewed_layout, source_receipt,
)
from split_building_chunks import layout_cells, read_glb, source_pairs


def verify(root, *, layout_only=False):
    with harbour_publication_lock(root / 'Data'):
        _verify_locked(root, layout_only=layout_only)


def _verify_locked(root, *, layout_only):
    from import_kowloon_area import effective_area_roads, read_area_roads_locked

    data = root / 'Data'
    layout = read_reviewed_layout(data, area=True)
    _, harbour = read_infill_harbour_locked(data)
    _, area, _ = read_area_roads_locked(data)
    _, extra_ground = read_area_ground(data, area['metadata'])
    harbour = dict(harbour, roads=effective_area_roads(harbour['roads'], area),
                   ground_triangles=harbour['ground_triangles'] + extra_ground)
    sources = {}
    open_sided = set()
    windows = []
    for name in AREA_SOURCE_SHA256:
        archive, receipt = source_receipt((data / name).read_bytes(), name, AREA_SOURCE_SHA256)
        windows.append(box(*receipt['local_bounds_m']))
        for feature in archive['features']:
            props = feature['properties']
            ident = props['OBJECTID']
            if props['BuildingBlockType'] == OPEN_SIDED_TYPE:
                open_sided.add(ident)
            polygon = local_geometry(feature['geometry'])
            if ident in sources and not polygon.equals(sources[ident]):
                raise ValueError(f'Conflicting survey footprints for building {ident}')
            sources[ident] = polygon
    study = union_all(windows)
    buildable, _ = infill_building_boundary(data, study, harbour, area=True)
    buildable = buildable.difference(PARK)
    road_study = study.buffer(30)
    clearance = []
    area_ids = {road['id'] for road in area['roads']}
    for road in harbour['roads']:
        if road['tunnel'] and not road.get('ramp'):
            continue
        centerline = LineString((x, z) for x, _, z in road['points'])
        if centerline.intersects(road_study):
            width = building_road_clearance(road, area_road=road['id'] in area_ids)
            clearance.append(centerline.buffer(width, quad_segs=2, join_style='mitre'))
    road_reserve = union_all(clearance)

    parts = layout['buildings']
    if layout['metadata'].get('unmodeled_open_sided_source_ids') != sorted(open_sided):
        raise ValueError('Kowloon area layout must account for surveyed open-sided structures')
    footprints = []
    for part in parts:
        ident = part['id']
        polygon = Polygon(part['rings'][0], part['rings'][1:])
        roof = union_all([Polygon(piece) for piece in part['roof']])
        if (ident not in sources or ident in open_sided or not polygon.is_valid or not polygon.contains(Point(part['center']))
                or not math.isfinite(part['height']) or part['height'] <= 0
                or polygon.difference(sources[ident]).area >= .1
                or polygon.difference(buildable).area >= .1 or polygon.intersection(road_reserve).area >= .1
                or polygon.symmetric_difference(roof).area >= .01):
            raise ValueError(f'Invalid surveyed footprint, clearance or roof for Kowloon area building {ident}')
        footprints.append(polygon)
    if sum(polygon.area for polygon in footprints) - union_all(footprints).area >= .1:
        raise ValueError('Kowloon area building footprints overlap')
    for patch in layout['pavement_patches']:
        polygon = Polygon(patch['polygon'])
        if not polygon.is_valid or not polygon.contains(Point(patch['center'])) or polygon.difference(buildable).area >= .1:
            raise ValueError('Invalid or unsupported Kowloon area pavement patch')

    cells = layout_cells(parts)
    if not layout_only:
        source = root / 'Assets/Models' / AREA_MODEL_NAME
        blend = root / 'Art' / source.with_suffix('.blend').name
        if any(not 0 < asset.stat().st_size < 100 * 1024 * 1024 for asset in (source, blend)):
            raise ValueError('Kowloon area building source assets must fit below 100 MiB')
        document, _ = read_glb(source.read_bytes())
        visual, collision = source_pairs(document, source)
        if set(visual) != cells or set(collision) != cells:
            raise ValueError('Kowloon area building source chunks disagree with the layout')
    print(f'ANTILA_KOWLOON_AREA_BUILDINGS_OK: {len(parts)} parts, {len(cells)} cells, '
          f'{len(layout["pavement_patches"])} pavement patches, {len(sources)} official source features')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--root', type=Path, default=Path(__file__).resolve().parents[1])
    parser.add_argument('--layout-only', action='store_true', help='Verify the layout before Blender export')
    args = parser.parse_args()
    verify(args.root.resolve(), layout_only=args.layout_only)
