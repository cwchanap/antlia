"""Bake the roads and scenery that complete Tsuen Wan District, offline.

Bake Tai Po and Kowloon first, whose roads they join. The hills and bridges come before the flat town between them.
"""
import numpy as np
from scipy.spatial import cKDTree
import shapely as sh
from shapely.geometry import LineString, Polygon

import district_ground as ground
import district_network as network
from import_kowloon_districts import CITY_LEVEL, bus_route_roads
from district_scenery import compile_scenery, hillside_trees, standing

HILLS, TOWN = "tsuen-wan-district", "tsuen-wan-town"
NEIGHBOURS = "sha-tin-district", "tai-po", "kowloon-districts"
SOURCES = {
    "tsuen-wan-district-source": "3d5d34d30019cf0a956be47214d5749d183b27ca241b7695a31317fda71f5587",
    "tsuen-wan-district-building-source": "87276680aae1364cef482223e4fbec28adfa7bd4cbab7b57ba5de6e15178282d",
    # for the trees, which keep out of the neighbours' buildings
    "sha-tin-district-building-source": "07993cc5418a9743f887629a9342e08fe11681852b2507de8d819b5e325f582d",
    "tai-po-building-source": "539e40fafe55a394421552d6d6ba68b0059aeff980da864be2fa439375debe65",
    "kowloon-districts-building-source": "a98543b91072350c9a66d1c6a3cc69c1d4c2ddbd1b194e4148242589e6adf09c",
}
# Reviewed sections left out of the game.
OMITTED = {
    280865, 280883,  # the bus lane of Tuen Mun Road, which TD draws as a road of its own on the same carriageway
    110624, 110627,  # 37 m of the roundabout at Ting Kau, whose west side already stands 4 m above its east side in the game
}
# Streets at the foot of the hills that belong with the flat town.
LOWLAND = {
    59915,  # Shek Wai Kok Road below Cheung Pei Shan Road
}
# The sections that each guided drive passes, out and back.
DRIVES = (
    ((57708, -92914, 92913, 93179), (93180, -57708, 59983)),  # Route Twisk over Tai Mo Shan to Lam Kam Road
    ((108996, 97394), (-93564, 164150)),  # the Tai Lam Tunnel to Pat Heung, and back round Tsuen Wan
    ((110708, 110666, 109124), (-92963, -110711)),  # out by Siu Lam and Tuen Mun Road, home along the coast
    ((9190, 96893), (93659, 8182)),  # Sunny Bay to Sham Tseng over the three big bridges
)
# The 10 m length limit of Route Twisk. TD's table exempts franchised buses from it, and KMB 51 runs the whole road.
ROUTE_TWISK = frozenset({57708, 92914, 92945})
# The slip road under the Tai Lam Tunnel toll plaza, and the ramp off Ting Kau Bridge.
LIMITS = {93547: [(0, .235, 80), (.235, 1, 30)], 98683: [(0, 1, 30)], 96617: [(0, .926, 70), (.926, 1, 80)]}


def on_flat(place):
    """Whether this lies on the flat ground of the town, or crosses from it over the water."""
    return place.intersects(ground.city_ground()) and ground.height_at(sh.get_coordinates(place.segmentize(8)), ground.natural()).max() < .5


def split():
    """The sections of the hills and the bridges, and those that lie on the flat ground of the town from end to end."""
    upper, lower = [], []
    for row in ground.pinned("tsuen-wan-district-source", SOURCES)["roads"]:
        if row[0] not in OMITTED:
            (lower if row[0] in LOWLAND or on_flat(LineString(row[5])) else upper).append(row)
    return upper, lower


def adjust(net):
    """Lay the streets of the flat town on its ground, and raise the flyovers to the surveyed height of their decks."""
    flat = [v for i, path in net.paths.items() if net.level[i] == 0 for v in path if net.ground[v] < .05]
    net.desired[flat] = CITY_LEVEL
    spots, height, _ = ground.controls_for("tsuen-wan-district-elevation-source", ground.WEST_SOURCES, "decks")
    above = .8*(height - np.maximum(8, ground.height_at(spots, ground.survey())))
    tree = cKDTree(spots)
    for i, path in net.paths.items():
        if net.level[i] < 1:
            continue
        near = np.unique(np.concatenate([np.array(k, dtype=int) for k in tree.query_ball_point(net.xy[path], 7)]))
        if len(near):
            along = sh.line_locate_point(net.lines[i], sh.points(spots[near]))
            order = np.argsort(along)
            net.desired[path] = np.maximum(net.desired[path], net.ground[path] + np.interp(net.station[i], along[order], above[near][order]))
    return ()


def area(rows, around, **options):
    source = ground.pinned("tsuen-wan-district-source", SOURCES)
    source["roads"] = rows
    kept = network.kowloon_roads()
    for name in around:
        kept |= network.baked_roads(name)
    return network.Area(source, kept, start=0, exits=tuple(p for ends in source["beyond"] for p in ends), adjust=adjust, **options)


def hills():
    rows, town = split()
    return area(rows, NEIGHBOURS, beyond=network.surveyed_roads(dict(roads=town)), loose=23, lanes=ground.STEEP, limits=LIMITS)


def town():
    _, rows = split()
    return area(rows, (*NEIGHBOURS, HILLS), loose=12, flat=True, keep_clear=bus_route_roads(), drives=DRIVES, exempt=ROUTE_TWISK)


def quays():
    """The water that the retained ground hides between Tsuen Wan and Tsing Yi, as an opening with the walls along its shore."""
    water = ground.channel().simplify(.5)
    rings = [np.round(ring.coords[:-1], 2).tolist() for ring in (water.exterior, *water.interiors)]
    shore = water.boundary.difference(ground.retained_ground().boundary.buffer(1))
    lines = [sh.get_coordinates(sh.segmentize(part, 60)) for part in sh.get_parts(sh.line_merge(shore)) if part.length > 2]
    return rings, [np.round(np.column_stack((xz, np.full(len(xz), ground.HARBOUR-.9))), 2).tolist() for xz in lines]


def main():
    check = ground.checking(__doc__)
    buildings = ground.pinned("tsuen-wan-district-building-source", SOURCES)["buildings"]
    others = [ground.pinned(f"{name}-building-source", SOURCES)["buildings"] for name in NEIGHBOURS]
    # The town reads the finished roads of the hills.
    for prefix, area, low in ((HILLS, hills, False), (TOWN, town, True)):
        district = area()
        table = network.compile_network(district)
        if not low:
            opening, walls = quays()
            table["openings"].append(opening)
            table["walls"] += walls
        scenery = compile_scenery(
            table["roads"], district, [row for row in buildings if on_flat(Polygon(row[4][0])) == low],
            within=lambda at: on_flat(at) == low, promenades=(), hillside=() if low else hillside_trees(table["roads"], 8466),
            land=ground.west(), occupied=standing(buildings, *others))
        network.publish(prefix, SOURCES | ground.SOURCES | ground.WEST_SOURCES, table, scenery, check)


if __name__ == "__main__":
    main()
