"""Bake the Sha Tin District roads and scenery from the government extracts, offline."""
import numpy as np
import shapely as sh
from shapely.geometry import Polygon

import district_ground as ground
import district_network as network
from district_scenery import compile_scenery
from district_widths import road_widths
import import_sun_tin_wai as estate
import import_tai_po as tai_po

PREFIX = "sha-tin-district"
SOURCES = ground.inputs(
    "sha-tin-district-source", "sha-tin-road-widths", "sha-tin-district-building-source",
    # for the roads that lead on into the next districts
    "sai-kung-source", "tai-po-source", "tai-po-road-widths", "tsuen-wan-district-source")
# The signed sections that fix each guided circuit, out and back.
DRIVES = (
    ((61929, 59946, -59038), (58101, 61911)),
    ((61558, 61199), (60560, 61147, 60537)),
    ((62486, 267632), (267627, 61965, 62806)),
    ((61640, -61555, 61243, 62707), (60799, 61639)),
    ((58101, 62698, 61965, 61993, 165273), (165262, 61243, -59038)),
)


def tai_wai_roads():
    """The Lion Rock and Sun Tin Wai packages at the heights that the game gives them (--sha-tin-profiles-bake)."""
    ways = ground.read("drive-directions")["directions"]
    ways |= {f"TD_{f['properties']['ROUTE_ID']}": 0 if f["properties"]["TRAVEL_DIRECTION"] == 1 else 1
             for f in estate.source("road", estate.ROADS)["features"]}
    return {r["id"]: network.Kept(network.points_line(r["points"]), r["width"], r["level"], r["level"] > 0, ways[f"TD_{r['id']}"])
            for r in ground.read("sha-tin-road-profiles")["roads"]}


# Reviewed pairs whose edges meet, so that their surfaces stay within a kerb of each other.
SHOULDERS = {
    (57648, 145520),  # Tsing Sha Highway beside Mei Tin Road
    (58286, 112213),  # Chik Wan Street beside a slip road of Tsing Sha Highway
    (58571, 59954),   # Chik Chuen Street and Shing Ho Road
    (60972, 62358),   # a slip road into Fo Tan Road
    (62348, 63019),   # two arms of Shek Mun Interchange
    (62529, 62908),   # the fork of Tai Po Road beside Tsun King Road
    (92593, 297098),  # the two carriageways of Sha Tin Wai Road
    (61475, 62547), (64564, 64565),  # unnamed roads in Ma On Shan
}


# Tsing Sha Highway through the hill at Tai Wai, from portal to portal.
TUNNELS = {112061: (123, 627), 112216: (189, 692)}

# The road's own part of a wider paving on the map: Science Park Road shares one of 19.8 m with the ramp beside it, and
# Tate's Cairn Highway runs from its toll plaza into the tunnel.
OWN_WIDTHS = {163953: [], 163955: [9.9]*5, 261311: [11.5, 7.9]}


def adjust(net):
    """Reviewed aprons, and two pairs that run side by side closer than a crossing shows."""
    # The U-turn on Sha Tin Rural Committee Road is one level surface.
    for i in (60559, 61199):
        net.apron[i][:] = 0
    # The two arms of Sai Sha Road stay level where they meet at Kam Ying Road.
    for i in (61148, 62332):
        station = net.station[i]
        net.apron[i] = np.minimum(net.apron[i], np.maximum(0, station[-1]-station[1:]-26))
    return [
        (net.at(62293, 3017, -9235), net.at(61431, 3015, -9227)),  # Sha Lek Highway over Sha Tin Wai Road
        (net.at(63028, 3959, -11275), net.at(62858, 3965, -11271)),  # two ramps of Shek Mun Interchange
    ]


def area():
    survey, measured = (ground.pinned(name, SOURCES) for name in ("sha-tin-district-source", "sha-tin-road-widths"))
    kept = network.kowloon_roads() | tai_wai_roads()
    return network.Area(
        survey, kept, start=58101, drives=DRIVES,
        beyond=network.surveyed_roads(*tai_po.surveyed(network.surveyed_roads(survey))) | {
            i: road for name in ("sai-kung", "tsuen-wan-district")
            for i, road in network.surveyed_roads(ground.pinned(name+"-source", SOURCES)).items()},
        underpasses=(57183,),  # Wo Yi Hop Lane below Cheung Pei Shan Road
        loose=97, adjust=adjust, tunnels=TUNNELS,
        # Lion Rock Tunnel Road runs between two older streets here that differ by 4 m in height, 17 m apart. The ramp up
        # to Tai Po Road climbs over the edge of the Tai Wai Tunnel.
        widths=road_widths(survey, dict(measured["roads"]) | OWN_WIDTHS, kept, TUNNELS) | {57654: 6.8, 143006: 6.8, 143611: 6.8},
        flush=frozenset({(260699, 7655), (260699, 8642)}),  # the ramp down to Lai Chi Kok, across its last two streets
        merged=frozenset({(57387, 59530)}),  # Chung Ling Lane beside a ramp of Tsing Sha Highway
        apart=frozenset({(112216, 143611)}),  # the ramp up to Tai Po Road, over the edge of that tunnel
        shoulders=frozenset(SHOULDERS), twins=frozenset({"TAI PO ROAD - SHA TIN HEIGHTS"}))


def hillside_trees(district):
    """The northern foothills between the estates and the country parks, where the game grows its own woodland."""
    hills = district.difference(sh.union_all([sh.make_valid(Polygon(p[0], p[1:])) for _, p in ground.landscape()["parks"]]))
    x0, z0, x1, _ = hills.bounds
    points = np.mgrid[x0:x1:22, z0:-9000:22].reshape(2, -1).T
    points += np.random.default_rng(84132).uniform(-9, 9, points.shape)
    height, (x, z) = ground.height_at(points, ground.natural()), points.T
    sh.prepare(hills)
    return points[(height > 4) & (height < 180) & (np.cos(x/68) + np.sin(z/71) > .05) & sh.contains_xy(hills, x, z)]


def main():
    check = ground.checking(__doc__)
    district = area()
    table = network.compile_network(district)
    outline = Polygon(district.survey["boundary"])
    sh.prepare(outline)
    scenery = compile_scenery(
        table["roads"], district, ground.pinned("sha-tin-district-building-source", SOURCES)["buildings"],
        within=outline.contains, promenades=[sh.box(610, -15300, 7100, -8640)], hillside=hillside_trees(outline),
        podiums=estate.building_footprints(estate.source("building", estate.BUILDINGS)),
        planted=sh.box(575, -8990, 1750, -8140))
    network.publish(PREFIX, SOURCES | ground.SOURCES, table, scenery, check)


if __name__ == "__main__":
    main()
