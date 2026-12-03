"""Compile a Sha Tin terrain grid from Lands Department iB1000 survey controls."""
import argparse
from collections import Counter
import gzip
import hashlib
from io import BytesIO
import json
from pathlib import Path
from tempfile import NamedTemporaryFile

import numpy as np
from pyproj import Transformer
from scipy.interpolate import LinearNDInterpolator
from scipy.spatial import cKDTree

from import_map import ORIGIN, ROOT, local


ORIGIN_XZ = (-1600, -10208)
STEP_M = 32
COLUMNS = 236
ROWS = 164
NORTH_CONTEXT_ROWS = 33
CONTROL_CELL_M = 8
CONTROL_MARGIN_M = 256
SOURCE_CRS = 'EPSG:2326'
SOURCE_DATUM = 'HKPD'
BASEMAP = 'https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer'
SOURCE_LAYERS = {'393': ('CNS', 'CIS'), '382': ('SHG',)}
RAW_SURVEY_SHA256 = {
    'control-receipts.json': '2d4597710c264f9729b496c6bac012af051168e2dfdb58a18c7fb0a975760c86',
    '382-native-features.json.gz': 'fb50a45179c2803b8b5e1e045748baaaed57ddbabf22c87fbdbe78ac0fe87cb9',
    '393-native-features.json.gz': 'f0f6865d6ad8571c0abf29174216ebb69b2853378e1f74cb5f81f70e3be09032',
}
SURVEY_NAME = 'sha-tin-terrain-survey.json.gz'
SURVEY_SHA256 = 'e92993f430079209b9150761511e5695769ef4b771fb1c43cfc670e33a2db8f9'
SURVEY_ROW_FIELDS = ('easting_offset_mm', 'northing_offset_mm', 'height_hkpd_mm', 'source_objectid')
NATIVE_REFERENCE = (833900, 822050, 0, 0)
UNITS_PER_METRE = (1000, 1000, 1000, 1)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def encode(value):
    return json.dumps(value, ensure_ascii=False, separators=(',', ':'), allow_nan=False).encode()


def read_pinned_raw(directory, name):
    payload = (directory / name).read_bytes()
    if digest(payload) != RAW_SURVEY_SHA256[name]:
        raise ValueError(f'The official terrain input {name} differs from the reviewed download')
    return payload


def read_raw_survey(directory):
    receipts = json.loads(read_pinned_raw(directory, 'control-receipts.json'))
    if receipts['native_crs'] != SOURCE_CRS or receipts['vertical_datum'] != SOURCE_DATUM:
        raise ValueError('The survey must supply native Hong Kong Grid coordinates and HKPD heights')
    groups = {}
    provenance = {}
    for layer, kinds in SOURCE_LAYERS.items():
        receipt = receipts['layers'][layer]
        name = f'{layer}-native-features.json.gz'
        payload = read_pinned_raw(directory, name)
        endpoint = f'{BASEMAP}/{layer}/query'
        if (receipt['archive'] != name or receipt['sha256'] != digest(payload)
                or not receipt['id_query']['url'].startswith(endpoint + '?')
                or any(not page['url'].startswith(endpoint + '?') for page in receipt['pages'])):
            raise ValueError(f'Invalid CEDD layer {layer} survey receipt')
        features = json.loads(gzip.decompress(payload))
        ids = [row['attributes']['OBJECTID'] for row in features]
        if len(ids) != receipt['feature_count'] or ids != sorted(set(ids)):
            raise ValueError(f'Incomplete or duplicate CEDD layer {layer} survey')
        rows = [row for row in features if row['attributes']['FEATURETYPE'] in kinds
                and (layer != '382' or row['attributes']['SPOTHEIGHTSTATUS'] == 'E')]
        if not rows:
            raise ValueError(f'No ground elevation controls in CEDD layer {layer}')
        groups[layer] = rows
        provenance[layer] = {
            'url': endpoint, 'archive': name, 'sha256': digest(payload), 'survey_features': len(ids),
            'ground_features': dict(sorted(Counter(row['attributes']['FEATURETYPE'] for row in rows).items())),
            'id_response_sha256': receipt['id_query']['response_sha256'],
        }
    return groups, provenance, receipts


def surveyed_coordinates(contours, spots):
    paths = []
    for row in contours:
        height = row['attributes']['CONTOURHEIGHT']
        ident = row['attributes']['OBJECTID']
        for path in row['geometry']['paths']:
            points = np.array(path)[:, :2]
            paths.append(np.column_stack((points, np.tile((height, ident), (len(points), 1)))))
    ground_spots = [(row['geometry']['x'], row['geometry']['y'], row['attributes']['HEIGHTVALUE'],
                     row['attributes']['OBJECTID']) for row in spots]
    return np.concatenate(paths), np.array(ground_spots)


def world_coordinates(native):
    east, north, height = native[:, :3].T
    longitude, latitude = Transformer.from_crs(SOURCE_CRS, 'EPSG:4326', always_xy=True).transform(east, north)
    x, z = local((longitude, latitude))
    return np.column_stack((x, z, height))


def grid_coordinates(north_rows=0):
    x = ORIGIN_XZ[0] + np.arange(COLUMNS) * STEP_M
    z = ORIGIN_XZ[1] + np.arange(-north_rows, ROWS) * STEP_M
    return np.column_stack([axis.ravel() for axis in np.meshgrid(x, z)])


def select_observed_controls(contours, spots):
    """Keep one actual survey vertex per cell, with a ground spot preferred to a contour."""
    native = np.concatenate((contours, spots))
    spot = np.arange(len(native)) >= len(contours)
    points = world_coordinates(native)
    if not np.isfinite(points).all() or np.any((points[:, 2] < -20) | (points[:, 2] > 1000)):
        raise ValueError('Invalid horizontal coordinates or ground elevations in the terrain survey')
    grid = grid_coordinates(NORTH_CONTEXT_ROWS)
    near = ((points[:, :2] >= grid[0] - CONTROL_MARGIN_M) & (points[:, :2] <= grid[-1] + CONTROL_MARGIN_M)).all(axis=1)
    native, spot, xz = native[near], spot[near], points[near, :2]
    cell = np.floor(xz / CONTROL_CELL_M)
    distance = np.sum((xz - (cell + .5) * CONTROL_CELL_M) ** 2, axis=1)
    order = np.lexsort((distance, ~spot, cell[:, 0], cell[:, 1]))
    sorted_cells = cell[order]
    selected = order[np.r_[True, np.any(sorted_cells[1:] != sorted_cells[:-1], axis=1)]]
    data = np.rint((native[selected] - NATIVE_REFERENCE) * UNITS_PER_METRE).astype(np.int32)
    return {'393': data[~spot[selected]].tolist(), '382': data[spot[selected]].tolist()}


def prepare_controls(directory):
    groups, provenance, receipts = read_raw_survey(directory)
    records = select_observed_controls(*surveyed_coordinates(groups['393'], groups['382']))
    document = {'version': 1, 'native_reference_m': NATIVE_REFERENCE[:2], 'fields': SURVEY_ROW_FIELDS,
                'records_by_layer': records, 'source_receipts': receipts, 'sources': provenance}
    buffer = BytesIO()
    with gzip.GzipFile(fileobj=buffer, mode='wb', compresslevel=7, mtime=0) as stream:
        stream.write(encode(document))
    return buffer.getvalue()


def build(survey):
    payload = survey.read_bytes()
    if digest(payload) != SURVEY_SHA256:
        raise ValueError('The compact Sha Tin survey differs from the reviewed government controls')
    document = json.loads(gzip.decompress(payload))
    if (document['version'] != 1 or document['native_reference_m'] != list(NATIVE_REFERENCE[:2])
            or document['fields'] != list(SURVEY_ROW_FIELDS)):
        raise ValueError('Unsupported Sha Tin terrain survey control format')
    records = document['records_by_layer']
    native = np.concatenate([np.array(records[layer]) for layer in SOURCE_LAYERS])
    controls = world_coordinates(native / UNITS_PER_METRE + NATIVE_REFERENCE)
    points = grid_coordinates(NORTH_CONTEXT_ROWS)
    altitude = LinearNDInterpolator(controls[:, :2], controls[:, 2])(points)
    if not np.isfinite(altitude).all():
        raise ValueError(f'Terrain controls leave {np.count_nonzero(~np.isfinite(altitude))} grid nodes outside their hull')
    distance, _ = cKDTree(controls[:, :2]).query(points)
    altitude = np.round(altitude, 2)
    context_count = NORTH_CONTEXT_ROWS * COLUMNS
    north_altitude, altitude = altitude[:context_count], altitude[context_count:]
    if altitude.max() - altitude.min() < 250:
        raise ValueError('The source does not reproduce the mountain ridge relief')
    return {
        'metadata': {
            'version': 1, 'provider': 'Lands Department, Hong Kong SAR Government, via CEDD Basemap',
            'terms': 'https://portal.csdi.gov.hk/csdi-webpage/doc/TNC', 'source_crs': SOURCE_CRS,
            'vertical_datum': SOURCE_DATUM, 'native_query_extent': document['source_receipts']['native_extent'],
            'world_origin_wgs84': ORIGIN, 'sources': document['sources'], 'survey_archive_sha256': digest(payload),
            'method': 'Linear TIN through certain contour vertices and surveyed ground spot heights',
            'control_cell_m': CONTROL_CELL_M, 'interpolation_controls': len(controls),
            'maximum_nearest_control_distance_m': round(float(distance.max()), 2),
            'height_range_m_hkpd': [float(altitude.min()), float(altitude.max())],
            'north_context_bounds_m': [ORIGIN_XZ[0], ORIGIN_XZ[1] - NORTH_CONTEXT_ROWS * STEP_M,
                                       ORIGIN_XZ[0] + (COLUMNS - 1) * STEP_M, ORIGIN_XZ[1]],
        },
        'origin': ORIGIN_XZ, 'step': STEP_M, 'columns': COLUMNS, 'rows': ROWS,
        'heights': altitude.tolist(),
        'north_context': {'rows': NORTH_CONTEXT_ROWS, 'heights': north_altitude.tolist()},
    }


def write_output(path, payload):
    stream = NamedTemporaryFile(dir=path.parent, prefix=path.name + '.', suffix='.part', delete=False)
    staged = Path(stream.name)
    try:
        with stream:
            stream.write(payload)
        staged.replace(path)
    finally:
        staged.unlink(missing_ok=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--survey', type=Path, default=ROOT / 'Data' / SURVEY_NAME)
    parser.add_argument('--prepare-survey', type=Path, metavar='DIRECTORY',
                        help='Build the compact survey from the reviewed CEDD layer archives and receipts')
    parser.add_argument('--output', type=Path, default=ROOT / 'Data/sha-tin-terrain.json')
    parser.add_argument('--check', action='store_true', help='Require exact agreement with the existing output')
    args = parser.parse_args()
    if args.prepare_survey is not None:
        if args.check:
            parser.error('--prepare-survey writes inputs and cannot be combined with --check')
        payload = prepare_controls(args.prepare_survey)
        if digest(payload) != SURVEY_SHA256:
            raise ValueError('The prepared terrain controls differ from the reviewed compact survey')
        write_output(args.survey, payload)
    document = build(args.survey)
    payload = encode(document)
    if args.check:
        if args.output.read_bytes() != payload:
            raise ValueError('Published Sha Tin terrain differs from the reviewed survey replay')
    else:
        write_output(args.output, payload)
    print(f"ANTILA_SHA_TIN_TERRAIN_OK: {COLUMNS}×{ROWS} at {STEP_M} m, {NORTH_CONTEXT_ROWS} northern context rows; "
          f"{document['metadata']['height_range_m_hkpd']} mHKPD; {digest(payload)}")


if __name__ == '__main__':
    main()
