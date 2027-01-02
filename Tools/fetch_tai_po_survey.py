"""Refresh the pinned extract of Tai Po's raised roads and rivers.

Needs the network, and comes after fetch_district_survey.py, which holds the rest of the district. Pass a cache folder to keep
the raw responses.
"""
import argparse
from pathlib import Path

import numpy as np
import shapely as sh

import district_ground as ground
from fetch_district_survey import BASEMAP, TERMS, game_xz, layer, polygon, polygon_rings, write
from measure_road_widths import DISTRICTS

RIVERS = 1106587837, 1106587843  # Lam Tsuen River and Tai Po River


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--cache", type=Path, help="Existing folder for raw responses")
    args = parser.parse_args()
    _, window, _ = DISTRICTS["tai-po"]
    spots, spot_receipt = layer(BASEMAP.format(382), ["HEIGHTVALUE"], args.cache, window=window,
                                where="SPOTHEIGHTSTATUS='E' AND FEATURETYPE='SHE' AND HEIGHTVALUE<>0")
    decks = np.array([(f["geometry"]["x"]-830000, f["geometry"]["y"]-810000, f["attributes"]["HEIGHTVALUE"]) for f in spots])
    hydro, river_receipt = layer(BASEMAP.format(408), ["HYDROPOLYGONID"], args.cache, maxAllowableOffset=.25,
                                 where=f"HYDROPOLYGONID IN {RIVERS}")
    # Only as far up from the sea as they are wide enough to show on the 32 m grid.
    sea = ground.polygons(ground.read("district-landscape-source")["water"])
    rivers = sh.union_all([sh.transform(sh.make_valid(polygon(f["geometry"])), game_xz) for f in hydro]).buffer(-9).buffer(9)
    tidal = sh.union_all([part for part in sh.get_parts(rivers) if part.distance(sea) < 1])
    write("tai-po-survey-source", dict(
        metadata=dict(version=1, provider="Lands Department via CEDD Basemap, HKSAR Government", **TERMS, spots=spot_receipt, water=river_receipt,
                      method="Spot heights on raised structures (decks) in decimetre offsets from E830000 N810000 and decimetres HKPD. "
                      "Lam Tsuen River and Tai Po River in local XZ metres, from the sea to where they are narrower than 18 m."),
        decks=np.unique(np.round(decks*10).astype(int), axis=0).tolist(), rivers=polygon_rings(tidal)))


if __name__ == "__main__":
    main()
