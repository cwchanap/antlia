"""Verify the Kwun Tong town-centre drive, retained terrain and surveyed dry-land addition."""
import argparse
from pathlib import Path

from export_runtime_harbour import harbour_publication_lock
from import_kowloon_infill import infill_baseline
from import_kwun_tong import DATA, encode, read_harbour
from import_kwun_tong_town import BASE_ROAD_COUNT, assemble, town_baseline
from import_kwun_tong_town_terrain import TOWN_KEY


def check(data_path=DATA, turn_archive=None):
    with harbour_publication_lock(data_path):
        source, harbour = read_harbour(data_path)
    source, harbour = infill_baseline(source, harbour)
    earlier_source, earlier_map = town_baseline(source, harbour)
    if earlier_map is harbour:
        raise ValueError('The Kwun Tong town-centre extension is missing from the harbour map')
    expected_source, expected_map = assemble(
        earlier_source, earlier_map, source['features'][BASE_ROAD_COUNT:], data_path, turn_archive,
    )
    if encode(source) != encode(expected_source) or encode(harbour) != encode(expected_map):
        raise ValueError('The Kwun Tong town-centre roads or terrain differ from the reviewed sources')
    terrain = harbour['metadata'][TOWN_KEY]['terrain']
    print(f'ANTILA_KWUN_TONG_TOWN_OK: {len(harbour["roads"]) - BASE_ROAD_COUNT} added sections, '
          f'{terrain["added_ground_m2"]:,.0f} m² reviewed inland ground, '
          f'{terrain["former_inland_boundary_removed_m"]:g} m former inland wall removed')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--data', type=Path, default=DATA, help='Directory containing the harbour triplet and shoreline surveys')
    parser.add_argument('--turn-archive', type=Path, help='Reviewed Transport Department TURN.kmz')
    args = parser.parse_args()
    check(args.data, args.turn_archive)
