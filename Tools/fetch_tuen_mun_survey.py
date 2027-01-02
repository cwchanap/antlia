"""Refresh the pinned government extracts that complete Tuen Mun District and the terrain around it.

The only tool for the district that needs the network. Like fetch_tsuen_wan_survey.py, whose functions it uses, it takes
the folder with the six TD route archives, and a cache folder to resume an interrupted download.
"""
import argparse
from pathlib import Path

from district_ground import north_west_frame
from fetch_district_survey import write
from fetch_kowloon_survey import Region, building_extract, road_extract
from fetch_tsuen_wan_survey import elevation_extract, landscape_extract

TUEN_MUN = Region(
    frozenset({"TM"}), "Tuen Mun District",
    {  # the first places to turn round beyond the district
        "Tuen Mun-Chek Lap Kok Tunnel to the boundary crossing island, and round its public roads": {
            261107, 261108, 261109, 261110, 261135, 261136, 261137, 261153, 261156, 261160, 261167, 261169, 261204, 261205,
            261216, 261225, 261799, 261801, 261803, 261809, 261811, 261826, 265587, 267005, 267006, 267201, 267203, 267206,
            267207, 267271, 267283, 267284, 267285, 267286, 270625, 270663},
        "Kong Sham Western Highway to Ha Tsuen Interchange": {
            111685, 111767, 111768, 111771, 111774, 111775, 111781, 117994, 117995, 117997, 279792, 279793, 279794, 279805, 279806,
            279807},
        "Yuen Long Highway and Castle Peak Road to Hung Tin Road": {
            93961, 93985, 93990, 94068, 94069, 94350, 94351, 94379, 94452, 94499, 94595, 94654, 94942, 94943, 94944, 95230, 95233, 95304,
            95305, 95307, 95308, 95309, 96275, 96277, 96278, 96279, 96478, 96480, 96481, 96522, 96524, 96525, 96561, 96562, 96743, 96744,
            96746, 96980, 97040, 97070, 97085, 97093, 97094, 97096, 97097, 97354, 110531, 143277},
        "Yick Yuen Road and Hung Leong Road": {118020, 118021, 118025, 142640, 142641, 164182, 164183},
    },
    frozenset({
        280863, 280864, 280865, 280883,  # the bus lanes of Tuen Mun Road, which TD draws as roads of their own on the same carriageway
        269727,  # the end of Nim Wan Road at Ha Pak Nai, which only reaches the district through Yuen Long
    }),
    ("sha-tin-district", "sai-kung", "tai-po", "hong-kong-island", "kowloon-districts", "tsuen-wan-district", "tsuen-wan-town"),
    margin=2500, scenery=450)


TUEN_MUN_RIVER = 1104454150


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--td-dir", type=Path, required=True, help="Folder with the six TD KMZ route archives")
    parser.add_argument("--cache", type=Path, help="Existing folder for raw responses")
    parser.add_argument("--only", choices=("roads", "elevation", "landscape"))
    args = parser.parse_args()
    survey, districts, window = road_extract(TUEN_MUN, args.td_dir, args.cache)
    if args.only in (None, "roads"):
        print(f"{len(survey['roads'])} new sections")
        write("tuen-mun-source", survey)
        buildings = building_extract(TUEN_MUN, survey, districts, window, args.cache)
        print(f"{len(buildings['buildings'])} new building parts")
        write("tuen-mun-building-source", buildings)
    if args.only in (None, "elevation"):
        write("tuen-mun-elevation-source", elevation_extract(north_west_frame(), args.cache))
    if args.only in (None, "landscape"):
        landscape = landscape_extract(TUEN_MUN.title, north_west_frame(), districts, args.cache, rivers={TUEN_MUN_RIVER})
        print(f"{len(landscape['sites'])} recreation sites, {len(landscape['sports'])} courts")
        write("tuen-mun-landscape-source", landscape)


if __name__ == "__main__":
    main()
