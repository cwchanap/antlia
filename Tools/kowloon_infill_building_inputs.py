"""Shared provenance checks for the reviewed Kowloon infill building package."""
import hashlib
import json


LAYOUT_NAME = 'kowloon-infill-layout.json'
MODEL_NAME = 'kowloon-infill-buildings.glb'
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


def digest(payload):
    return hashlib.sha256(payload).hexdigest()


def projected_digest(value, fields):
    payload = json.dumps({field: value[field] for field in fields}, ensure_ascii=False,
                         separators=(',', ':'), sort_keys=True, allow_nan=False).encode()
    return digest(payload)


def source_receipt(payload, name):
    if digest(payload) != SOURCE_SHA256[name]:
        raise ValueError(f'The official Kowloon infill building archive differs for {name}')
    document = json.loads(payload)
    metadata = document['metadata']
    return document, {'sha256': SOURCE_SHA256[name], 'local_bounds_m': metadata['local_bounds_m'],
                      'retrieved_utc': metadata['retrieved_utc'], 'features': len(document['features'])}


def require_reviewed_body(layout):
    if projected_digest(layout, BODY_FIELDS) != REVIEWED_BODY_SHA256:
        raise ValueError('Kowloon infill building geometry differs from the reviewed release')


def read_reviewed_layout(root):
    data = root / 'Data'
    layout = json.loads((data / LAYOUT_NAME).read_bytes())
    require_reviewed_body(layout)
    metadata = layout['metadata']
    if metadata.get('recreation_clearance_fields') != list(RECREATION_FIELDS):
        raise ValueError('Recompile the Kowloon infill layout with the reviewed recreation clearance fields')
    receipts = {name: source_receipt((data / name).read_bytes(), name)[1] for name in SOURCE_SHA256}
    if metadata.get('source_archives') != receipts:
        raise ValueError('Recompile the Kowloon infill layout from both reviewed Lands Department archives')

    clearance = metadata['clearance_inputs_sha256']
    clearance_names = (*LEGACY_LAYOUTS, *RECREATION_LAYOUTS, RELIEF_PATH, 'cross-harbour.json', 'nathan-road.json')
    if clearance.keys() != set(clearance_names):
        raise ValueError('Kowloon infill layout does not identify its complete clearance inputs')
    for name in clearance_names:
        payload = (data / name).read_bytes()
        actual = (projected_digest(json.loads(payload), RECREATION_FIELDS)
                  if name in RECREATION_LAYOUTS else digest(payload))
        if actual != clearance[name]:
            raise ValueError(f'Recompile the Kowloon infill layout after changing {name}')

    height_sources = metadata['base_sources_sha256']
    height_names = {f'Data/{name}' for name in (*REGIONAL_HEIGHT_SOURCES, *KWUN_TONG_HEIGHT_SOURCES, *SOURCE_SHA256)}
    if height_sources.keys() != height_names:
        raise ValueError('Kowloon infill layout does not identify its complete roof-height sources')
    for name, expected in height_sources.items():
        if digest((root / name).read_bytes()) != expected:
            raise ValueError(f'Recompile the Kowloon infill layout after changing {name}')
    return layout
