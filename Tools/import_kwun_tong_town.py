"""Append the official Kwun Tong town-centre drive and reviewed dry-land support."""
import argparse
from pathlib import Path

from import_kwun_tong import (
    DATA, DEFAULT_WIDTH_M, assemble_corridor, official_features, payload_sha256, replay_harbour,
    routes_inventory, verify_source_rows,
)
from import_kwun_tong_town_terrain import LAND_KEY, TOWN_KEY, expand_terrain, restore_terrain
from import_tunnel import WONG_TAI_SIN_CENTERLINE_SHA256
from kwun_tong_town_roads import ITINERARIES, SOURCE_FEATURES_SHA256, SOURCE_IDS, WIDTHS

BASE_ROAD_COUNT = 7692
BASE_ROUTE_COUNT = 21
BASE_SURFACE_COUNT = 298398
# Reviewed Kwun Tong corridor release, including the signed Ngau Tau Kok return.
BASE_SOURCE_SHA256 = 'e3b68162b730b18496dd21bfda6add2fbba833e1e4ca5eb85b96274859ac9107'
BASE_HARBOUR_SHA256 = 'cdeab64106848e0ce5a2f9a9bcdb79f6f92ce3af80ed43beeab8f0a128459e9d'


def edition_marker():
    from check_wong_tai_sin_district import TURN_SHA256

    return {
        'previous_road_count': BASE_ROAD_COUNT,
        'previous_route_count': BASE_ROUTE_COUNT,
        'previous_surface_triangle_count': BASE_SURFACE_COUNT,
        'source_ids': list(SOURCE_IDS),
        'source_features_sha256': SOURCE_FEATURES_SHA256,
        'centerline_archive_sha256': WONG_TAI_SIN_CENTERLINE_SHA256,
        'turn_archive_sha256': TURN_SHA256,
        'default_carriageway_width_m': DEFAULT_WIDTH_M,
        'carriageway_widths_m': WIDTHS,
        'routes': routes_inventory(ITINERARIES),
    }


def require_predecessor(source, harbour):
    if payload_sha256(source) != BASE_SOURCE_SHA256 or payload_sha256(harbour) != BASE_HARBOUR_SHA256:
        raise ValueError('Kwun Tong town centre requires the unchanged 7,692-road, 21-drive corridor release')


def town_baseline(source, harbour):
    """Recover the exact first Kwun Tong edition for earlier district checks and rebuilds."""
    from import_kowloon_infill import infill_baseline

    source, harbour = infill_baseline(source, harbour)
    source_metadata = dict(source['metadata'])
    map_metadata = dict(harbour['metadata'])
    if TOWN_KEY not in source_metadata and TOWN_KEY not in map_metadata and LAND_KEY not in harbour:
        return source, harbour
    marker = map_metadata.pop(TOWN_KEY, None)
    if not isinstance(marker, dict) or marker != source_metadata.pop(TOWN_KEY, None) or LAND_KEY not in harbour:
        raise ValueError('Kwun Tong town-centre source and map markers disagree')
    terrain = marker.get('terrain')
    if not isinstance(terrain, dict) or {key: value for key, value in marker.items() if key != 'terrain'} != edition_marker():
        raise ValueError('Invalid reviewed Kwun Tong town-centre edition marker')
    verify_source_rows(source['features'][BASE_ROAD_COUNT:], SOURCE_FEATURES_SHA256)
    if [road['id'] for road in harbour['roads'][BASE_ROAD_COUNT:]] != list(SOURCE_IDS):
        raise ValueError('The compiled Kwun Tong town-centre roads differ from the reviewed inventory')
    routes = harbour['routes'][BASE_ROUTE_COUNT:]
    if [{key: route[key] for key in ('name', 'source_ids')} for route in routes] != routes_inventory(ITINERARIES):
        raise ValueError('The Kwun Tong town-centre drive differs from the reviewed signed itinerary')
    earlier_source = dict(source, metadata=source_metadata, features=source['features'][:BASE_ROAD_COUNT])
    earlier_map = restore_terrain(harbour, terrain)
    earlier_map.update(metadata=map_metadata, roads=harbour['roads'][:BASE_ROAD_COUNT],
                       routes=harbour['routes'][:BASE_ROUTE_COUNT], surface_triangles=harbour['surface_triangles'][:BASE_SURFACE_COUNT])
    require_predecessor(earlier_source, earlier_map)
    return earlier_source, earlier_map


def assemble(source, harbour, features, data_path, turns=None):
    terrain_fields, provenance = expand_terrain(harbour, data_path)
    terrain_map = dict(harbour, **terrain_fields)
    marker = dict(edition_marker(), terrain=provenance)
    return assemble_corridor(source, terrain_map, features, TOWN_KEY, marker, turns)


def build(centerline, turns, data_path=DATA):
    def regenerate(source, harbour):
        features = official_features(centerline, SOURCE_IDS, SOURCE_FEATURES_SHA256)
        return assemble(source, harbour, features, data_path, turns)

    new_map = replay_harbour(data_path, TOWN_KEY, BASE_ROAD_COUNT, town_baseline, require_predecessor, regenerate)
    print(f'ANTILA_KWUN_TONG_TOWN_DATA_OK: {len(new_map["roads"]):,} road sections, {len(new_map["routes"])} drives')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('centerline', type=Path, help='Reviewed Transport Department CENTERLINE.kmz')
    parser.add_argument('--turn-archive', type=Path, required=True, help='Reviewed Transport Department TURN.kmz')
    parser.add_argument('--data', type=Path, default=DATA, help='Directory containing the harbour triplet and shoreline surveys')
    args = parser.parse_args()
    build(args.centerline, args.turn_archive, args.data)
