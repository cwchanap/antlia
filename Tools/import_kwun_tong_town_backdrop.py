"""Compile surveyed dry land beyond the playable Kwun Tong town-centre boundary."""
import argparse
import hashlib
import json
from pathlib import Path
from tempfile import NamedTemporaryFile

from pyproj import Transformer
from shapely import union_all
from shapely.geometry import Polygon, box, shape
from shapely.geometry.polygon import orient

from government_map_sources import CEDD_COASTLINE_SOURCE, cedd_mainland_feature, feature_digest
from import_kwun_tong import nearby_triangles
from import_kwun_tong_town_terrain import (
    AREA_TOLERANCE_M2, GROUND_ARCHIVE_SHA256, LAND_KEY, TOWN_KEY, clip_water, faces, ground_survey,
)
from import_map import ROOT, local
from import_shoreline import project_polygon

DATA = ROOT / 'Data'
BACKDROP_PATH = 'kwun-tong-town-backdrop.json'
# Cover the near inland view beyond all three revised walls, up to the existing east water frame.
WINDOW = (4900, -2700, 5880, -1450)
SOUTHEAST_SEAWALL_ID = 189674


def encode(data):
    return json.dumps(data, separators=(',', ':'), allow_nan=False).encode()


def surveyed_dry_land(mainland, survey):
    sea = project_polygon(survey['sea_fill_feature']['geometry'])
    seawall, = [row for row in survey['native_hydrography_features']
                if row['attributes']['OBJECTID'] == SOUTHEAST_SEAWALL_ID and row['attributes']['CARTOHYDROLINETYPE'] == 'SW']
    path, = seawall['geometry']['paths']
    to_wgs84 = Transformer.from_crs(2326, 4326, always_xy=True)
    points = [local(to_wgs84.transform(*point[:2])) for point in path]
    east, west = points[0][0], points[-1][0]
    west_frame, _, east_frame, south_edge = WINDOW
    # Keep the southeastern apron on the landward side of the surveyed seawall and within its endpoints.
    southeast = Polygon([*points, (west, south_edge), (east, south_edge)])
    if not west_frame < west < east <= east_frame or not southeast.is_valid:
        raise ValueError('The surveyed southeastern seawall does not meet the reviewed backdrop frame')
    southwest = mainland.intersection(box(west_frame, south_edge, west, sea.bounds[3]))
    return union_all([mainland.intersection(box(*WINDOW)), southwest, southeast]).difference(sea)


def compile_backdrop(data_dir):
    harbour = json.loads((data_dir / 'cross-harbour.json').read_bytes())
    if TOWN_KEY not in harbour['metadata'] or LAND_KEY not in harbour:
        raise ValueError('The visual backdrop requires the Kwun Tong town-centre edition')
    shoreline = json.loads((data_dir / 'east-kowloon-shoreline.geojson').read_bytes())
    feature = cedd_mainland_feature(shoreline['kai_tak_coast_sources']['reclamation'])
    mainland = project_polygon(feature['geometry'])
    water = harbour['water_triangles']
    ground = harbour['ground_triangles']
    mainland_scope = surveyed_dry_land(mainland, ground_survey(data_dir))
    bounds = mainland_scope.bounds
    dry_land = nearby_triangles(water, bounds).intersection(mainland_scope)
    if (dry_land.is_empty or not dry_land.is_valid
            or dry_land.intersection(nearby_triangles(ground, bounds)).area > AREA_TOLERANCE_M2
            or dry_land.intersection(shape(harbour[LAND_KEY])).area > AREA_TOLERANCE_M2):
        raise ValueError('The surveyed backdrop must stay outside the playable ground')

    remaining_water, removed_water = clip_water(water, dry_land)
    kept_count = len(water) - len(removed_water)
    geometry = {
        'triangles': [list(orient(Polygon(face), sign=-1).exterior.coords)[:3] for face in faces(dry_land)],
        'removed_water_indices': [index for index, _ in removed_water],
        'replacement_water_triangles': remaining_water[kept_count:],
    }
    return {
        'metadata': {
            'source': CEDD_COASTLINE_SOURCE,
            'mainland_feature_sha256': feature_digest(feature),
            'sea_fill_archive_sha256': GROUND_ARCHIVE_SHA256,
            'southeast_seawall_objectid': SOUTHEAST_SEAWALL_ID,
            'water_triangles_sha256': hashlib.sha256(encode(water)).hexdigest(),
            'ground_triangles_sha256': hashlib.sha256(encode(ground)).hexdigest(),
            'render_geometry_sha256': hashlib.sha256(encode(geometry)).hexdigest(),
            'bounds_m': bounds,
            'area_m2': round(dry_land.area, 3),
        },
        **geometry,
    }


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--data', type=Path, default=DATA)
    parser.add_argument('--output', type=Path)
    parser.add_argument('--check', action='store_true', help='Compare the compiled backdrop without writing')
    args = parser.parse_args()
    output = args.output or args.data / BACKDROP_PATH
    backdrop = compile_backdrop(args.data)
    payload = encode(backdrop)
    if args.check:
        if not output.is_file() or output.read_bytes() != payload:
            raise ValueError('The Kwun Tong town backdrop differs from the reviewed dry-land geometry')
    else:
        pending = NamedTemporaryFile(dir=output.parent, delete=False)
        stage = Path(pending.name)
        try:
            with pending:
                pending.write(payload)
            stage.replace(output)
        finally:
            stage.unlink(missing_ok=True)
    print(f'ANTILA_KWUN_TONG_TOWN_BACKDROP_OK: {len(backdrop["triangles"])} triangles over '
          f'{backdrop["metadata"]["area_m2"]:,.3f} m² of surveyed inland terrain')
