"""Bake the Sai Kung District roads and scenery from the government extracts, offline. Bake Sha Tin first."""
import numpy as np
import shapely as sh
from shapely.geometry import Polygon

import district_ground as ground
import district_network as network
from district_scenery import compile_scenery, hillside_trees, standing

PREFIX = "sai-kung"
SOURCES = {
    "sai-kung-source": "f1a8e9e321d38098bdbc61380993fe89012e9c49be8f73de9f80842752532998",
    "sai-kung-building-source": "87edefaa67fa2bfdcedb6784d7ed76aaed104dcd70f31d4509cba1c751b4c899",
    "tai-po-source": "db53f2b99b85f05b453a719149ae91ce79af2a0e53d57c8ea34320527ba509be",  # for the roads that lead on into Tai Po
    # for the trees, which keep out of the neighbours' buildings
    "sha-tin-district-building-source": "07993cc5418a9743f887629a9342e08fe11681852b2507de8d819b5e325f582d",
    "tai-po-building-source": "539e40fafe55a394421552d6d6ba68b0059aeff980da864be2fa439375debe65",
}
# The signed sections that fix each guided circuit, out and back.
DRIVES = (
    ((100649, 116732), (100947, -100635, -100634)),  # Tseung Kwan O and Hang Hau
    ((100300, -100298), (100878, 100952)),  # Hang Hau and Po Lam
    ((101838, 278146), (278155, 100663, 100614)),  # Tiu Keng Leng and LOHAS Park
    ((100733, 100164), (-100158, -100739)),  # Po Lam and Sau Mau Ping
    ((60674, 61642), (-61641, 62383)),  # Sai Kung Town and Ma On Shan
    ((100830, 101632, 101662), (101635, 284077)),  # HKUST and Clear Water Bay
    ((-61852, 61572), (61863, -62195)),  # Pak Tam Chung and Wong Shek
    ((62041, -102854), (102855, 60671)),  # Pak Sha Wan and Choi Hung
)
CROSS_BAY_ARCH = sh.box(9210, 0, 9420, 610)
# Reviewed pairs whose edges meet, so that their surfaces stay within a kerb of each other.
SHOULDERS = {
    (163843, 163844),  # Kwun Ping Road and Shatin Pass Road, which part on a climb
    (296806, 296808),  # Ying Yip Road
}
PROMENADES = (sh.box(8150, -1640, 10200, 610), sh.box(10150, -10250, 10850, -9380))  # Tseung Kwan O and Sai Kung Town


def adjust(net):
    """Reviewed heights that the survey cannot give."""
    def samples(i):
        return zip(net.paths[i], *net.xy[net.paths[i]].T)

    # The level-zero centreline of the Cross Bay Link is above open water. Fit both
    # carriageways to one crown over the navigation channel, descending to the Wan O Road junction.
    for i in (278114, 278115, 278128, 278103, 278088):
        for v, x, _ in samples(i):
            net.low[v] = max(net.low[v], np.interp(x, [8500, 8870, 9220, 9460, 9960], [6, 12, 20, 20, .35]))

    # Keep the split covered sections below Tong Yin Street, with room to crest the western approach.
    def covered(z):
        return np.interp(z, [-855, -810, -620, -472], [-5.6, -6.4, -6.4, .35])

    for i in (278084, 278107, 278109):
        net.anchors.update({v: covered(z) for v, _, z in samples(i) if z < -500})
    # The slip 278085 stays on that surface until its lanes have parted.
    net.anchors.update({v: covered(z) for v, _, z in samples(278085) if z > -806})
    # Shatin Pass Road leaves Kwun Ping Road sideways on its climb. Rise as fast, so no outer wheel sinks under the street.
    start, street = net.paths[163844][:3], net.area.kept[163843].line
    net.apron[163844][:3] = np.inf
    net.anchors.update(zip(start[1:], sh.get_z(sh.line_interpolate_point(street, net.station[163844][1:3]))))
    # Ease two hairpins. On Po Lam Road South the inner lane would climb at nearly 10%, and on 101693
    # the lane before the bend would stand over the one after it.
    for i, at, share in (101404, (8288, -2467), .4), (101693, (8048, -3761), .1):
        bend = net.xy[net.paths[i]]
        radius = np.hypot(*((bend[1:]+bend[:-1])/2 - at).T)
        net.grade[i] = net.grade[i] * np.interp(radius, [5, 25], [share, 1])
    return ()


def area():
    return network.Area(
        ground.pinned("sai-kung-source", SOURCES), network.kowloon_roads() | network.baked_roads("sha-tin-district"), start=101838, drives=DRIVES,
        beyond=network.surveyed_roads(ground.pinned("tai-po-source", SOURCES)), loose=104, lanes=frozenset({"FEI NGO SHAN ROAD", "SHATIN PASS ROAD", "JAT'S INCLINE"}),
        shoulders=frozenset(SHOULDERS),
        merged=frozenset({(101394, 285135)}),  # On Yu Road joining Anderson Road
        # Po Shun Road passes 30 m from the east portals of Tseung Kwan O Tunnel, 8 m below them.
        recessed=frozenset({101776, 101777}), adjust=adjust)


def main():
    check = ground.checking(__doc__)
    district = area()
    table = network.compile_network(district)
    others = sh.union_all([Polygon(ground.read(name+"-source")["boundary"]) for name in ("sha-tin-district", "tai-po")])
    sh.prepare(others)
    # The old Lam Tin backdrop reaches across the channel to Shau Kei Wan. Its towers
    # now belong to the island, whose road cutouts must also apply to them.
    buildings = ground.pinned("sai-kung-building-source", SOURCES)["buildings"]
    island_ids = {b[0] for b in ground.read("hong-kong-island-building-source")["buildings"]}
    # Reserve the Eastern Harbour Crossing ramps through the Lam Tin backdrop.
    # Use the survey here since the island bake itself depends on the Sai Kung roads.
    island = ground.read("hong-kong-island-source")
    for i, _, _, _, level, points in island["roads"]:
        if i in island["links"]["Lam Tin"]:
            district.kept[i] = network.Kept(sh.force_3d(sh.LineString(points)), 6.8, level)
    scenery = compile_scenery(
        table["roads"], district, [row for row in buildings if row[0] not in island_ids],
        within=lambda at: not others.contains(at), promenades=PROMENADES, hillside=hillside_trees(table["roads"], 101838),
        occupied=standing(*(ground.pinned(f"{name}-building-source", SOURCES)["buildings"] for name in ("sha-tin-district", "tai-po"))))
    # The tied arch carries the 200 m main span over the navigation channel without columns.
    scenery["piers"] = [p for p in scenery["piers"] if not CROSS_BAY_ARCH.contains(sh.Point(p[0], p[2]))]
    network.publish(PREFIX, SOURCES | ground.SOURCES, table, scenery, check)


if __name__ == "__main__":
    main()
