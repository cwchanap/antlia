"""Bake the Tuen Mun District roads and scenery from the government extracts, offline. Bake Tsuen Wan first, whose roads they join."""
import numpy as np
import shapely as sh
from shapely.geometry import LineString, Polygon
from shapely.ops import substring

import district_ground as ground
import district_network as network
from district_motorways import even_out, raise_flyovers
from district_scenery import compile_scenery, hillside_trees, standing
from import_hong_kong_island import alignment

PREFIX = "tuen-mun"
NEIGHBOUR = "tsuen-wan-district"
SOURCES = ground.inputs(
    "tuen-mun-source", "tuen-mun-building-source",
    "tsuen-wan-district-building-source")  # for the trees, which keep out of the neighbour's buildings
# Motorways climb evenly, and stand on viaducts where the ground falls away below them.
MOTORWAYS = frozenset({"CASTLE PEAK ROAD - NEW TAI LAM", "KONG SHAM WESTERN HIGHWAY", "TUEN MUN CHEK LAP KOK TUNNEL ROAD", "TUEN MUN ROAD",
                       "WONG CHU ROAD", "YUEN LONG HIGHWAY"})
# Both tubes of the Tuen Mun-Chek Lap Kok Tunnel.
UNDERSEA = frozenset({267008, 267200, 267283, 267284})
# Short links between finished streets, which climb right through their junctions.
SLOPED = 95061, 95065, 95066, 95067, 96673, 110673, 110674, 110675, 165130, 165132
# One-way streets and the ramps of a flyover beside them, in Siu Hong and at Kin Fung Circuit.
FRONTAGE = frozenset({96490, 96493, 96720, 165369, 268883, 268886, 95187, 96503})
# These keep to their half of the room between two lines: a ramp beside Kin Fung Circuit, and one down to Yan Ching Street.
NARROWED = {95187: 5.8, 96503: 5.8, 96673: 5.5, 279023: 5.8}
# The neck of the hairpin on So Kwun Wat Road, whose two limbs differ in height, and the streets beside the Siu Hong
# flyover, move this far apart: metres east and south, then where the shift is complete, where it ends and where it is gone.
OFFSETS = {261682: (1.4, 0, 120, 145, 175), 165369: (1.5, .69, 40, 120, 133), 268886: (1.34, .2, 30, 98, 113),
           268883: (-1.1, -.32, 16, 122, 136)}
# The way off Tuen Mun Road near Tsing Hoi Circuit. TD posts its 30 km/h while it is still a lane of that road: here the limit
# starts where the two part.
LIMITS = {95329: [(0, 1, 70)], 96656: [(0, .205, 70), (.205, 1, 30)]}
# The slip road of Kong Sham Western Highway that crosses Fuk Hang Tsuen Road twice and stays above it in between.
APART = frozenset({(94091, 110548)})
# The sections that each guided drive passes, out and back.
DRIVES = (
    ((96964, 110675), (110673, 97120, 93955)),  # the coast from Tuen Mun to Siu Lam, and home on Tuen Mun Road
    ((272377, 94654), (93985, 94942, 94877, 97082, 95292)),  # Lam Tei to Hung Shui Kiu, and back round Tuen Mun
    ((93923, 97047, -94340, 96124, 96125), (94340, 96986, 97048, 164242, 164243)),  # the Ferry Pier to Lung Kwu Tan
    # the undersea tunnel to the boundary crossing, and home by the Ferry Pier
    ((163918, 267200, 267284), (267286, 267285, 267008, 96986, 97048, 164242, 96985, 97047, 96108)),
)


def surveyed():
    survey = ground.pinned("tuen-mun-source", SOURCES)
    rows = {row[0]: row for row in survey["roads"]}
    # TD starts the bridge of So Kwun Wat Road on the centreline of the carriageway below it. Start it before that road.
    street, bridge = rows[97229][5], rows[96636][5]
    line = LineString(street)
    cut = substring(line, 0, line.length-10), substring(line, line.length-10, line.length)
    street[:], bridge[:1] = ([list(p) for p in part.coords] for part in cut)
    return survey


def adjust(net):
    """Raise the flyovers and the motorways to their surveyed heights."""
    # The older western survey holds the eastern half of the district.
    surveys = [("tuen-mun-elevation-source", ground.NORTH_WEST_SOURCES), ("tsuen-wan-district-elevation-source", ground.WEST_SOURCES)]
    raise_flyovers(net, surveys)
    even_out(net, MOTORWAYS, surveys)
    for i in SLOPED:
        net.apron[i][:] = np.inf
    # Two streets of the short climb in Siu Lam rise evenly. They would bend too sharply there for a bus.
    for i, ends in {165132: (3.3, 3.8), 95061: (3.8, 4.9)}.items():
        net.low[net.paths[i]] = np.interp(net.station[i], net.station[i][[0, -1]], ends)
    net.low[net.paths[279023][0]] = 3.9  # level with the ramp beside it
    return ()


def area():
    survey = surveyed()
    offsets = {row[0]: alignment(row[5], *OFFSETS[row[0]]) for row in survey["roads"] if row[0] in OFFSETS}
    # Ease the double bend where Wu King Road meets Wu Chui Road, too tight for a bus on TD's line.
    wu_king = next(row[5] for row in survey["roads"] if row[0] == 97048)
    offsets[97048] = LineString([*wu_king[:-2], (-21300.6, -8736), wu_king[-1]])
    return network.Area(
        survey, network.baked_roads(NEIGHBOUR), start=0, drives=DRIVES, exits=tuple(p for ends in survey["beyond"] for p in ends),
        loose=63, lanes=ground.STEEP, widths=NARROWED, frontage=FRONTAGE, alignments=offsets, limits=LIMITS,
        apart=APART, viaducts=MOTORWAYS, undersea=UNDERSEA, adjust=adjust)


def main():
    check = ground.checking(__doc__)
    district = area()
    table = network.compile_network(district)
    outline = Polygon(district.survey["districts"]["TM"])
    sh.prepare(outline)
    buildings = ground.pinned("tuen-mun-building-source", SOURCES)["buildings"]
    # Castle Peak Bay lies in the western survey, the coast beyond it in the north-western one.
    land = ground.north_west() | dict(water=ground.west()["water"]+ground.north_west()["water"], reservoirs=ground.landscape()["reservoirs"])
    scenery = compile_scenery(
        table["roads"], district, buildings, within=outline.contains, promenades=(), hillside=hillside_trees(table["roads"], 96021),
        land=land, occupied=standing(buildings, ground.pinned(f"{NEIGHBOUR}-building-source", SOURCES)["buildings"]))
    network.publish(PREFIX, SOURCES | ground.SOURCES | ground.WEST_SOURCES | ground.NORTH_WEST_SOURCES, table, scenery, check)


if __name__ == "__main__":
    main()
