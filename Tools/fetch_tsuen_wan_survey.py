"""Refresh the pinned government extracts that complete Tsuen Wan District and the terrain around it.

The only tool for the district that needs the network. The road, building and recreation extracts hold what the
game does not already have. Pass the folder with the six TD route archives, and a cache folder to resume an
interrupted download.
"""
import argparse
from pathlib import Path

import numpy as np
import shapely as sh
from shapely.geometry import Polygon

from district_ground import STEP, lattice_origin, west_frame
from fetch_district_survey import BASEMAP, SITES, SPORTS, TERMS, game_xz, layer, polygon, polygon_rings, write
from fetch_kowloon_survey import Region, building_extract, modeled_grounds, road_extract

# The lower deck of the Tsing Ma and Kap Shui Mun bridges with its ramps on Lantau: only open to traffic in strong winds.
LOWER_DECK = frozenset({7502, 7634, 8144, 8465, 8474, 8801, 8802, 8813, 9148, 9152})
TSUEN_WAN = Region(
    frozenset({"TW"}), "Tsuen Wan District",
    {
        # from either bridge to the other, and from Tsuen Wan to the airport road
        "North West Tsing Yi Interchange and Tsing Yi North Coastal Road": {
            7800, 8770, 92943, 92944, 93024, 93133, 93244, 93462, 93464, 93465, 93471, 93472, 93473, 93474, 93475, 96427, 96428,
            96589, 96590, 96591, 96599, 96600, 96601, 96602, 96818, 96830, 96852, 97212, 97213, 97214, 97295, 97296, 97297, 97298,
            97299, 97301, 97302, 109143, 126634},
        # the district boundary runs between the two carriageways
        "Tsing Tsuen Road and Tsuen Tsing Interchange": {
            56868, 57180, 57386, 58162, 58278, 58279, 58537, 58714, 59109, 59557, 59906, 60071, 93429, 93430, 97222, 97311, 97744,
            109144, 109145, 296963, 296964, 296965, 296966},
        "Kwai Chung Road and Castle Peak Road": {57179, 58074, 58075, 59475},
        "Wo Yi Hop Road and Shing Mun Road": {57371, 57749, 57770, 58044, 58046, 58728, 58729},
        "Route Twisk to Lam Kam Road": {92913, 92914, 93179, 93180, 93203, 282366},
        # the first places to turn round beyond the district
        "Tuen Mun Road at Siu Lam": {
            94701, 94704, 94705, 94709, 94712, 95062, 95063, 95064, 95299, 95353, 95355, 95356, 96040, 96042, 96624, 96625, 96627, 96628,
            96936, 97332, 97333, 110666, 110671, 110672, 110676, 110677, 110678, 110679, 110681, 110682, 110683, 110684, 110685, 110896,
            110897, 110899, 110902, 138475, 165133, 165134, 165137, 165140, 165141, 165142, 165372, 165374, 165376, 268863, 271760,
            279259, 279260},
        "Tai Lam Tunnel to Pat Heung": {
            93491, 93499, 93557, 93559, 93563, 93564, 93565, 93566, 93567, 93710, 97394, 97396, 98679, 98680, 108995},
        "North Lantau Highway to Siu Ho Wan": {8599, 9267, 9882, 9913, 261763, 261765, 279772, 279773, 279789},
        "Magic Road": {7620, 9290},
    },
    LOWER_DECK, ("sha-tin-district", "sai-kung", "tai-po", "hong-kong-island", "kowloon-districts"), margin=1800, scenery=450)


def metres(box, margin):
    """A box of the game in HK1980 metres, with room for the small turn between the two grids."""
    x0, z0, x1, z1 = box
    return tuple(int(v) for v in (835807+x0-margin, 817280-z1-margin, 835807+x1+margin, 817280-z0+margin))


def elevation_extract(frame, cache):
    """The contour vertex nearest to each 32 m grid point, then every spot height on the ground and on the roads above it."""
    window = metres(frame.bounds, 200)
    contours, contour_receipt = layer(BASEMAP.format(393), ["CONTOURHEIGHT"], cache, window=window,
                                      where="FEATURETYPE IN ('CNS','CIS')", page=700, maxAllowableOffset=2.5)
    spots, spot_receipt = layer(BASEMAP.format(382), ["HEIGHTVALUE", "FEATURETYPE"], cache, window=window, where="SPOTHEIGHTSTATUS='E'")
    vertices = np.array([(e, n, f["attributes"]["CONTOURHEIGHT"]) for f in contours for path in f["geometry"]["paths"] for e, n in path])
    grid = (game_xz(vertices) - lattice_origin())/STEP
    column, row = np.round(grid).T
    order = np.lexsort((np.hypot(grid[:, 0]-column, grid[:, 1]-row), row, column))
    _, first = np.unique(np.column_stack((column, row))[order], axis=0, return_index=True)

    def heights(kind):  # a few unmeasured spots read zero
        return np.array([(f["geometry"]["x"], f["geometry"]["y"], f["attributes"]["HEIGHTVALUE"]) for f in spots
                         if f["attributes"]["FEATURETYPE"] == kind and f["attributes"]["HEIGHTVALUE"]])

    def decimetres(points):
        points = points[sh.contains_xy(frame.buffer(3*STEP), *game_xz(points).T)]
        return np.unique(np.round((points - (830000, 810000, 0))*10).astype(int), axis=0).tolist()

    return dict(metadata=dict(version=1, provider="Lands Department via CEDD Basemap, HKSAR Government", **TERMS,
                              contour=contour_receipt, ground=spot_receipt,
                              method="The contour vertex nearest to each point of the 32 m game grid, and every spot height on the "
                              "ground (controls) and on raised structures (decks). Decimetre offsets from E830000 N810000 and "
                              "decimetres HKPD."),
                controls=decimetres(np.vstack((vertices[order[first]], heights("SHG")))), decks=decimetres(heights("SHE")))


def landscape_extract(title, frame, districts, cache, rivers=()):
    """The water and parks of a frame. These tidal rivers belong to its sea, also where they leave the frame."""
    window = metres(frame.bounds, 200)
    receipts = {}

    def features(number, fields, where, offset, page=500):
        found, receipts[str(number)] = layer(BASEMAP.format(number), fields, cache, window=window, where=where, page=page,
                                             maxAllowableOffset=offset)
        return [(f["attributes"], sh.transform(sh.make_valid(polygon(f["geometry"])), game_xz)) for f in found]

    sea = sh.union_all([area for _, area in features(411, ["SHAPE_Area"], "1=1", .25)]).intersection(frame)
    hydro = features(408, ["HYDROPOLYGONID", "HYDROPOLYGONTYPE"], "SHAPE_Area>10000", .25)
    if rivers:
        # Only as far up as they are wide enough to show on the 32 m grid.
        sea = sea.union(sh.union_all([area.buffer(-9).buffer(9) for a, area in hydro if a["HYDROPOLYGONID"] in rivers]))
    sea = [[shell, *(hole for hole in holes if Polygon(hole).area >= 400)] for shell, *holes in polygon_rings(sea)
           if Polygon(shell).area >= 10000]
    # The parks layer repeats the village enclaves as one feature. Take them out of the parks around them.
    parks = [(a["CODE"], area) for a, area in features(517, ["NAME", "CODE"], "1=1", 1.5, 250)]
    enclaves = sh.union_all([area for code, area in parks if code == "EXC"])
    home = sh.transform(sh.union_all(list(districts.values())), game_xz)
    sh.prepare(home)
    drawn = modeled_grounds()

    def grounds(found, code, codes):
        return [[a["OBJECTID"], a[code], rings] for a, area in found
                if a[code] in codes and home.contains(area.representative_point()) and area.intersection(drawn).area < .15*area.area
                for rings in polygon_rings(area)]

    sites = features(409, ["SITECODE", "SHAPE_Area"], "STATUS='E' AND SHAPE_Area>800", .8)
    sports = features(397, ["USAGETYPE", "SHAPE_Area"], "STATUS='E' AND SHAPE_Area>20", .1, 700)
    return dict(
        metadata=dict(version=1, provider="Lands Department via CEDD Basemap, HKSAR Government", **TERMS, layers=receipts,
                      bounds_m=list(map(int, frame.bounds)),
                      method="Water and country parks west of the earlier terrain grid, and the recreation sites and courts of "
                      f"{title} that the game does not already draw. Local XZ metres. Islets under 400 m², reservoirs under 50,000 m² and country park enclaves omitted."),
        water=sea,
        reservoirs=[[a["HYDROPOLYGONID"], rings] for a, area in hydro if a["HYDROPOLYGONTYPE"] == "RES" and area.area >= 50000
                    for rings in polygon_rings(area.intersection(frame))],
        parks=[[code, rings] for code, area in parks if code != "EXC"
               for rings in polygon_rings(area.intersection(frame).difference(enclaves))],
        sites=grounds(sites, "SITECODE", SITES | {"BEA"}), sports=grounds(sports, "USAGETYPE", SPORTS), footbridges=[])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--td-dir", type=Path, required=True, help="Folder with the six TD KMZ route archives")
    parser.add_argument("--cache", type=Path, help="Existing folder for raw responses")
    parser.add_argument("--only", choices=("roads", "elevation", "landscape"))
    args = parser.parse_args()
    survey, districts, window = road_extract(TSUEN_WAN, args.td_dir, args.cache)
    if args.only in (None, "roads"):
        print(f"{len(survey['roads'])} new sections")
        write("tsuen-wan-district-source", survey)
        buildings = building_extract(TSUEN_WAN, survey, districts, window, args.cache)
        print(f"{len(buildings['buildings'])} new building parts")
        write("tsuen-wan-district-building-source", buildings)
    if args.only in (None, "elevation"):
        write("tsuen-wan-district-elevation-source", elevation_extract(west_frame(), args.cache))
    if args.only in (None, "landscape"):
        landscape = landscape_extract(TSUEN_WAN.title, west_frame(), districts, args.cache)
        print(f"{len(landscape['sites'])} recreation sites, {len(landscape['sports'])} courts")
        write("tsuen-wan-district-landscape-source", landscape)


if __name__ == "__main__":
    main()
