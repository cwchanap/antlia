"""Verify the Kwun Tong corridor against the preserved map and reviewed source inventory."""
import argparse
from pathlib import Path

from export_runtime_harbour import harbour_publication_lock
from import_kwun_tong import BASE_ROAD_COUNT, DATA, assemble, encode, kwun_tong_baseline, read_harbour
from import_kwun_tong_town_terrain import LAND_KEY, TOWN_KEY


def check(data_path=DATA, turn_archive=None):
    with harbour_publication_lock(data_path):
        source, harbour = read_harbour(data_path)
    if TOWN_KEY in source['metadata'] or TOWN_KEY in harbour['metadata'] or LAND_KEY in harbour:
        from import_kwun_tong_town import town_baseline

        source, harbour = town_baseline(source, harbour)
    earlier_source, earlier_map = kwun_tong_baseline(source, harbour)
    if earlier_map is harbour:
        raise ValueError('The Kwun Tong corridor is missing from the harbour map')
    expected_source, expected_map = assemble(earlier_source, earlier_map, source['features'][BASE_ROAD_COUNT:], turn_archive)
    if encode(source) != encode(expected_source) or encode(harbour) != encode(expected_map):
        raise ValueError('The compiled Kwun Tong roads, drives or surface triangles differ from the reviewed source')
    print(f'ANTILA_KWUN_TONG_CORRIDOR_OK: {len(harbour["roads"]) - BASE_ROAD_COUNT} added road sections '
          f'on existing ground; {len(harbour["routes"])} total harbour drives')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--data', type=Path, default=DATA, help='Directory containing the harbour triplet')
    parser.add_argument('--turn-archive', type=Path, help='Reviewed Transport Department TURN.kmz')
    args = parser.parse_args()
    check(args.data, args.turn_archive)
