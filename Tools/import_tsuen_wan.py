"""Bake the roads and scenery that complete Tsuen Wan District, offline.

Bake Tai Po and Kowloon first, whose roads they join. The hills and bridges come before the flat town between them.
"""
from collections import defaultdict

import numpy as np
from scipy.sparse import csr_matrix, diags
from scipy.sparse.csgraph import dijkstra
from scipy.sparse.linalg import splu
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
    "tsuen-wan-district-source": "deebb320148d3206bf49cbf28dfbc2e9968d1f0bee5a2a55d287cafea927903d",
    "tsuen-wan-district-building-source": "99f77815a9bd46cb55fcf0c5f8554f08a3a2fd25522138e62e3204405278afcd",
    # for the trees, which keep out of the neighbours' buildings
    "sha-tin-district-building-source": "07993cc5418a9743f887629a9342e08fe11681852b2507de8d819b5e325f582d",
    "tai-po-building-source": "539e40fafe55a394421552d6d6ba68b0059aeff980da864be2fa439375debe65",
    "kowloon-districts-building-source": "a98543b91072350c9a66d1c6a3cc69c1d4c2ddbd1b194e4148242589e6adf09c",
}
# Reviewed sections left out of the game.
OMITTED = {
    280865, 280883,  # the bus lane of Tuen Mun Road, which TD draws as a road of its own on the same carriageway
    110624, 110627,  # 37 m of the roundabout at Ting Kau, whose west side already stands 4 m above its east side in the game
    117677,  # a dead end inside that roundabout, too short to get under it
}
CORNER = 1  # a section that TD does not have
# Streets at the foot of the hills that belong with the flat town.
LOWLAND = {
    59915,  # Shek Wai Kok Road below Cheung Pei Shan Road
}
# Roads on the flat ground of the town that cross or join the hill roads beside them, and need their heights together.
UPLAND = {
    56879, 56880, 57293, 58653, 58654, 60055, 111749, 111750, 111752,  # Tsuen Kam Interchange, over Cheung Pei Shan Road
    111745, 111746, 111747,  # the slip roads of Cheung Pei Shan Road to its west
    96583,  # Tuen Mun Road below the decks of Tsuen Wan Road
    109129,  # the ramp onto Ting Kau Bridge, 45 m above the flat ground
}
# Motorways climb evenly. The hills below them sink towards the flat town and the shore, and there they stand on viaducts.
MOTORWAYS = frozenset({"LANTAU LINK", "MA WAN ROAD", "NORTH LANTAU HIGHWAY", "NORTH WEST TSING YI INTERCHANGE", "PENNY'S BAY HIGHWAY",
                       "TSING LONG HIGHWAY", "TSING YI NORTH COASTAL ROAD", "TSUEN WAN ROAD", "TUEN MUN ROAD"})
EVEN = 300  # metres over which they even out the ground
KNOWN = 300  # metres along them from a surveyed spot, beyond which they follow the ground
# The Tsing Ma, Kap Shui Mun and Ting Kau bridges hang from towers, which the game draws. No piers stand below them,
SPANS = sh.union_all([LineString(ends).buffer(30, cap_style="flat") for ends in (
    ((-11119, -5946), (-9462, -6446)), ((-12212, -5343), (-11860, -5591)), ((-9266, -7140), (-9751, -8133)))])
# and the surveyed legs of the first two are no buildings.
TOWERS = {1100012384, 1100012476, 1100011218, 1100011312, 1103043395, 1103043396, 1100013358, 1100013462}
# The Sha Tsui Road flyovers over Castle Peak Road and Tuen Mun Road. 6 m of the older street stay free beside their ramps.
UPRIGHT = frozenset({96570, 96573})
# Roads that lie on the ground east of this x.
GROUNDED = {
    96570: -6590, 96573: -6590,  # flyovers that end too close to Pak Tin Par Street to pass it
    96596: -5598, 59557: -5640,  # a flyover that comes down across a street of Tsuen Tsing Interchange
    57729: -6000, 59168: -6000, 60008: -6000, 97219: -5780,  # streets that would dive 20 cm below the decks there, which rise instead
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
    rows = {row[0]: row for row in ground.pinned("tsuen-wan-district-source", SOURCES)["roads"] if row[0] not in OMITTED}
    # TD leads one slip road at Sham Tseng past the corner where the other turns off, to a node that no bus can turn round.
    # On the 1:1000 map they meet at the corner. The stretch from there to the node becomes a street of its own.
    into, away = rows[93659][5], rows[97338][5]
    rows[CORNER] = [CORNER, "", "", 1, 0, away[:2]]
    into[-1] = away[1]
    del away[0]
    upper, lower = [], []
    for row in rows.values():
        (lower if row[0] in LOWLAND or row[0] not in UPLAND and on_flat(LineString(row[5])) else upper).append(row)
    return upper, lower


def spot_heights(net, ids):
    """Surveyed heights on these roads by vertex, in metres of the game. A spot where another road passes may belong to that one."""
    lines = net.lines | {i: sh.force_2d(road.line) for group in (net.area.kept, net.area.beyond) for i, road in group.items()}
    names, index, found = list(lines), sh.STRtree(list(lines.values())), defaultdict(list)
    for key, raised in (("controls", False), ("decks", True)):
        spots, height, _ = ground.controls_for("tsuen-wan-district-elevation-source", ground.WEST_SOURCES, key)
        around = defaultdict(list)
        for k, line in index.query(sh.points(spots), predicate="dwithin", distance=9).T:
            around[k].append(names[line])
        for k, near in around.items():
            own = min((i for i in near if i in ids and (raised or net.level[i] == 0)), default=None,
                      key=lambda i: net.lines[i].distance(sh.Point(spots[k])))
            if own is None or net.lines[own].distance(sh.Point(spots[k])) > 4.5:
                continue
            ends = set(net.paths[own][[0, -1]])
            if all(i == own or i in net.paths and ends & set(net.paths[i][[0, -1]]) for i in near):
                found[net.at(own, *spots[k])].append(.8*(height[k]-8))
    return {v: np.median(heights) for v, heights in found.items()}


def even_out(net):
    """Let the motorways climb as evenly as the survey has them, no more than 7 m below the lowered hills and 25 m above."""
    ids = [i for i in net.paths if net.names[i] in MOTORWAYS and net.level[i] >= 0]
    u, v, run = np.hstack([(net.paths[i][:-1], net.paths[i][1:], np.diff(net.station[i])) for i in ids])
    nodes, edge = np.unique(np.r_[u, v].astype(int), return_inverse=True)
    (u, v), count = np.split(edge, 2), len(nodes)
    spots = spot_heights(net, set(ids))
    known = np.searchsorted(nodes, list(spots))
    stiff = csr_matrix((np.r_[1/run, 1/run], (np.r_[u, v], np.r_[v, u])), shape=(count, count))
    bends = diags(np.ravel(stiff.sum(axis=0))) - stiff
    # Between the spots the survey runs straight. Far from any, the road follows the ground.
    fixed = np.zeros(count)
    fixed[known] = 1e4
    surveyed = np.zeros(count)
    surveyed[known] = list(spots.values())
    surveyed = splu((bends + diags(fixed+1e-9)).tocsc()).solve(fixed*surveyed)
    away = dijkstra(csr_matrix((np.r_[run, run], (np.r_[u, v], np.r_[v, u])), shape=(count, count)), indices=known, min_only=True)
    xy, floor = net.xy[nodes], net.ground[nodes]
    lowered = np.maximum(0, .8*np.maximum(0, ground.height_at(xy, ground.survey())-8) - floor)
    goal = np.maximum(net.desired[nodes], floor)
    goal += ground.feather((KNOWN-away)/150)*(np.maximum(surveyed-lowered, floor-7) - goal)
    low, high = goal-7, goal+25
    # The bridges keep the survey over the water, and each end its height where another street begins.
    bridged = np.isfinite(net.water[nodes]) & (away < KNOWN)
    goal[bridged] = surveyed[bridged]
    for k, n in enumerate(nodes):
        goal[k] = net.anchors.get(n, goal[k])
    joined = [n in net.anchors or any(net.names[i] not in MOTORWAYS for i in net.junctions.get(n, ())) for n in nodes]
    firm = bridged | joined & (np.bincount(np.r_[u, v], minlength=count) == 1)
    low[firm] = high[firm] = goal[firm]
    pull = np.bincount(np.r_[u, v], np.r_[run, run]/2, count)/EVEN**2
    solve, excess, h = splu((bends + diags(pull+.02)).tocsc()).solve, 0, goal
    for _ in range(600):
        kept = np.clip(h+excess, low, high)
        excess = excess + h - kept
        h = solve(pull*goal + .02*(kept-excess))
    net.desired[nodes] = np.clip(h, low, high)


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
    if not net.area.flat:
        even_out(net)
        # A street that runs down to the flat town stays on its ground. Only Cheung Pei Shan Road dives below it.
        down = np.concatenate([path for i, path in net.paths.items() if net.level[i] == 0 and net.names[i] != "CHEUNG PEI SHAN ROAD"])
        down = down[sh.contains_xy(ground.city_ground(), *net.xy[down].T)]
        net.low[down] = np.maximum(net.low[down], 0)
    grounded = [v for i, x in GROUNDED.items() for v in net.paths.get(i, ()) if net.xy[v, 0] > x]
    net.low[grounded], net.high[grounded] = 0, CITY_LEVEL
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
    return area(rows, NEIGHBOURS, beyond=network.surveyed_roads(dict(roads=town)), loose=23, lanes=ground.STEEP, limits=LIMITS,
                viaducts=MOTORWAYS)


def town():
    _, rows = split()
    return area(rows, (*NEIGHBOURS, HILLS), loose=12, flat=True, keep_clear=bus_route_roads(), drives=DRIVES, exempt=ROUTE_TWISK,
                upright=UPRIGHT)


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
    land = ground.west() | dict(reservoirs=ground.landscape()["reservoirs"])
    # The town reads the finished roads of the hills.
    for prefix, build, low in ((HILLS, hills, False), (TOWN, town, True)):
        district = build()
        table = network.compile_network(district)
        if not low:
            opening, walls = quays()
            table["openings"].append(opening)
            table["walls"] += walls
        scenery = compile_scenery(
            table["roads"], district, [row for row in buildings if row[0] not in TOWERS and on_flat(Polygon(row[4][0])) == low],
            within=lambda at: on_flat(at) == low, promenades=(), hillside=() if low else hillside_trees(table["roads"], 8466),
            land=land, occupied=standing(buildings, *others))
        scenery["piers"] = [p for p in scenery["piers"] if not SPANS.contains(sh.Point(p[0], p[2]))]
        network.publish(prefix, SOURCES | ground.SOURCES | ground.WEST_SOURCES, table, scenery, check)


if __name__ == "__main__":
    main()
