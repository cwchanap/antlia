"""Bake the Sai Kung District roads and scenery from the government extracts, offline. Bake Sha Tin first."""
import numpy as np
import shapely as sh
from shapely.geometry import Polygon

import district_ground as ground
import district_network as network
from district_scenery import compile_scenery

PREFIX = "sai-kung"
SOURCES = {
    "sai-kung-source": "aee4ac0c91b4c5532135157063a44f83007f828f5ee96495ffa6c682ce091c56",
    "sai-kung-building-source": "ed395bfaf7f712982e566b7e6fdff71736b60ac7f60a7a7c34af7801258e9d58",
}
# The signed sections that fix each guided circuit, out and back.
DRIVES = (
    ((100649, 116732), (100947, -100635, -100634)),  # Tseung Kwan O and Hang Hau
    ((100300, -100298), (100878, 100952)),  # Hang Hau and Po Lam
    ((101838, 278146), (278155, 100663, 100614)),  # Tiu Keng Leng and LOHAS Park
    ((100733, 100164), (-100158, -100739)),  # Po Lam and Sau Mau Ping
    ((60674, 61630, 61642), (-61641, 62383)),  # Sai Kung Town and Ma On Shan
    ((100830, 101632, 101662), (101635, 284077)),  # HKUST and Clear Water Bay
    ((-61852, 61572), (61863, -62195)),  # Pak Tam Chung and Wong Shek
    ((62041, -102854), (102855, 60671)),  # Pak Sha Wan and Choi Hung
)
CROSS_BAY_ARCH = sh.box(9210, 0, 9420, 610)
PROMENADES = (sh.box(8150, -1640, 10200, 610), sh.box(10150, -10250, 10850, -9380))  # Tseung Kwan O and Sai Kung Town


def sha_tin_roads():
    """The baked Sha Tin roads at their heights, with TD's levels: an unlined end of a bore is not marked in the table."""
    levels = {r[0]: r[4] for r in ground.read("sha-tin-district-source")["roads"]}
    return {r["id"]: network.Kept(network.points_line(r["points"]), r["width"], levels[r["id"]], r["deck"], int(r["one_way"]))
            for r in ground.read("sha-tin-district")["roads"]}


def adjust(net):
    """Reviewed heights around the Cross Bay Link, the covered Tseung Lam Highway and the Wan Po Road slip."""
    def samples(i):
        return zip(net.paths[i], *net.xy[net.paths[i]].T)

    # The level-zero centreline of the Cross Bay Link is above open water. Fit both
    # carriageways to one crown, descending to the Wan O Road junction.
    for i in (278114, 278115, 278128, 278103, 278088):
        for v, x, _ in samples(i):
            net.low[v] = max(net.low[v], np.interp(x, [8500, 8870, 9220, 9460, 9960], [6, 12, 20, 20, .35]))
    # Keep the split covered sections below Tong Yin Street, with room to crest the western approach.
    for i in (278084, 278107, 278109):
        net.anchors.update({v: np.interp(z, [-855, -810, -620, -472], [-5.6, -6.4, -6.4, .35]) for v, _, z in samples(i) if z < -500})
    # Northbound Wan Po Road and its slip lane share pavement for the last part of the climb. Fit both ribbons
    # to a single inclined plane through the merge so the edge of the slip lane cannot catch a wheel.
    for i in (149357, 149363):
        end = net.xy[net.paths[i][-1]]
        for v, *at in samples(i):
            distance = (np.array(at) - end) @ [.36, .93295]
            if 50 < distance < 88:
                net.anchors[v] = 3.35 + (79 - distance)*.076
    # The LOHAS Park Road flyovers fork between its two street carriageways. Climb only once their ribbons have parted.
    for deck, street in ((273084, 282126), (273085, 261593)):
        fork, = set(net.paths[deck][[0, -1]]) & set(net.paths[street][[0, -1]])
        along = net.station[deck] if net.paths[deck][0] == fork else net.station[deck][-1]-net.station[deck]
        low = net.paths[deck][along <= 150]
        net.high[low] = np.minimum(net.high[low], 1.6)
    # Ease the hairpin on Ngan O Road.
    bend = net.xy[net.paths[101404]]
    radius = np.hypot(*((bend[1:]+bend[:-1])/2 - (8288, -2467)).T)
    net.grade[101404] = net.grade[101404] * np.interp(radius, [5, 25], [.4, 1])
    return ()


def area():
    return network.Area(
        ground.pinned("sai-kung-source", SOURCES), network.kowloon_roads() | sha_tin_roads(), start=101838, drives=DRIVES,
        loose=105, lanes=frozenset({"FEI NGO SHAN ROAD", "SHATIN PASS ROAD", "JAT'S INCLINE"}),
        shoulders=frozenset({(100943, 100944), (101038, 101039), (100704, 109461), (296806, 296808)}),
        # Wan Po Road under the tunnel flyover, two Hiram's Highway slips, On Yu Road beside Anderson Road
        # and one LOHAS Park Road flyover.
        merged=frozenset({(101848, 111961), (100869, 101957), (101299, 275045), (101394, 285135), (273084, 282126)}),
        adjust=adjust)


def hillside_trees(roads):
    """Woodland on the slopes that can be seen from a road."""
    seen = sh.union_all([network.points_line(r["points"]).buffer(260, quad_segs=2) for r in roads if not r["tunnel"]])
    x0, z0, x1, z1 = seen.bounds
    points = np.mgrid[x0:x1:27, z0:z1:27].reshape(2, -1).T
    points += np.random.default_rng(101838).uniform(-11, 11, points.shape)
    x, z = points.T
    sh.prepare(seen)
    patches = (np.cos(x/63) + np.sin(z/54) > -.18) & sh.contains_xy(seen, x, z)
    return points[patches & (ground.height_at(points, ground.natural()) > 9)]


def main():
    district = area()
    table = network.compile_network(district)
    sha_tin = Polygon(ground.read("sha-tin-district-source")["boundary"])
    scenery = compile_scenery(
        table["roads"], district.kept, ground.pinned("sai-kung-building-source", SOURCES)["buildings"],
        within=lambda at: not sha_tin.contains(at), promenades=PROMENADES, hillside=hillside_trees(table["roads"]))
    # The tied arch carries the 200 m main span over the navigation channel without columns.
    scenery["piers"] = [p for p in scenery["piers"] if not CROSS_BAY_ARCH.contains(sh.Point(p[0], p[2]))]
    network.publish(PREFIX, SOURCES | ground.SOURCES, table, scenery)


if __name__ == "__main__":
    main()
