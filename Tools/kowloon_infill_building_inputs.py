"""Provenance checks for separately streamed Kowloon building cohorts."""
import hashlib
import json


LAYOUT_NAME = 'kowloon-infill-layout.json'
MODEL_NAME = 'kowloon-infill-buildings.glb'
AREA_LAYOUT_NAME = 'kowloon-area-layout.json'
AREA_MODEL_NAME = 'kowloon-area-buildings.glb'
AREA_ROADS_NAME = 'kowloon-area-roads.json'
AREA_TERRAIN_NAME = 'kowloon-area-terrain.json'
SOURCE_SHA256 = {
    'kowloon-bay-buildings-source.geojson': '38c8606631d773dd9e7c88df9e0c4c0a7ed6f98855af1fc102e6a8a7830a16dd',
    'upper-kwun-tong-buildings-source.geojson': 'a554414df15ae1adce070d63de002669f604700a872c470702e8f2600de9c1ea',
}
LEGACY_LAYOUTS = (
    'building-layout.json', 'island-building-layout.json', 'kowloon-north-layout.json',
    'west-kowloon-layout.json', 'lai-chi-kok-layout.json', 'kwai-chung-layout.json',
    'tsuen-wan-layout.json', 'west-coast-layout.json', 'east-kowloon-layout.json',
    'kwun-tong-layout.json', 'kwun-tong-town-layout.json',
)
RECREATION_LAYOUTS = ('mong-kok-open-spaces.json', 'east-kowloon-open-spaces.json')
RECREATION_FIELDS = ('surfaces', 'play_areas', 'gardens', 'paving', 'fixtures')
RELIEF_PATH = 'wong-tai-sin-relief-footprint.geojson'
REGIONAL_HEIGHT_SOURCES = (
    'buildings.geojson', 'kowloon-north-buildings.geojson', 'west-kowloon-buildings.geojson',
    'lai-chi-kok-buildings.geojson', 'kwai-chung-buildings.geojson', 'tsuen-wan-buildings.geojson',
    'west-coast-buildings.geojson', 'east-kowloon-buildings.geojson',
)
KWUN_TONG_HEIGHT_SOURCES = ('kwun-tong-buildings-source.geojson', 'kwun-tong-town-buildings-source.geojson')
BODY_FIELDS = ('buildings', 'pavement_patches')
REVIEWED_BODY_SHA256 = '17d4c42fa75ebde5735a414461609e9315c0766b220519163815077731afc8d1'
AREA_SOURCE_SHA256 = {
    'kai-tak-east-buildings-source.geojson': 'ab15131ec4ef8dbafc8e17fb3ced271b865e13ac11b67d30fabdef8fd3a922a4',
    'kai-tak-runway-laboratory-buildings-source.geojson': 'd995c64c447e6be1aa1b525adf34f0e4254f693b43aa0171e85ed0b2ceb4a1c8',
    'kwun-tong-area-buildings-source.geojson': '889e90534352e6714f511b33447775f2121183ef9e5a5ab289d749b5bf686358',
    'kwun-tong-grounded-buildings-source.geojson': 'cdbd497c45420bb319147c4e32f20c6e05dc65446fb84e6645c259d184e626ce',
    'shun-estates-buildings-source.geojson': '3e0c59e21a7a6de472f223b5652f2517d43d17e4b2e2e30abc6cd8dcc737f938',
    'stonecutters-waterfront-buildings-source.geojson': 'a62df2351aeb75525d64ff934d0600b002aad49b7d9ef09d84e563aa870b0453',
}
AREA_BODY_SHA256 = 'c9d497e4b6918c11c15593b94598f50ea9b4617a35c2d23f6ef7a483136d1dc9'
AREA_GRADE_SEPARATED_BODY_SHA256 = '99d55111e1c16c0208ce6051510b8e200ed1911fe1ed4ccf8a333c15e184628b'
AREA_RETURN_CONNECTIONS_BODY_SHA256 = '1f02bf9d9885b4b3504ffa986314252d8cd65733b6c672d5707c674c70238578'
AREA_SHAM_SHUI_PO_BODY_SHA256 = 'a266254bc5819181c5f28629b8fc04d59ca0223bd8383c1d6a8a2e8c649d9dd4'
# Adding the local links rotates the first vertex of three otherwise identical paving rings.
AREA_SHAM_SHUI_PO_LOCAL_BODY_SHA256 = 'bf42c3340708d1b8ffd3bfa9d1a31ff937c99f7a0dbffadac89f1da168f05c63'
OPEN_SIDED_TYPE = 'Open-sided Structure'


def digest(payload):
    return hashlib.sha256(payload).hexdigest()


def projected_digest(value, fields):
    payload = json.dumps({field: value[field] for field in fields}, ensure_ascii=False,
                         separators=(',', ':'), sort_keys=True, allow_nan=False).encode()
    return digest(payload)


def source_receipt(payload, name, source_hashes=SOURCE_SHA256):
    if digest(payload) != source_hashes[name]:
        raise ValueError(f'The official Kowloon building archive differs for {name}')
    document = json.loads(payload)
    metadata = document['metadata']
    return document, {'sha256': source_hashes[name], 'local_bounds_m': metadata['local_bounds_m'],
                      'retrieved_utc': metadata['retrieved_utc'], 'features': len(document['features'])}


def require_reviewed_body(layout, *, area_metadata=None):
    label = 'Kowloon infill'
    expected = REVIEWED_BODY_SHA256
    if area_metadata is not None:
        label = 'Kowloon area'
        if area_metadata.get('sham_shui_po_local_connections') is True:
            expected = AREA_SHAM_SHUI_PO_LOCAL_BODY_SHA256
        elif area_metadata.get('sham_shui_po_waterfront') is True:
            expected = AREA_SHAM_SHUI_PO_BODY_SHA256
        elif 'reprofiled_ids' in area_metadata:
            expected = AREA_RETURN_CONNECTIONS_BODY_SHA256
        elif 'underpass_ids' in area_metadata:
            expected = AREA_GRADE_SEPARATED_BODY_SHA256
        else:
            expected = AREA_BODY_SHA256
    actual = projected_digest(layout, BODY_FIELDS)
    if actual != expected:
        raise ValueError(f'{label} building geometry differs from the reviewed release (SHA-256 {actual})')


def area_buildings_enabled(payload):
    enabled = json.loads(payload)['metadata'].get('building_layout')
    if type(enabled) is not bool:
        raise ValueError('The Kowloon area edition needs a boolean building_layout marker')
    return enabled


def read_area_ground(data, metadata):
    if 'terrain_sha256' not in metadata:
        return None, []
    payload = (data / AREA_TERRAIN_NAME).read_bytes()
    checksum = digest(payload)
    if checksum != metadata['terrain_sha256']:
        raise ValueError('Kowloon area terrain differs from the reviewed road edition')
    triangles = json.loads(payload)['ground_triangles']
    if not isinstance(triangles, list) or not triangles:
        raise ValueError('The Kowloon area terrain has no buildable ground triangles')
    return checksum, triangles


def read_reviewed_layout(data, *, area=False):
    layout = json.loads((data / (AREA_LAYOUT_NAME if area else LAYOUT_NAME)).read_bytes())
    verify_reviewed_layout(data, layout, area=area)
    return layout


def verify_reviewed_layout(data, layout, *, area=False):
    label = 'Kowloon area' if area else 'Kowloon infill'
    area_metadata = None
    if area:
        road_payload = (data / AREA_ROADS_NAME).read_bytes()
        area_metadata = json.loads(road_payload)['metadata']
    require_reviewed_body(layout, area_metadata=area_metadata)
    metadata = layout['metadata']
    if metadata.get('recreation_clearance_fields') != list(RECREATION_FIELDS):
        raise ValueError(f'Recompile the {label} layout with the reviewed recreation clearance fields')
    source_hashes = AREA_SOURCE_SHA256 if area else SOURCE_SHA256
    receipts = {name: source_receipt((data / name).read_bytes(), name, source_hashes)[1] for name in source_hashes}
    if metadata.get('source_archives') != receipts:
        raise ValueError(f'Recompile the {label} layout from the complete reviewed Lands Department source set')

    clearance = metadata['clearance_inputs_sha256']
    clearance_names = (*LEGACY_LAYOUTS, *RECREATION_LAYOUTS, RELIEF_PATH, 'cross-harbour.json', 'nathan-road.json')
    if area:
        if not area_buildings_enabled(road_payload):
            raise ValueError('The installed Kowloon area edition has no reviewed building cohort')
        terrain_checksum, _ = read_area_ground(data, area_metadata)
        if terrain_checksum is not None:
            clearance_names += (AREA_TERRAIN_NAME,)
        clearance_names += (LAYOUT_NAME, AREA_ROADS_NAME)
    if clearance.keys() != set(clearance_names):
        raise ValueError(f'{label} layout does not identify its complete clearance inputs')
    for name in clearance_names:
        if name == AREA_TERRAIN_NAME:
            actual = terrain_checksum
        else:
            payload = road_payload if name == AREA_ROADS_NAME else (data / name).read_bytes()
            actual = (projected_digest(json.loads(payload), RECREATION_FIELDS)
                      if name in RECREATION_LAYOUTS else digest(payload))
        if actual != clearance[name]:
            raise ValueError(f'Recompile the {label} layout after changing {name}')

    height_sources = metadata['base_sources_sha256']
    height_names = {f'Data/{name}' for name in (*REGIONAL_HEIGHT_SOURCES, *KWUN_TONG_HEIGHT_SOURCES, *SOURCE_SHA256)}
    if area:
        height_names.update(f'Data/{name}' for name in AREA_SOURCE_SHA256)
    if height_sources.keys() != height_names:
        raise ValueError(f'{label} layout does not identify its complete roof-height sources')
    for name, expected in height_sources.items():
        if digest((data / name.removeprefix('Data/')).read_bytes()) != expected:
            raise ValueError(f'Recompile the {label} layout after changing {name}')
