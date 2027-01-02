"""Measure how wide the Lands Department's 1:1000 map draws the roads of Sha Tin and Tai Po District.

Needs the network, like fetch_district_survey.py, and runs after it. Name one district to measure only that one. The importer then reads
the measurements offline. Pass a cache folder to keep the raw responses.
"""
import argparse
from pathlib import Path

import numpy as np
import shapely as sh
from shapely.geometry import LineString, Point

import district_ground as ground
import district_network as network
from fetch_district_survey import BASEMAP, TERMS, game_xz, layer, polygon, write
from import_sha_tin_district import tai_wai_roads

# The roads of each district, a window around them on the HK1980 grid, and the surveys that share its junctions and its paving.
DISTRICTS = {
    "sha-tin": ("sha-tin-district-source", (831700, 821800, 845200, 834200), ("sai-kung-source", "tai-po-source")),
    "tai-po": ("tai-po-source", (828700, 829300, 852000, 840500), ("sha-tin-district-source", "sai-kung-source", "tsuen-wan-district-source")),
}
STEP = 25  # metres of road for each measurement. A shorter section lies in a junction
REACH = 35  # metres to look for the edges of the road, either way
SQUARE = 20.5  # metres for one line. A wider place is a square or a junction, not a carriageway


def carriageways(lines, roads, decks):
    """The width in metres about every 25 m along each line, None where there is no carriageway to measure. Lines of
    one level that share the paving share its width. `lines` holds the points and the TD level of each section."""
    trees = [sh.STRtree(sh.make_valid(areas)) for areas in (roads, decks)]
    level = np.array([lv for _, lv in lines.values()])
    index = sh.STRtree([LineString(points) for points, _ in lines.values()])

    def across(line, at, lv):
        middle, before, after = (line.interpolate(d) for d in (at, max(0, at-1.5), min(line.length, at+1.5)))
        ahead = np.array([after.x-before.x, after.y-before.y])
        side = np.array([-ahead[1], ahead[0]])*REACH/np.hypot(*ahead)
        # A viaduct that the map does not raise is drawn among the streets.
        found = next((tree.geometries[k[0]] for tree in ([trees[1]] if lv > 0 else [])+[trees[0]]
                      if len(k := tree.query(middle, predicate="dwithin", distance=.6))), None)
        if found is None:
            return None
        chord = LineString([(middle.x-side[0], middle.y-side[1]), (middle.x+side[0], middle.y+side[1])]).intersection(found)
        part = next((part for part in sh.get_parts(chord) if part.length > 1 and part.distance(middle) < .7), None)
        if part is None:
            return None
        width = part.length/max(1, (level[index.query(part, predicate="intersects")] == lv).sum())
        return round(width, 1) if width <= SQUARE else None

    found = {}
    for (i, (_, lv)), line in zip(lines.items(), index.geometries):
        if lv >= 0 and line.length >= STEP:
            count = int(line.length//STEP)
            found[i] = [across(line, (k+.5)/count*line.length, lv) for k in range(count)]
    return found


def measure(district, cache):
    source, window, neighbours = DISTRICTS[district]
    fields, areas, receipts = ["FEATURECODE", "DATALEVEL"], {"OG": [], "AS": []}, {}
    for number in (403, 405):
        found, receipts[str(number)] = layer(BASEMAP.format(number), fields, cache, window=window, where="FEATURECODE IN ('ROD','FLY')", page=200)
        for f in found:
            if f["attributes"]["DATALEVEL"] in areas:
                areas[f["attributes"]["DATALEVEL"]].append(sh.transform(polygon(f["geometry"]), game_xz))
    survey = {r[0]: (r[5], r[4]) for r in ground.read(source)["roads"]}
    others = network.kowloon_roads() | tai_wai_roads()
    others |= {i: road for name in neighbours for i, road in network.surveyed_roads(ground.read(name)).items()}
    widths = carriageways(survey | {i: (sh.get_coordinates(road.line), road.level) for i, road in others.items()}, areas["OG"], areas["AS"])
    write(f"{district}-road-widths", dict(
        metadata=dict(version=1, provider="Lands Department via CEDD Basemap, HKSAR Government", **TERMS, layers=receipts,
                      method=f"Width of the paved road across each surveyed centreline, about every {STEP} m along sections of at least "
                      f"{STEP} m, shared by the lines of the same TD level that it holds. Raised roads use the raised areas where the map "
                      f"has them. null off the mapped roads, and where one line has more than {SQUARE} m."),
        fields=["route_id", "widths_m"], roads=[[i, row] for i, row in sorted(widths.items()) if i in survey]))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("districts", nargs="*", help="sha-tin or tai-po. Both without a name")
    parser.add_argument("--cache", type=Path, help="Existing folder for raw responses")
    args = parser.parse_args()
    for district in args.districts or DISTRICTS:
        measure(district, args.cache)


if __name__ == "__main__":
    main()
