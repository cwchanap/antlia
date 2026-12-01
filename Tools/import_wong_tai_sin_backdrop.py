"""Compile a visual backdrop over charted dry land beyond the playable north edge."""
import argparse
import hashlib
import json
from pathlib import Path
from tempfile import NamedTemporaryFile

from shapely import constrained_delaunay_triangles, union_all
from shapely.geometry import Polygon, box
from shapely.geometry.polygon import orient

from government_map_sources import CEDD_COASTLINE_SOURCE, cedd_mainland_feature, feature_digest
from import_map import ROOT
from import_shoreline import project_polygon

WINDOW = (2200, -7950, 5880, -6400)
COAST_ARCHIVE = 'east-kowloon-shoreline.geojson'
BACKDROP_PATH = 'wong-tai-sin-north-backdrop.json'


def compile_backdrop(data_dir):
    map_data = json.loads((data_dir / 'cross-harbour.json').read_bytes())
    if 'wong_tai_sin_connections' not in map_data['metadata']:
        raise ValueError('The north backdrop requires the Wong Tai Sin connections edition')
    archive = json.loads((data_dir / COAST_ARCHIVE).read_bytes())
    feature = cedd_mainland_feature(archive['kai_tak_coast_sources']['reclamation'])
    survey = project_polygon(feature['geometry'])
    window = box(*WINDOW)
    water_triangles = map_data['water_triangles']
    water = union_all([polygon.intersection(window) for triangle in water_triangles
                       if (polygon := Polygon(triangle)).intersects(window)])
    dry_land = survey.intersection(water)
    ground = union_all([polygon.intersection(window) for triangle in map_data['ground_triangles']
                        if (polygon := Polygon(triangle)).intersects(window)])
    if dry_land.is_empty or not dry_land.is_valid or dry_land.intersection(ground).area > .01:
        raise ValueError('The surveyed backdrop must remain outside playable ground')
    faces = constrained_delaunay_triangles(dry_land).geoms
    if abs(sum(face.area for face in faces) - dry_land.area) > .01:
        raise ValueError('Backdrop triangles do not cover the reviewed dry land')
    return {
        'metadata': {
            'source': CEDD_COASTLINE_SOURCE,
            'mainland_feature_sha256': feature_digest(feature),
            'water_triangles_sha256': hashlib.sha256(
                json.dumps(water_triangles, separators=(',', ':')).encode()).hexdigest(),
            'bounds': WINDOW,
            'area_m2': round(dry_land.area, 3),
        },
        'triangles': [list(orient(face, sign=-1).exterior.coords)[:3] for face in faces],
    }


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--data', type=Path, default=ROOT / 'Data')
    parser.add_argument('--output', type=Path)
    args = parser.parse_args()
    output = args.output or args.data / BACKDROP_PATH
    backdrop = compile_backdrop(args.data)
    pending = NamedTemporaryFile(dir=output.parent, delete=False)
    stage = Path(pending.name)
    try:
        with pending:
            pending.write(json.dumps(backdrop, separators=(',', ':'), allow_nan=False).encode())
        stage.replace(output)
    finally:
        stage.unlink(missing_ok=True)
    print('ANTILA_WONG_TAI_SIN_NORTH_BACKDROP_OK:', len(backdrop['triangles']), 'triangles', backdrop['metadata'])
