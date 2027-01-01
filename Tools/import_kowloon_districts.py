"""Bake the roads and scenery that complete Yau Tsim Mong, Kowloon City and Sham Shui Po, offline.

Bake Sha Tin, Sai Kung and Hong Kong Island first: these districts join their roads.
"""
import json

from shapely.geometry import MultiLineString, Point, Polygon

import district_ground as ground
import district_network as network
from district_scenery import compile_scenery
from import_sha_tin_district import tai_wai_roads
from import_hong_kong_island import JORDAN_CUT, alignment

PREFIX = "kowloon-districts"
SOURCES = {
    "kowloon-districts-source": "11d26ea115c8b3fcaa66d86edd67009c3164460db0a52f6d8a328c2d600925c0",
    "kowloon-districts-building-source": "a98543b91072350c9a66d1c6a3cc69c1d4c2ddbd1b194e4148242589e6adf09c",
    "kowloon-districts-landscape-source": "754d40bb2f021884b5e64ebb0b3c42392d923adea864149fb69fa6f38cdd51fe",
}
# Reviewed sections whose TD level does not match the roads around them.
LEVELS = {
    260921: -2,  # Lin Cheung Road below another underpass at Austin
}
# Reviewed sections that the flat city cannot hold.
OMITTED = {
    104603, 104639,  # Metropolis Drive inside the Hung Hom station podium: below one road and 10 m from a bridge
    260911,  # the ramp out of the Austin Road West underpass, under a retained bend 18 m from the ramp's mouth
}
# Two slip roads that run into the lane of an older street where their heights still differ: a ramp onto Lin Cheung
# Road, and a fork from a sunk carriageway that stays up to cross another. Narrowed, their edges keep clear of it.
# The Fat Kwong Street Flyover comes down the middle of Man Yue Street.
NARROWED = {9675: 4.6, 260979: 4.6, 102598: 6.4}
# The Argyle Street flyovers come down between the carriageways, over a turn from one to the other. Traffic on both
# still has 7 m beside them (Main.HarbourClearance.cs).
CLOSED = frozenset({108032})
CITY_LEVEL = .02  # the streets of the flat city lie on its ground
# Cheong Wan Road's flyovers in Hung Hom cannot clear both the Cross-Harbour Tunnel approach and the older street
# 12 m beside it, so they meet both at street level. An East Kowloon Corridor ramp cannot come down onto the older
# street it joins if it first clears section 142010, so it meets that at street level too.
FLUSH = frozenset({(105054, 261299), (105054, 261300), (105055, 261299), (105055, 261300), (103481, 142010)})


# The game's authored walk through Kowloon Park and its two gates (Main._parkPath, PrepareParkEntrances). A building
# part on them is left out.
PARK_WALK = MultiLineString([[(-80, -430), (-145, -520), (-180, -660), (-328, -720), (-328, -835), (-100, -880)],
                             [(-45, -534.2), (-117.4, -481.8)], [(-56.4, -709.2), (-180, -660)]])


def authored_city_roads():
    """The cross-harbour sections that the game holds under their source id."""
    features = json.loads((ground.DATA / "cross-harbour-source.geojson").read_bytes())["features"]
    source = {f["properties"]["source_id"]: int(f["properties"]["ROUTE_ID"]) for f in features}
    rows = (r for r in ground.read("cross-harbour-runtime")["roads"] if not r["id"].startswith("TD_"))
    return {source[k]: road for k, road in network.city_roads(rows).items()}


def nathan_roads():
    """The Nathan Road corridor and its side streets, at the widths of RoadMap."""
    from fetch_kowloon_survey import NATHAN_WIDE
    data = ground.read("nathan-road")
    lines = [(data["road_points"], 20)]
    lines += [(road["points"], 18 if road["name"] in NATHAN_WIDE else 12) for road in data["side_roads"]]
    return {9_000_000+n: network.Kept(network.points_line([[x, 0, z] for x, z in points]), width, 0)
            for n, (points, width) in enumerate(lines)}


def kept():
    return (nathan_roads() | authored_city_roads() | network.kowloon_roads() | tai_wai_roads()
            | network.baked_roads("sha-tin-district") | network.baked_roads("sai-kung"))


def bus_route_roads():
    """The retained streets that a bus service drives: no ramp may stand in their lanes."""
    return frozenset(int(section.lstrip("-")[3:]) for path in (ground.DATA / "bus-routes").glob("*.json")
                     for section in json.loads(path.read_bytes())["sections"] if section != "NATHAN")


def adjust(net):
    """The districts are flat reclaimed and built-up ground, unlike the hills of the other two."""
    flat = [v for i, path in net.paths.items() if net.level[i] == 0 for v in path if net.ground[v] < .05]
    net.desired[flat] = CITY_LEVEL
    # Keep the access loop near street level above the highway and Nga Cheung Road.
    net.high[net.paths[267664][5:14]] = .32
    # Carry the Lin Cheung Road ramp high enough to clear the outer lane below.
    net.low[net.paths[106822][19:21]] = 1.5
    # Hoi Po Road meets the Yau Ma Tei deck before the two centrelines
    # join. Start climbing at the foot of the ramp and share the upper surface.
    deck = net.area.kept[106821].line
    net.apron[106820][:] = float("inf")
    net.grade[106820] = .084
    for v, distance in zip(net.paths[106820][1:-1], net.station[106820][1:-1]):
        along = deck.project(Point(net.xy[v]))
        net.anchors[v] = min(.083 * distance, deck.interpolate(along).z)
    return ()


def area():
    source = ground.pinned("kowloon-districts-source", SOURCES)
    # Both surveys follow the Western Harbour Crossing to its landings.
    # Use the island profiles for the tunnel and its approach roads on both shores.
    island = network.baked_roads("hong-kong-island")
    landing = {i: island[i] for i, *_ in source["roads"] if i in island}
    source["roads"] = [row for row in source["roads"] if row[0] not in OMITTED and row[0] not in landing]
    for row in source["roads"]:
        row[4] = LEVELS.get(row[0], row[4])
    # Take Lai Cheung Road under the high deck, clear of the ramp coming down beside it.
    lai_cheung = next(row[5] for row in source["roads"] if row[0] == 105509)
    shifted = {105509: alignment(lai_cheung, 0, -5, 16, 64, 108)}
    return network.Area(source, kept() | landing, alignments=shifted, start=0, exits=tuple(p for ends in source["beyond"] for p in ends), loose=90, widths=NARROWED, flush=FLUSH,
                        adjust=adjust, flat=True, keep_clear=bus_route_roads() | frozenset(nathan_roads()), closed=CLOSED)


def ease_lin_cheung_ramp(roads):
    # Match the West Kowloon Highway deck (TD_106934) before starting the climb.
    points = next(r["points"] for r in roads if r["id"] == 106822)
    height = [p[1] for p in points]
    height[15:18] = [.35]*3
    # Ease the approach and crest, keeping the straight climb over the outer lane below.
    for i in range(14, 24):
        points[i][1] = round(sum(height[i-1:i+2])/3, 4)


def ease_jordan_dip(roads):
    # Spread the change from downhill to uphill across the bus wheelbase.
    points = next(r["points"] for r in roads if r["id"] == 285409)
    height = [p[1] for p in points]
    bottom = height.index(min(height))
    for i in range(bottom-3, bottom+6):
        points[i][1] = round(sum(height[i-2:i+3])/5, 4)
    # Both arms of the fork occupy the same lane on the descent.
    lane = network.points_line(points)
    branch = next(r["points"] for r in roads if r["id"] == 285419)
    for p in branch[1:bottom+4]:
        p[1] = round(lane.interpolate(lane.project(Point(p[0], p[2]))).z, 4)


def main():
    check = ground.checking(__doc__)
    district = area()
    table = network.compile_network(district, approaches=JORDAN_CUT, over_cuts=(106802, 106804))
    ease_lin_cheung_ramp(table["roads"])
    ease_jordan_dip(table["roads"])
    # The game holds the authored harbour and Nathan Road sections under other ids, so a crossing cannot name them.
    unnamed = set(authored_city_roads()) | set(nathan_roads())
    table["crossings"] = [row for row in table["crossings"] if not unnamed & set(row[:2])]
    # The access road crosses the open ends of both Western Harbour tubes.
    # Their portal spans are in the island table, outside this bake.
    portals = {106784, 106785}
    tubes = [r for r in ground.read("hong-kong-island")["roads"] if r["id"] in portals]
    network.bridges(table["roads"] + tubes, [c for c in table["crossings"] if c[1] in portals])
    # The legal turns and speed records that only the importer needs stay out of the tables.
    outlines = [Polygon(ring) for ring in district.survey["districts"].values()]
    landscape = ground.pinned("kowloon-districts-landscape-source", SOURCES)
    buildings = [row for row in ground.pinned("kowloon-districts-building-source", SOURCES)["buildings"]
                 if Polygon(row[4][0]).distance(PARK_WALK) > 2]
    scenery = compile_scenery(
        table["roads"], district, buildings,
        within=lambda point: any(o.contains(point) for o in outlines), promenades=(), hillside=(),
        land=dict(sites=landscape["sites"], sports=landscape["sports"], footbridges=[]), occupied=ground.buildings().geometries)
    network.publish(PREFIX, SOURCES | ground.SOURCES, table, scenery, check)


if __name__ == "__main__":
    main()
