"""Authenticate the government features used to compile the eastern district map."""

import hashlib
import json
import re


HAD_PROVIDER = 'Home Affairs Department, HKSAR Government'
HAD_BOUNDARY_SOURCE = 'https://www.had.gov.hk/psi/hong-kong-administrative-boundaries/hksar_18_district_boundary.json'
WONG_TAI_SIN_BOUNDARY_FEATURE_SHA256 = 'e5ff8d87faeb82ca6a03c7a0fd8288ee4a2ff5fafb2557ca0daceb86f138309c'

CEDD_PROVIDER = 'Civil Engineering and Development Department, HKSAR Government'
CEDD_COASTLINE_SOURCE = ('https://portal.csdi.gov.hk/csdi-webpage/file-api?'
                         'dataset_id=cedd_rcd_1636520962284_7237&format=geojson&layer_name=Coastline')
CEDD_COASTLINE_FEATURE_SHA256 = '7cf801cace96e957576d9afa7fe5adfffc4504fea34d75aab8d7900925ea8519'


def feature_digest(feature):
    payload = json.dumps(feature, sort_keys=True, ensure_ascii=False, separators=(',', ':'), allow_nan=False)
    return hashlib.sha256(payload.encode('utf-8')).hexdigest()


def wong_tai_sin_boundary_feature(boundary):
    features = boundary.get('features', ())
    metadata = boundary.get('metadata', {})
    if (boundary.get('type') != 'FeatureCollection' or len(features) != 1 or
            metadata.get('provider') != HAD_PROVIDER or metadata.get('source') != HAD_BOUNDARY_SOURCE or
            metadata.get('source_crs') != 'EPSG:4326' or
            metadata.get('feature_sha256') != WONG_TAI_SIN_BOUNDARY_FEATURE_SHA256 or
            feature_digest(features[0]) != WONG_TAI_SIN_BOUNDARY_FEATURE_SHA256):
        raise ValueError('Invalid official Wong Tai Sin District boundary provenance')
    return features[0]


def cedd_mainland_feature(collection):
    features = collection.get('features', ())
    metadata = collection.get('metadata', {})
    response_digest = metadata.get('response_sha256')
    # A download records its response bytes separately from the reviewed selected feature.
    if (collection.get('type') != 'FeatureCollection' or len(features) != 1 or
            metadata.get('provider') != CEDD_PROVIDER or metadata.get('source') != CEDD_COASTLINE_SOURCE or
            not isinstance(response_digest, str) or re.fullmatch('[0-9a-f]{64}', response_digest) is None or
            feature_digest(features[0]) != CEDD_COASTLINE_FEATURE_SHA256):
        raise ValueError('Invalid reviewed CEDD mainland source provenance')
    return features[0]
