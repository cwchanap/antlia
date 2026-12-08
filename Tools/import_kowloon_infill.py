"""Replay reviewed at-grade Kowloon infill against the Kwun Tong Town Centre release."""
import argparse
from pathlib import Path

from check_wong_tai_sin_district import TURN_SHA256
from export_runtime_harbour import harbour_publication_lock
from import_kwun_tong import (
    DATA, DEFAULT_WIDTH_M, assemble_corridor, encode, extract_td_features, payload_sha256,
    read_harbour, replay_harbour, routes_inventory,
)
from import_tunnel import WONG_TAI_SIN_CENTERLINE_SHA256

EDITION_KEY = 'kowloon_infill'
BASE_ROAD_COUNT = 7718
BASE_ROUTE_COUNT = 22
BASE_SURFACE_COUNT = 299813
# Published Kwun Tong Town Centre release, f234b9d.
BASE_SOURCE_SHA256 = '25ed1c6005da024362422b6e3b264a3a4aee33d244ace097c14229bf55930e92'
BASE_HARBOUR_SHA256 = 'e7219cfabd6ecb25757b708be7e5b80130b6ca6fe183ddbbb894db27dbce6251'
SOURCE_FEATURES_SHA256 = 'cc3447c205cd13cd38e2d3b5561d3ae4f89293827b30f11e80b5b86a92f97740'
COMPILED_APPEND_SHA256 = '5ba95add8e7a00094f6f9fb09ad64823a03ee43f134bfa6f13c2a5f1f67a807b'


def reviewed_specification():
    import kowloon_bay_roads
    import kwun_tong_north_roads
    import tsz_wan_shan_roads
    import west_kowloon_gap_roads

    districts = (west_kowloon_gap_roads, tsz_wan_shan_roads, kowloon_bay_roads, kwun_tong_north_roads)
    selected = [ident for district in districts for ident in district.SOURCE_IDS]
    widths = {ident: width for district in districts for ident, width in district.WIDTHS.items()}
    if len(selected) != len(set(selected)) or not widths.keys() <= set(selected):
        raise ValueError('Kowloon infill has duplicate source sections or widths outside its inventory')
    itineraries = [itinerary for district in districts for itinerary in district.ITINERARIES]
    if len(itineraries) != len(districts) or len({name for name, _ in itineraries}) != len(districts):
        raise ValueError('Each reviewed Kowloon infill area needs one distinct itinerary')
    return set(selected), widths, itineraries


def edition_marker(features):
    selected, widths, itineraries = reviewed_specification()
    ids = [feature['properties']['source_id'] for feature in features]
    if len(ids) != len(selected) or set(ids) != selected or payload_sha256(features) != SOURCE_FEATURES_SHA256:
        raise ValueError('The Kowloon infill source rows differ from the reviewed inventory')
    return {
        'previous_road_count': BASE_ROAD_COUNT,
        'previous_route_count': BASE_ROUTE_COUNT,
        'previous_surface_triangle_count': BASE_SURFACE_COUNT,
        'source_ids': ids,
        'source_features_sha256': SOURCE_FEATURES_SHA256,
        'centerline_archive_sha256': WONG_TAI_SIN_CENTERLINE_SHA256,
        'turn_archive_sha256': TURN_SHA256,
        'default_carriageway_width_m': DEFAULT_WIDTH_M,
        'carriageway_widths_m': widths,
        'routes': routes_inventory(itineraries),
    }


def require_predecessor(source, harbour):
    if payload_sha256(source) != BASE_SOURCE_SHA256 or payload_sha256(harbour) != BASE_HARBOUR_SHA256:
        raise ValueError('Kowloon infill requires the unchanged Kwun Tong Town Centre release')


def verify_compiled_append(harbour):
    added = (harbour['roads'][BASE_ROAD_COUNT:], harbour['routes'][BASE_ROUTE_COUNT:],
             harbour['surface_triangles'][BASE_SURFACE_COUNT:])
    if payload_sha256(added) != COMPILED_APPEND_SHA256:
        raise ValueError('The compiled Kowloon infill roads, drives or carriageways differ from the reviewed release')


def infill_baseline(source, harbour):
    """Verify the infill marker and recover the exact prior edition for earlier audits."""
    source_metadata = dict(source['metadata'])
    map_metadata = dict(harbour['metadata'])
    if EDITION_KEY not in source_metadata and EDITION_KEY not in map_metadata:
        if (len(source['features']) > BASE_ROAD_COUNT or len(harbour['roads']) > BASE_ROAD_COUNT or
                len(harbour['routes']) > BASE_ROUTE_COUNT or len(harbour['surface_triangles']) > BASE_SURFACE_COUNT):
            raise ValueError('The expanded harbour map is missing its Kowloon infill edition marker')
        return source, harbour

    marker = edition_marker(source['features'][BASE_ROAD_COUNT:])
    if (encode(source_metadata.pop(EDITION_KEY, None)) != encode(marker) or
            encode(map_metadata.pop(EDITION_KEY, None)) != encode(marker)):
        raise ValueError('The Kowloon infill source and map markers disagree with the reviewed selection')
    verify_compiled_append(harbour)

    earlier_source = dict(source, metadata=source_metadata, features=source['features'][:BASE_ROAD_COUNT])
    earlier_map = dict(harbour, metadata=map_metadata, roads=harbour['roads'][:BASE_ROAD_COUNT],
                       routes=harbour['routes'][:BASE_ROUTE_COUNT],
                       surface_triangles=harbour['surface_triangles'][:BASE_SURFACE_COUNT])
    require_predecessor(earlier_source, earlier_map)
    return earlier_source, earlier_map


def assemble(source, harbour, features, turns):
    from kowloon_bay_roads import RETURN_SOURCE_IDS
    from tsz_wan_shan_roads import CONNECTION_SOURCE_IDS

    marker = edition_marker(features)
    new_source, new_map = assemble_corridor(source, harbour, features, EDITION_KEY, marker, turns,
                                            turn_label='ANTILA_KOWLOON_INFILL_TURN_SOURCE_OK',
                                            connecting_paths=(RETURN_SOURCE_IDS, CONNECTION_SOURCE_IDS))
    verify_compiled_append(new_map)
    return new_source, new_map


def build(centerline, turns, data_path=DATA, *, check=False):
    from import_northwest_drive_routes import ROUTES_NAME, compile_routes

    selected, _, _ = reviewed_specification()
    features = extract_td_features(centerline, selected)
    if check:
        with harbour_publication_lock(data_path):
            source, harbour = read_harbour(data_path)
            earlier_source, earlier_map = infill_baseline(source, harbour)
            if earlier_map is harbour:
                raise ValueError('The Kowloon infill is missing from the harbour map')
            verified_source, verified_map = assemble(earlier_source, earlier_map, features, turns)
            if encode(source) != encode(verified_source) or encode(harbour) != encode(verified_map):
                raise ValueError('The installed Kowloon infill differs from the official replay')
            correction = data_path / ROUTES_NAME
            if not correction.is_file() or correction.read_bytes() != compile_routes(harbour, centerline, turns, data_path).encode():
                raise ValueError('The installed northwest drive itineraries differ from the official replay')
    else:
        harbour = replay_harbour(data_path, EDITION_KEY, BASE_ROAD_COUNT, infill_baseline, require_predecessor,
                                 lambda source, previous: assemble(source, previous, features, turns),
                                 additional_outputs=lambda compiled: [
                                     (ROUTES_NAME, compile_routes(compiled, centerline, turns, data_path))])

    print(f'ANTILA_KOWLOON_INFILL_DATA_OK: {len(harbour["roads"]) - BASE_ROAD_COUNT:,} added road sections; '
          f'{len(harbour["routes"]) - BASE_ROUTE_COUNT} added drives')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('centerline', type=Path, help='Reviewed Transport Department CENTERLINE.kmz')
    parser.add_argument('--turn-archive', required=True, type=Path, help='Reviewed Transport Department TURN.kmz')
    parser.add_argument('--data', type=Path, default=DATA, help='Directory containing the harbour triplet')
    parser.add_argument('--check', action='store_true', help='Verify the installed edition against the official archives')
    args = parser.parse_args()
    build(args.centerline, args.turn_archive, args.data, check=args.check)
