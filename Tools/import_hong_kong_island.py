"""Bake Hong Kong Island roads and scenery from the government extracts, offline."""
from functools import partial
import json

import numpy as np
import shapely as sh
from shapely.geometry import LineString, Polygon, shape

import district_ground as ground
import district_network as network
from district_scenery import compile_scenery, hillside_trees, polygon_parts, shore_tiles, standing

PREFIX = "hong-kong-island"
# The arms join inside one trench. Bake its opening and walls together with the Kowloon branches.
JORDAN_CUT = (106921, 106925, 106932, 106933)
SOURCES = {
    "hong-kong-island-source": "eaa5be53f868c002b762f8db82b983af23efaee79f3900871323bb02622f38fe",
    "hong-kong-island-building-source": "db02e4723803ce71e1ef8396b5a90f1cfa7eda201864a69cf7e48f82e72c7c21",
}
# Signed TD sections constrain each leg of a legal round trip. A negative id follows a two-way road in reverse.
DRIVES = (
    ((2546, 4332, 525), (3498, 2707)),  # Kennedy Town to Wah Fu, returning up Pok Fu Lam Road
    ((4919, 618, 4532), (4607, 4602, 632, 4230)),  # North Point to Chai Wan, returning on the Island Eastern Corridor
    ((493, 296954, 4098), (4801, 163992, 3595, 5107)),  # Aberdeen via the surface streets of Wong Chuk Hang
    ((4875, 3599), (4101, 275745, 275726, 4812, 4873)),  # Stanley to Repulse Bay, returning via Wong Nai Chung Gap
    ((2206, -1163, 2600, 4488), (10337, -1229, 268263, 4757)),  # Stubbs Road to Gough Hill on Peak Road
    ((-5027, 3717, 5745), (3455, -2648, 3891, 63653)),  # Chai Wan to Shek O village
)
LANES = frozenset({"CHI FU ROAD", "MAY ROAD", "SASSOON ROAD", "CASTLE ROAD", "CONDUIT ROAD", "OLD PEAK ROAD", "ROBINSON ROAD"})
# Paired flyovers and the short links that connect them to the older waterfront.
FLYOVERS = {374, 998, 1048, 1055, 1203, 2008, 2412, 2978, 3540, 3604, 3706, 4560, 5007, 5010, 5025, 5065,
            5297, 5312, 5325, 5367, 270805}
# One-lane ramps at Harcourt Road, Gloucester Road, Magazine Gap Road and Cotton Tree Drive.
RAMPS = {
    177, 252, 368, 371, 958, 968, 1187, 1435, 1611, 1736, 2178, 2312, 2448, 3100, 3719, 4014, 4381, 4382,
    4383, 4991, 4992, 5003, 5278, 5360, 5362, 5364, 5378, 5393, 5396, 5773, 63802, 64842,
}
# Clearance at the forks of the game's wider carriageways. At a shared end both roads move together.
# Values are east and south offsets, then stations of the full offset and optional end of the taper.
OFFSETS = {
    # Set the two Garden Road approaches apart as they pass over Queensway.
    5312: (0, 1.35, 72, 101, 127), 270805: (1.65, 1.03, 19, 47), 5007: (.48, -1.11, 107, 137),
    2008: (-1.73, .68, 8, 15, 25),  # Gloucester Road exit
    # Allow the Kennedy Road ramp to climb over the short exit lane below it.
    968: (5.32, -2.12, 46, None), 177: (5.32, -2.12, 0, 1, 25), 2511: (5.32, -2.12, 0, 1, 13),
    1736: (-5.5, .6, 0, 1, 23), 2316: (-1.5, -1.1, 16, 24, 41), 273143: (0, -3.3, 16, 32, 48),
    364: (1.36, .53, 8, 12, 23), 5330: (-.55, -.43, 6, 11, 19),
    1180: (-2.5, 1.4, 16, None), 4722: (-2.5, 1.4, 0, 1, 19), 3867: (-2.5, 1.4, 0, 1, 19),
    4993: (-2.5, 1.4, 0, 1, 19), 4990: (.45, 3.4, 11, None),
    3719: (2.5, -1, 30, 60, 110), 4382: (.55, .95, 64, 72), 5396: (0, -1.4, 8, 19, 32),
    371: (.5, 0, 28, 74, 105), 376: (-1, -1.3, 0, 15, 53),  # merge at Victoria Park Road
    4991: (-4, 0, 80, None), 64842: (-4, 0, 0, 4, 27),  # off-ramp towards Upper Albert Road
    4725: (-.18, .065, 4, 6, 19),  # centre the Marsh Road flyover between the surface lanes
    3706: (-.66, -.2, 49, 54, 82),  # Arsenal Street
    5325: (.75, 0, 9, 67, 98), 5367: (-.75, 0, 106, 144, 178),  # Fleming Road
    4286: (-3.3, -.8, 10, 15, 46),  # ease the hairpin from Peak Road onto Bluff Path
    4216: (1.1, -2.6, 20, 80), 2837: (-1.6, 2.9, 28, 124),  # King's Road beneath Kornhill Road Flyover
    543: (2.6, 0, 43, 126),  # Ocean Park Road
    4801: (1.9, -.6, 52, 243),  # Wong Nai Chung Gap Flyover above the racecourse
    5785: (-1.5, 3, 26, 63), 3228: (-2.6, 1.5, 10, 24),  # Magazine Gap Road
    1079: (-2, 2.4, 114, 165), 6175: (-1.7, -1.1, 13, 26),  # Pok Fu Lam Road
    63645: (-3.5, 0, 24, 55),  # Gough Hill Path
    5232: (-2.3, 2.35, 34, 112),  # Castle Road climbs over Conduit Road before turning onto Robinson Road
    4338: (-.2, .45, 12, 95),  # westbound out of the Connaught Road underpass
    261640: (1, -2.6, 151, 218), 261631: (-.65, 1.4, 306, 369),  # Man Po Street ramps
    5420: (-2, -5.5, 559, 624, 676), 5424: (-2.3, -6, 369, 453, 497),  # descend beside the wide Tin Hau road
    4523: (2.7, 0, 116, 175),  # eastern slip road
    2946: (-2.2, -2.6, 14, 41), 1473: (1.35, 1.9, 26, 41),  # racecourse fork
    2176: (2.9, -1, 45, 117), 5797: (-3.3, .6, 38, 127),  # part before the Wong Nai Chung Gap decks
    1064: (2, -2.7, 170, 222), 3546: (-.9, 1.35, 22, 53),
    163989: (0, -3.2, 30, 136), 163992: (1.3, 2.7, 42, 154),  # Wong Chuk Hang Road below the flyovers
    3711: (0, 3.5, 68, 223), 5259: (-1.5, -3.1, 63, 222),
    5377: (0, -2.25, 13, 47), 4737: (.5, 2.15, 12, 49),  # Wan Chai Interchange
    2807: (-1.6, -2.7, 42, 104), 484: (.6, 2.7, 85, 202), 2868: (-.3, -1.85, 85, 162),
    5118: (-2.55, 3.15, 55, None), 5380: (-2.55, 3.15, 0, 35, 68), 3921: (-.45, -1.3, 64, 101),
    1062: (2.5, 1.65, 41, 72, 128), 4295: (2.3, 1.6, 36, 79, 132),  # Wong Nai Chung Gap
    5720: (2.35, 2, 43, 100), 5368: (-3.15, 1.25, 35, 124),
    111649: (2.4, 0, 48, 127), 111651: (2.1, 0, 135, 289),  # Canal Road between the two slip roads
    111652: (2.45, 0, 85, None), 111650: (2.45, 0, 0, 133), 4973: (-.75, 0, 120, 259), 5288: (-2, 0, 131, 210),
    2978: (-3.05, 1.15, 11, None), 1055: (-3.05, 1.15, 0, 18, 53),  # Moreton Terrace
    3604: (-1.6, .75, 246, 298, 339), 5065: (-1.05, .7, 0, 46, 76), 4560: (-1.05, .7, 24, None),
    5038: (2, -2.5, 45, None), 5636: (2, -2.5, 0, 13),
    63643: (0, -1.15, 71, 83, 119), 1067: (2.2, 0, 29, 45, 84),  # Peak Road beside Gough Hill Path
    4495: (0, 2.25, 0, 16, 49),  # cul-de-sac on Fung Wong Terrace
    5639: (0, -1.5, 18, 22), 5372: (6, -6, 18, 33, 70),  # May Road over Old Peak Road
    2065: (1.55, 0, 10, 25), 75: (0, -5, 0, 1, 19),
    577: (-4.55, .4, 13, 35), 3989: (.7, -3.1, 12, 18), 4726: (3.5, 2.9, 70, 95),  # Upper Albert Road
    3523: (0, -4, 22, 57), 745: (1.3, -3.5, 12, 35),
    4845: (4, .5, 0, 2, 21), 1458: (4, .5, 0, 2, 21), 256: (4, .5, 15, None),  # Chi Fu Road
    4718: (1.5, -7, 168, None), 4378: (1.5, -7, 0, 0, 18), 1867: (3, 0, 48, 75),
    3027: (1, -2.2, 13, 47), 5253: (-.9, 1.8, 15, 31),  # Magazine Gap Road
    664: (3, 0, 20, None), 1207: (3, 0, 0, 4), 1480: (3, 0, 0, 6),  # Aberdeen waterfront
    2324: (-3, 0, 0, 36), 4143: (-3, 0, 55, None), 1267: (-3, 0, 21, None),
    1633: (3, -5, 57, 104), 3362: (3, -5, 57, 108),  # Victoria Park Road
    1868: (1.45, -1.96, 32, 72, 89), 5254: (0, -1.35, 20, 91), 5200: (0, 1, 20, 95),
    189: (-2.6, -6.4, 31, 48, 75), 981: (-3.5, -3.2, 22, 45, 59), 466: (-4, -4, 49, 96),
    106817: (0, -3.5, 30, None), 107165: (0, -3.5, 0, 33, 70),  # Yau Ma Tei
    277106: (0, -2.1, 113, 157),  # Lam Tin
}
# The shoulder of each pair meets within a kerb. The full lane and bus envelope are checked in Godot.
SHOULDERS = {(261, 305), (323, 2054), (523, 3559), (841, 10337), (929, 5062), (1213, 1325),
             (1383, 2579), (1563, 2472), (1693, 1694), (1841, 2526), (2054, 2079), (4773, 4837), (4783, 4792)}
PROMENADES = (sh.box(-5350, 340, -2400, 1650), sh.box(2050, 0, 6500, 1610), sh.box(-2860, 5070, -255, 5600))


def harbour_ids():
    return {p["source_id"]: int(p["ROUTE_ID"]) for p in
            (f["properties"] for f in json.loads((ground.DATA / "cross-harbour-source.geojson").read_bytes())["features"])}


# Index and height of the end where each existing harbour street meets a new ramp.
RAMP_ENDS = {
    4280: (0, -4.3), 1301: (-1, -4.3), 1063: (-1, -4.3), 261761: (0, -4.3),
    2193: (-1, -4.3), 164690: (0, -4.3), 2875: (-1, -4.3),  # Connaught Road Central
    3211: (-1, 2.94), 4060: (-1, 2.7), 451: (0, 2.25), 112219: (-1, 1.85),
    5149: (-1, 2.45), 5170: (0, 2.45),
}
APPROACHES = (*RAMP_ENDS, 27, 1442, 3080, 2464, 5334, 5781, 936, 442, 2119)


def fit_approaches(roads):
    """Give the old painted streets pavement through their new grades."""
    # Round the fork so the bus clears the outer wall as it comes out of the westbound bore.
    xy = sh.get_coordinates(roads[1063].line)
    d = np.linalg.norm(xy-xy[-1], axis=1)
    tangent = xy[-1] - d[:, None] * [.735, .678]
    xy += (tangent-xy) * ground.feather((30-d)/26)[:, None]
    roads[1063].line = LineString(np.round(xy, 4))
    # Ease into the 8.2% ramp over 8 m. Leave the rest of the street on the harbour ground.
    for i, (end, target) in RAMP_ENDS.items():
        xy = sh.get_coordinates(roads[i].line)
        station = np.r_[0., np.cumsum(np.linalg.norm(np.diff(xy, axis=0), axis=1))]
        distance = station if end == 0 else station[-1]-station
        run = np.maximum(abs(target)/.082 + 4 - distance, 0)
        height = np.sign(target) * .082 * np.where(run < 8, run**2/16, run-4)
        roads[i].line = LineString(np.column_stack((xy, np.round(height, 4))))
    for i in APPROACHES:
        roads[i].width = 4.25
    # Extend the foot of the Fleming Road flyover into the short arm shared by both ramps.
    xy = sh.get_coordinates(roads[27].line)
    xy[0] += [.685, 2.96]
    roads[27].line = LineString(np.column_stack((xy, [.225, .152, .012, 0])))
    xy = sh.get_coordinates(roads[1442].line)
    d = np.linalg.norm(xy-xy[-1], axis=1)
    xy += ground.feather(1-d/18)[:, None]*[.685, 2.96]
    height = np.interp(d, [0, 4, 8, 13, 33, 42], [.225, .365, .495, .595, .1, 0])
    roads[1442].line = LineString(np.round(np.column_stack((xy, height)), 4))
    # Give the branches under the Garden Road flyover a common crossfall through the fork.
    for i in (3080, 2464, 5334, 5781, 936):
        xy = sh.get_coordinates(roads[i].line)
        if i in (3080, 2464):
            roads[i].width = 3.95
            d = np.linalg.norm(xy-[-1015, 1713], axis=1)
            shift = (.42 if i == 3080 else -.53)*ground.feather(1-d/15)
            xy[:, 1] += shift
            if i == 2464:
                xy[:, 1] -= shift[-1]*ground.feather(1-np.linalg.norm(xy-xy[-1], axis=1)/8)
            xy = np.round(xy, 4)
        d = (xy-[-1008, 1717]) @ [.86, .51]
        if i == 5781:
            d = np.linalg.norm(xy-xy[-1], axis=1)-8.5
        rise = [0, .07, .31, .33, .26, .11, 0, 0]
        height = np.interp(d, [-22, -17, -11, -7, -3, 2, 9, 12], rise)
        if i in (2464, 5781):
            height[-1] = .327
        roads[i].line = LineString(np.column_stack((xy, np.round(height, 4))))


def harbour_road_exit(roads):
    """Fit the short slip road between the Gloucester Road deck and Harbour Road."""
    for i in (442, 2119, 1598, 4730):
        xyz = sh.get_coordinates(roads[i].line, include_z=True)
        if i == 442:
            # Leave room for the exit as it comes off the higher carriageway.
            reach = np.linalg.norm(xyz[:, :2]-xyz[0, :2], axis=1)
            blend = ground.feather(np.minimum(reach/12, (41-reach)/23))
            xyz[:, :2] += blend[:, None]*[-3.2, 2.25]
        d = np.r_[0., np.cumsum(np.linalg.norm(np.diff(xyz[:, :2], axis=0), axis=1))]
        if i == 442:
            xyz[:, 2] = np.interp(d, [0, 4, 9, 14, 57, 63], [3.32, 3.41, 3.49, 3.385, .17, 0])
        elif i == 2119:
            # Rise from street level to 3.32 m, easing into the fork at 1.9%.
            grade = (3.32-4*.019)/(d[-1]-8)
            xyz[:, 2] = grade*(d-4+np.maximum(8-d, 0)**2/16) - (grade-.019)*np.maximum(8-d[-1]+d, 0)**2/16
        elif i == 1598:
            xyz[:, 2] = np.interp(d[-1]-d, [0, 4, 8, 12, 26, 31, 36],
                                  [4.98, 4.92, 4.858, 4.889, 6.02, 6.3, xyz[0, 2]])
        else:
            xyz[:, 2] = 7-2.02*ground.feather(1-d/42)
        roads[i].line = LineString(np.round(xyz, 4))


def harbour_roads(harbour):
    """The existing Central to Causeway Bay streets, including the ones keyed by KML placemark."""
    keys = harbour_ids()
    ways = ground.read("drive-directions")["directions"]
    roads = {keys[r["id"]]: network.Kept(network.points_line(r["points"]), r["width"],
                                         -1 if r["tunnel"] else r["source_level"], r["elevated"], ways.get(r["id"]))
             for r in harbour["roads"] if max(p[2] for p in r["points"]) > 350}
    # Harbour Drive is only 6.6 m long. Finish the descent from Tonnochy Road
    # before its junction, so both carriageways of Harbour Road meet it at grade.
    ramp = roads[5183]
    xy = sh.get_coordinates(ramp.line)
    station = np.r_[0., np.cumsum(np.linalg.norm(np.diff(xy, axis=0), axis=1))]
    run = station[-1]-9  # first 5 m level through the fork, last 4 m through the junction
    d = np.clip(station-5, 0, run)
    # Ramp up to a steady grade over 8 m, then ease back to level over the last 8 m.
    fall = d-4 + (np.maximum(8-d, 0)**2 - np.maximum(d+8-run, 0)**2)/16
    height = ramp.line.coords[0][2] * (1-fall/(run-8))
    ramp.line = LineString(np.column_stack((xy, np.round(height, 4))))
    roads[5246].line = sh.force_3d(sh.force_2d(roads[5246].line))
    # Marsh Road crosses all three branches of the Gloucester Road deck.
    # Ease their common crown down together, leaving the ends at their original levels.
    for i in (4732, 4733, 4735):
        xyz = sh.get_coordinates(roads[i].line, include_z=True)
        # Take the full 19 m back up to the east fork, where the two lanes share a shoulder.
        x = xyz[:, 0]
        xyz[:, 2] -= .58 * ground.feather(np.minimum((x-676)/13, (724-x)/19))
        roads[i].line = LineString(np.round(xyz, 4))
    fit_approaches(roads)
    harbour_road_exit(roads)
    # The flat harbour atlas paints a 12 m strip here, shoulders included.
    # Reserve the travelled lanes for the through road and fit the slip roads in the median.
    for width, ids in ((6.5, (239, 322, 916, 936, 1184, 2443, 2724, 2810, 2943, 3539, 3721, 3835, 4194, 5659, 5728, 5774)),
                       (6.55, (4134,)), (6.8, (744, 1419, 2318, 3190, 3687)),
                       (9.5, (2789, 3547, 5608)), (10, (2880, 115562, 798, 115564)),
                       (8.5, (1465, 1863, 2311, 2680, 3923, 4056, 112232))):
        for i in ids:
            roads[i].width = width
    return roads


def landing_roads(roads, links):
    """Fit the far ends of the crossings against the existing streets in West Kowloon and Lam Tin."""
    index = sh.STRtree([LineString(points) for i, name, *_, points in roads if i in links or "HARBOUR CROSSING" in name])
    city = network.kowloon_roads()
    levels = {r[0]: r[4] for r in ground.read("sai-kung-source")["roads"]}
    for r in ground.read("sai-kung")["roads"]:
        city[r["id"]] = network.Kept(network.points_line(r["points"]), r["width"], levels[r["id"]], r["deck"], int(r["one_way"]))
    return {i: r for i, r in city.items() if r.line.bounds[1] < 0 and index.query(r.line, predicate="dwithin", distance=75).size}


def alignment(points, dx, dz, start, end, finish=None):
    line = LineString(points)
    station = np.unique(np.r_[0, np.cumsum(np.linalg.norm(np.diff(points, axis=0), axis=1)), np.arange(0, line.length, 5)])
    positions = sh.get_coordinates(sh.line_interpolate_point(line, station))
    finish = finish or line.length
    rise = station/start if start else 1
    fall = (finish-station)/(finish-end) if end is not None else 1
    share = ground.feather(np.minimum(rise, fall))
    return LineString(np.round(positions + share[:, None]*[dx, dz], 3))


def alignments(roads):
    lines = {r[0]: alignment(r[5], *OFFSETS[r[0]]) for r in roads if r[0] in OFFSETS}

    # A few of the ramps need room on both bends. Taper the second adjustment
    # along the new alignment and keep the ends in step with each connecting arm.
    def shift(i, *offset):
        lines[i] = alignment(sh.get_coordinates(lines[i]), *offset)

    lines[2840] = LineString(next(r[5] for r in roads if r[0] == 2840))
    # Keep a straight run out of the estate before turning over Magazine Gap Road.
    exit_points = next(r[5] for r in roads if r[0] == 2178)
    lines[2178] = alignment(exit_points[:1] + exit_points[3:], 0, 5, 92, 190)
    shift(5372, 1.6, 0, 23, 34, 64)
    for i in (5372, 2065):
        shift(i, 0, -5, 0, 1, 19)
    shift(75, 0, 5.5, lines[75].length-17, None)
    shift(2840, 0, 5.5, lines[2840].length-40, None)
    shift(5639, 0, 5.5, 0, 3, 27)
    shift(4338, .57, -1.12, 18, 68, 110)
    shift(1867, 1.5, -7, 0, 0, 25)
    shift(1867, 5, 0, 16, 34, 57)
    shift(4378, -1.8, 0, 8, 14)
    shift(1867, 1.25, 0, 10, 14, 30)
    # Separate the portals and keep the same offset on the first metres of the open cut.
    shift(5200, 0, .65, 115, None)
    shift(1868, 0, .65, 0, 2, 24)
    shift(5254, 0, -.65, 102, None)
    shift(4338, 0, -.65, 0, 2, 24)
    shift(3719, 0, 1.1, 159, 167, 200)
    shift(5325, .8, .1, 6, 13, 39)
    shift(5325, .685, 2.96, 0, 1, 22)
    shift(5367, .685, 2.96, 174, None)
    shift(5367, -.32, .06, 126, 154, 171)
    shift(5007, .33, -.59, 142, 149)
    shift(5007, 0, .37, 153, 156)
    # Separate the two Cotton Tree Drive forks before the ramp from Kennedy Road merges.
    shift(177, -5.5, .6, 21, None)
    shift(2316, -5.5, .6, 25, None)
    shift(2511, 1.42, 1.14, 7, 9, 18)
    shift(177, 0, -.61, 9, 21, 38)
    shift(2316, 3.3, .1, 18, 29, 46)
    shift(2316, .45, 3.4, 0, 1, 16)
    shift(1180, .45, 3.4, 0, 1, 17)
    shift(2316, .35, -1.1, 16, 27, 42)
    shift(2316, -.24, .22, 21, 34, 45)
    # Move the shared stop line back on all three arms to ease the start of the climb.
    for i in (1180, 2316):
        shift(i, .5, .55, 0, 1, 16)
    shift(4990, .5, .55, 11, None)
    shift(371, -1, -1.3, 295, None)
    # Give the paired ramps a longer descent to the Gloucester Road carriageways.
    shift(1633, 8, -3, 97, 121, 157)
    shift(3362, 8, -3, 104, 128, 164)
    # Round the last bend in Tramway Lane between the two Cotton Tree Drive ramps.
    lane = LineString(next(r[5] for r in roads if r[0] == 5617)).segmentize(2)
    xy = sh.get_coordinates(lane)
    station = np.r_[0., np.cumsum(np.linalg.norm(np.diff(xy, axis=0), axis=1))]
    xy[:, 1] += 3.7 * ground.feather((station-74)/27) * ground.feather((station[-1]-station)/20)
    lines[5617] = LineString(np.round(xy, 3))
    # Open the two compact roundabouts to the turning radius of the double-decker.
    # Apply the same shift to the ends of the approach roads, tapering out over 30 m.
    for centre, extra, ids in [((4356.7, 7790.5), 3.4, {2209, 3624, 4944, 4346, 3813, 4373}),
                               ((8147, 7216.5), 1.9, {5745, 3455, 258, 2648, 2165, 5628})]:
        for i, *_, points in roads:
            if i in ids:
                xy = sh.get_coordinates(LineString(points).segmentize(4))
                delta = xy - centre
                radius = np.linalg.norm(delta, axis=1)
                move = extra*ground.feather((39-radius)/30)
                lines[i] = LineString(np.round(xy + delta*(move/radius)[:, None], 3))
    # Keep both surveyed entrances to the small loop by Victoria Park Road.
    # The private car needs a wider arc between them to turn without reversing.
    first, last = np.array(next(r[5] for r in roads if r[0] == 260051))[[0, -1]]
    axis = (first-last)/2
    side = np.array([-axis[1], axis[0]]) / np.linalg.norm(axis)
    for i, offset, radius in ((260051, 0., 4.25), (260116, np.pi, 3.15)):
        arc = np.linspace(0, np.pi, 25)[:, None] + offset
        circle = (first+last)/2 + np.cos(arc)*axis + np.sin(arc)*radius*side
        lines[i] = LineString(np.round(circle, 3))
    # Open the hairpins at the Fenwick Street access loop. Keep both junctions on
    # each slip road and run a tangent to a 5.4 m turn at the loop.
    for i, entry in ((263049, True), (263051, False)):
        drive = next(r[5] for r in roads if r[0] == i)
        radius = 5.4
        centre = np.array(drive[-1 if entry else 0]) - [0, radius]
        dx, dz = drive[0 if entry else -1] - centre
        angle = np.arctan2(dz, dx)
        half = np.arccos(radius/np.hypot(dx, dz))
        arc = np.linspace(angle-half, -1.5*np.pi, 40) if entry else np.linspace(np.pi/2, angle+half, 14)
        curve = centre + radius*np.column_stack((np.cos(arc), np.sin(arc)))
        points = np.vstack((drive[0], curve)) if entry else np.vstack((curve, drive[-1]))
        lines[i] = LineString(np.round(points, 3))
    # The two arms of the driveway below Repulse Bay Road overlap at the usual
    # street width. Keep the two ends and round both bends for the private car.
    drive = next(r[5] for r in roads if r[0] == 398)
    arc = np.radians(np.linspace(91, 282, 43))
    turn = [1940.5, 6506.65] + 5.4*np.column_stack((np.cos(arc), np.sin(arc)))
    arc = np.radians(np.linspace(102, 4, 23))
    upper = [1965.9, 6501] + 5.6*np.column_stack((np.cos(arc), np.sin(arc)))
    lines[398] = LineString(np.round(np.vstack((drive[0], turn, upper, drive[-1])), 3))
    # The driveway off MacDonnell Road folds back on itself. Allow a car to turn on a
    # 5.4 m radius while keeping the entrance, the cul-de-sac and the tower clear.
    drive = next(r[5] for r in roads if r[0] == 1916)
    arc = np.radians(np.linspace(72, -119, 43))
    bend = [-1081.2, 2178.2] + 5.4*np.column_stack((np.cos(arc), np.sin(arc)))
    lines[1916] = LineString(np.round(np.vstack((drive[:8], bend, drive[16:])), 3))
    # Hung Hing Road doubles back over the tunnel. Join the approach to the turning circle
    # at both tangents, keeping the surveyed mouth and staying within 3.5 m of the TD line.
    mouth = next(r[5][0] for r in roads if r[0] == 5012)
    centre, radius = np.array([1102, 1255.42]), 8.5
    dx, dz = centre-mouth
    half = np.arccos(-radius/np.hypot(dx, dz))
    arc = np.arctan2(dz, dx) + np.linspace(-half, half, 61)
    circle = centre + radius*np.column_stack((np.cos(arc), np.sin(arc)))
    lines[5012] = LineString(np.round(np.vstack((mouth, circle, mouth)), 3))
    return lines


def fit_widths(net, widths):
    net.width.update(widths)
    # The slip roads pass between two wider roads. Give them one lane apiece.
    net.width.update(dict.fromkeys((4516, 4523, 4645, 1473, 2521, 3612, 6194, 5380, 5318, 5216, 3921, 5342, 2807, 5686,
                                    466, 981, 1633, 1867, 3362, 4080, 4673, 4886, 5202, 5777, 6164, 64209,
                                    106817, 107165, 280684, 284591), 5.1))
    net.width.update(dict.fromkeys((4737, 5636, 4636, 5181, 63834), 4.9))
    net.width.update(dict.fromkeys((*FLYOVERS, 427, 5038), 3.95))
    net.width.update(dict.fromkeys((111649, 111650, 111651, 111652, 4973, 5288), 3.9))
    net.width.update(dict.fromkeys((1152, 1752, 1762, 4378, 4718), 5.9))
    net.width.update(dict.fromkeys((1868, 4338, 3027, 5253, 5261), 3.95))
    net.width.update({664: 5.7, 2324: 5.7, 4143: 5.8, 827: 4.3, 2892: 4.3, 2346: 4.8, 3483: 4.8})
    net.width.update({577: 3.9, 3750: 4.25, 4906: 4.9})
    net.width.update({5420: 5., 5424: 5., 5200: 4.4, 5254: 4.4})
    net.width.update(dict.fromkeys(RAMPS, 4.25))
    net.width.update(dict.fromkeys((177, 2511, 3867, 4726, 4993, 5330, 273143), 3.95))
    net.width.update({364: 4.25, 1180: 6.25, 2316: 4.05, 4722: 4.4, 4990: 7.4, 5432: 7.7})
    net.width.update(dict.fromkeys((766, 3916, 164681), 4.25))
    net.width.update({5278: 3.9, 5364: 3.9, 1390: 7.4, 58: 7.4, 4725: 4.9, 106934: 4.45})
    net.width.update(dict.fromkeys((5617, 2178, 398, 263049, 263051), 5.8))
    # Use the full turning circles for a double-decker at Stanley Gap, Stubbs Road and Shek O, and
    # the junction aprons at the foot of Bluff Path and Gough Hill Road.
    net.width.update({2209: 8.4, 3624: 8.4, 4944: 8.4, 5745: 8.4, 3455: 8.4, 258: 8.4,
                      2123: 9.4, 4491: 10, 4488: 10, 4110: 10.8, 260229: 10.8, 283571: 10.8})
    # Both halves of the turning circle near Victoria Park Road.
    net.width.update({260051: 6.8, 260116: 5.8})


def fit_crossing_heights(net):
    # The estate exit runs on an embankment except for its bridge over Magazine Gap Road.
    net.level[2178] = 1
    net.tier[net.owner == 2178] = 1
    # The West Kowloon Highway lanes diverge on a slope. Follow the inside of the
    # retained deck while the left front corner of the bus still reaches across it.
    retained = net.area.kept[106935].line
    for v, drop in zip(net.paths[106934][1:4], (.025, .065, .075)):
        net.anchors[v] = round(retained.interpolate(retained.project(sh.Point(net.xy[v]))).z, 4) - drop
    # Jordan Road is baked later with Kowloon. Reserve its two decks over the
    # West Kowloon Highway cut, including the rising branch at Yau Ma Tei.
    for i, start, end, ceiling in ((106932, 142, 170, -4.9), (106933, 287, 316, -6.35)):
        station = net.station[i]
        net.high[net.paths[i][(station >= start) & (station <= end)]] = ceiling
    # Follow the Sai Kung deck through the merge west of Lam Tin Interchange.
    retained = net.area.kept[277145].line
    net.apron[277106][-5:] = np.inf
    for v in net.paths[277106][net.station[277106] > 151]:
        net.anchors[v] = retained.interpolate(retained.project(sh.Point(net.xy[v]))).z
    # These bores pass under the harbour. Only the open approaches should stay above the water.
    for i in (491, 732, 1912, 101734, 101735, 106784, 106785):
        path, station = net.paths[i], net.station[i]
        net.water[path] = np.nan
        reach = np.minimum(station, station[-1]-station)
        net.high[path[reach >= 210]] = -11
        net.high[path[reach >= 510]] = -24
    # Keep both Western Harbour tubes covered under the paths and trees of West Kowloon Art Park.
    for i in (106784, 106785):
        station = net.station[i]
        inland = station[-1]-station if i == 106784 else station
        at = net.paths[i][(inland >= 39) & (inland <= 112)]
        net.high[at] = np.minimum(net.high[at], -6.65)
    # Hold the last 80 m of the Wan Chai exit flush with the retained Expo Drive carriageway.
    net.anchors.update(dict.fromkeys(net.paths[261748][-21:], 0.))
    # Keep the roof underground where the two westbound branches come together below Central.
    for i in (261657, 263308):
        net.high[net.paths[i]] = -6.1
    # The retained harbour seawall extends to -2.2 m. Take the lining below its foot at
    # all three crossings, including the westbound branch from Tin Hau.
    for i, start, end in ((261716, 182, 222), (261716, 1338, 1378), (263312, 370, 410)):
        station = net.station[i]
        at = net.paths[i][(station >= start) & (station <= end)]
        net.high[at] = np.minimum(net.high[at], -8.4)
    # Keep both sides of each mouth covered until the ramp has cleared the last cross street.
    for i in (5200, 5254):
        net.high[net.paths[i][-6:]] = -6.
        net.high[net.paths[i][-1]] = -6.1
    net.high[net.paths[261650][-1]] = net.high[net.paths[261652][-1]] = -5.92
    net.high[net.paths[261748][46]] = -5.86
    # Carry the flyovers above parallel streets between crossings. The level in the survey
    # records which road is on top, so give each deck a minimum height over the relevant stretch.
    for i, start, end, height in (
        (5209, 120, 588, 11.), (5395, 0, 412, 10.5), (5395, 0, 120, 11.7),  # Sai Ying Pun
        (3578, 152, 331, 12.5), (1264, 0, 70, 11.2), (2205, 0, 850, 10.), (2205, 500, 848, 12.5),
        (1061, 4, 276, 10.8), (5229, 100, 220, 10.8), (4292, 143, 279, 8.6),
        (261634, 0, 161, .05), (261635, 0, 133, .05),  # stay above the waterfront before the descent
        (5420, 190, 400, 5.6), (5424, 25, 207, 5.6),  # Tin Hau
        (4930, 151, 456, 8.), (163991, 128, 454, 8.),  # Wong Chuk Hang
        (4771, 0, 226, 12.7), (278563, 0, 226, 12.7), (4781, 560, 683, 10.),  # Happy Valley
        (106815, 170, 280, 7.), (106817, 0, 50, 6.5),  # Yau Ma Tei
        (827, 70, 195, 8.5), (2892, 2, 145, 8.5),  # Aberdeen Praya Road
        (3719, 72, 155, 6.25), (3719, 155, 161, 6.1),  # Harcourt Road median
    ):
        station = net.station[i]
        at = net.paths[i][(station >= start) & (station <= end)]
        net.low[at] = np.maximum(net.low[at], height)
    # Above the retained Cross-Harbour Tunnel mouth, hold Hung Hing Road over both tubes, then
    # bring the approach back to street level. The original map brings the tunnel up too soon.
    loop, approach = net.paths[5012], net.paths[1900]
    net.low[approach[:5]] = net.desired[loop] = 6.55
    net.low[loop] = 6.67  # clear the lintel of the retained portal
    net.desired[approach] = .35
    # Meet the side of the 12 m Hung Hing Road deck at its height before the bend.
    bend = net.paths[1434][-4:]
    net.anchors.update(dict.fromkeys(bend, net.anchors[bend[-1]]))
    # Carry the level apron of Wellington Street past the bus nose before Wyndham Street climbs.
    net.anchors.update(dict.fromkeys(net.paths[4108][5:8], 0.))
    net.anchors.update(dict.fromkeys(net.paths[5393][:4], 0.))


def fit_junctions(net):
    """Set apron distances in metres. An infinite distance allows the full road grade."""
    # At these closely spaced hillside and flyover junctions the slope has to run through the fork.
    for i in (40, 256, 261, 262, 305, 1213, 1325, 1372, 1383, 1563, 1660, 1769, 1817, 1841, 1935, 2031, 2054,
              2079, 2258, 2346, 2526, 2551, 2576, 2579, 2946, 2978, 3027, 3228, 3483, 3793, 4845, 5150, 5208, 5639, 5725, 63834):
        net.apron[i][:] = np.inf
    # Carry the slope through the short approaches on either side of the three hill crossings.
    for i in (75, 577, 948, 1152, 1762, 2065, 3523, 3750, 3989, 4378, 4718, 4722, 4726, 4906, 5372, 63434):
        net.apron[i][:] = np.inf
    # Use up to 8.4% through the short approach roads, under the 8.5% bus limit.
    for i in (*RAMPS, *FLYOVERS, 58, 189, 466, 766, 827, 981, 1633, 1867, 1868, 2892, 3362, 3916, 4080, 4636, 4673, 4725,
              4886, 5164, 5165, 5181, 5200, 5202, 5261, 5777, 6164, 64209, 164681, 280684, 284591):
        net.apron[i][:] = np.inf
        net.grade[i] = .084
    net.apron[4214][:] = net.apron[106934][:5] = net.apron[3037][-9:] = np.inf
    net.grade[106934] = net.grade[3037] = .084
    net.apron[3027][:3] = 6, 10, 14  # turn out of the Estoril Court exit
    net.apron[5325][0] = net.apron[5367][-1] = 11.8
    net.apron[374][:3] = net.apron[270805][:3] = 10, 14, 18
    net.apron[5312][-1] = 14
    net.apron[2008][-1] = 15
    net.apron[3706][:3] = 10, 14, 19
    net.apron[1048][-3:] = 18, 14, 10
    net.apron[5010][:3] = 10, 14, 18
    # Ease the forks at both ends of the Victoria Park and Harcourt Road flyovers.
    net.apron[485][-2:] = 17, 12
    net.apron[3362][:2] = net.apron[1633][:2] = 12, 17
    net.apron[1633][-2:] = 13, 8
    net.apron[3362][-2:] = 15, 10
    net.apron[3719][-1] = 19
    net.apron[5278][:3] = net.apron[5364][:3] = 18, 16, 13
    net.apron[1817][:3] = 9, 13, 17
    # Cotton Tree Drive has two sets of stacked slip roads separated by a level stretch.
    net.apron[958][-3:] = 18, 13, 9
    net.apron[5003][-2:] = 15, 10
    net.apron[5360][:2] = 10, 17
    net.apron[63802][:2] = 12, 17
    net.apron[5360][-2:] = net.apron[368][-2:] = 18, 14
    net.apron[2448][:2] = 14, 18
    net.apron[1435][:3] = 14, 18, 21
    net.apron[4014][:2] = 17, 19
    net.apron[5396][-3:] = 18, 12, 7
    net.apron[4383][-2:] = net.apron[4382][-2:] = 17, 12
    net.apron[4381][:2] = net.apron[5393][:2] = 11, 16
    net.apron[4383][0] = 11
    # The turn onto Kennedy Road sits between the uphill and downhill arms of the same flyover.
    for i in (177, 364, 968, 1180, 2316, 2511, 3867, 4722, 4990, 4993, 5330, 5432, 273143):
        net.apron[i][:] = np.inf
        net.grade[i] = .084 if i in (3867, 4722) else .082
    net.apron[1736][0] = net.apron[177][-1] = 19
    net.apron[968][-3:] = 19, 15, 11
    net.apron[177][0] = net.apron[2511][0] = 8
    net.apron[177][1] = 16.5
    net.apron[2511][-1] = 17.5
    net.apron[1180][:2] = net.apron[2316][:2] = 9, 14
    net.apron[1180][-2:] = 19, 8
    net.apron[2316][-3:] = 19, 14, 15
    net.apron[5330][:2] = 15, 16
    net.apron[5330][-1] = 8
    net.apron[273143][1] = 16
    net.apron[364][:4] = 12.5, 8.5, 13.5, 19
    net.apron[364][-2:] = 16, 11
    net.apron[5432][:2] = 10, 16
    net.apron[5432][-2:] = 13, 9
    net.apron[4990][:] = 11, 17, 13, 9
    net.apron[4993][:2] = 8, 19
    net.apron[4993][-2:] = 19.5, 9.25
    net.apron[4722][:2] = net.apron[3867][:2] = 11, 16
    net.apron[1736][-4:] = net.apron[4992][-4:] = 13, 10, 11, 13
    net.apron[5362][:3] = 13, 17, 21
    net.apron[5393][-2:] = net.apron[252][-2:] = 18, 15
    net.apron[5378][:2] = 15, 19
    net.apron[5378][-3:] = 19, 15, 11
    net.apron[2312][-2:] = 17, 13
    # Carry the descent through the Admiralty fork so a bus can straddle the change in slope.
    net.apron[4673][-1] = 18.8
    net.apron[466][-2:] = 16, 13.5
    net.apron[981][-3:] = 19, 13, 9
    net.apron[4636][-2:] = 20, 15.5


def fit_hillside_grades(net):
    net.apron[948][:3] = 12, 17, 21
    net.apron[63434][:2] = 13, 18
    net.apron[4906][0] = 14
    # Ease the turn at each end of May Road and the underpass on Chi Fu Road.
    net.apron[2065][:3] = 7, 7, 12
    net.apron[5372][:3] = 8.5, 13, 17
    net.apron[5372][-3:] = 19, 15, 11
    net.apron[75][:3] = 8.3, 13, 18
    net.apron[75][-3:] = 17.5, 12.75, 7.25
    net.apron[2840][-4:] = 16, 12, 7, 7
    net.apron[5639][:3] = 9, 15, 19.5
    net.apron[5639][-4:] = 20, 16, 12, 8
    net.apron[256][:3] = 10, 14, 18.75
    net.apron[3750][:2] = 13.5, 19
    net.apron[3750][-1] = 16
    net.apron[2346][0] = net.apron[3483][-1] = 17
    net.apron[63834][0] = 11.4
    # Both branches descend together as Chi Fu Road leaves Pok Fu Lam Road.
    net.apron[2031][:2] = 13, 18
    net.apron[5725][:2] = 10, 14
    net.apron[5725][-1] = 14.5
    net.apron[745][:4] = 12, 16, 20, 21
    net.apron[577][3] = 16
    net.apron[577][-3:] = 19, 14, 10
    net.apron[3989][:2] = 10, 15
    net.apron[4726][-3:] = 19, 15, 10
    # Ease the first or last span across the triangular paving at the hill junctions.
    for i in (1213, 1325, 2258, 1660, 305):
        net.apron[i][0] = 10
    net.apron[1372][0] = 12
    net.apron[2551][0] = 13
    # Ease both ends of Conduit Road where the steep climb meets the level forks.
    net.apron[5208][:3] = 9.5, 19, 21
    net.apron[5232][:5] = 12, 15, 19, 21, 21
    # The west junction shares its last two spans with the level access road.
    net.apron[5208][-4:] = 18, 14, 10, 7.5
    net.apron[5420][-1] = 12
    for i in (1935, 2054, 2079):
        net.apron[i][0] = 13
    net.apron[1935][-1] = 15
    # Spread the dip beside the Magazine Gap Road slip lane over the two spans on either side.
    net.apron[4963][-2:] = 15, 10
    net.apron[5253][:2] = 10, 15
    net.apron[4718][-3:] = 21, 17, 10
    net.apron[1867][:5] = 9, 10, 13, 17, 21
    net.apron[4378][:2] = 10, 15
    # Ease the slope onto Robinson Road and off the Castle Road junction at the top of the hill.
    net.apron[3228][-2:] = 17, 11
    # Ease the descent across the turning space at the east end of Robinson Road.
    net.apron[2526][-2:] = 12.5, 7
    net.apron[262][:2] = 10, 14
    net.apron[262][-1] = 16
    # Ease the drop onto both Sassoon Road decks while the rear axle is still on the level fork.
    net.apron[1383][:2] = 10, 15
    net.apron[2579][-2:] = 15, 10
    # The flyover off Magazine Gap Road descends through the fork into Garden Road.
    net.apron[2889][:6] = np.inf
    for i in (1841, 2889):
        s = net.station[i]
        near = s if i == 2889 else s[-1]-s
        taper = [.28, .5, 1]
        net.grade[i] *= np.interp((near[:-1]+near[1:])/2, [0, 6, 14], taper)
    # The short link from Robinson Road to Garden Road descends between two junctions.
    net.grade[40] = np.array([.038, .059, .051, .032])
    # Leave a little room for the final fit on the narrow climbs, and ease the sharp approaches
    # to the turns on Magazine Gap Road, Chi Fu Road and Robinson Road.
    for i in net.paths:
        if net.names[i] in LANES:
            net.grade[i] = .148
    net.grade[889] = .025
    for i in (577, 745, 948, 3523, 3750, 3989, 4338, 4726, 5253, 63434):
        net.grade[i] = .084
    # Limit the roll at the bend off Claymore Avenue before the descent into the Chi Fu underpass.
    net.grade[4845] = np.where(np.abs(net.station[4845][:-1] - 11) < 2, .061, .148)
    # May Road passes over Old Peak Road. Put the steeper climb beyond the switchback.
    net.grade[75] = .115
    net.grade[5372] = np.interp(net.station[5372][:-1], [0, 12, 21, 36, 45, 60, 116, 140],
                                [.086, .086, .073, .073, .095, .148, .148, .11])
    net.grade[2840] = np.interp(net.station[2840][:-1], [20, 40, 75, 96], [.148, .1, .1, .148])
    net.grade[3228] *= np.interp(net.station[3228][:-1], [0, 10], [.2, 1])
    for i, d in ((256, net.station[256][-1]-net.station[256]), (3793, net.station[3793])):
        net.grade[i] *= np.interp((d[:-1]+d[1:])/2, [0, 12], [.1, 1])


def adjust(net, widths):
    fit_widths(net, widths)
    fit_crossing_heights(net)
    fit_junctions(net)
    fit_hillside_grades(net)
    return ()


def local_streets(roads, through):
    """Fit smaller surface streets and access roads, including cul-de-sacs and covered entrances."""
    widths = {}
    for i, name, _, way, level, points in roads:
        # Keep the full turning circle at either end of the unnamed waterfront drive.
        if not name and points[0] == points[-1]:
            continue
        if i in through or level or name in {"ISLAND EASTERN CORRIDOR", "WAN CHAI INTERCHANGE"}:
            continue
        narrow = not name or name.endswith((" LANE", " PATH", " TERRACE"))
        widths[i] = (4.25 if way == 3 else 4.8) if narrow else (4.9 if way == 3 else 5.8)
    return widths


def area():
    survey = ground.pinned(PREFIX+"-source", SOURCES)
    harbour = ground.read("cross-harbour-runtime")
    land = shape(harbour["island_land"])
    lots = sh.STRtree([Polygon(b["rings"][0]) for b in ground.read("island-building-layout")["buildings"]])
    sh.prepare(land)

    def include(i, name, _, way, level, points):
        line = LineString(points)
        if land.covers(line) and not (name and level == 0 and line.distance(land.boundary) < 95):
            return False
        return not lots.query(line, predicate="dwithin", distance=3.7).size

    # Classify local streets against the through network outside the old city. A road ending
    # inside a building or the waterfront atlas still belongs in the map, at a narrower width.
    roads = survey["roads"]
    landings = set().union(*survey["links"].values())
    retained = harbour_roads(harbour) | landing_roads(roads, landings)
    surface = network.Area(survey | {"roads": [r for r in roads if include(*r)]}, retained, start=1082)
    traffic = network.Traffic(surface)
    through = traffic.lines.keys() - traffic.without_round_trip()
    # Keep both lanes of the bypass and expressway approaches, including their unnamed links.
    through.update({372, 1817, 3910, 4522, 4529, 4530, 4554, 5022, 5063, 5134, 5238, 63438, 164833, 164851,
                    261633, 261634, 261635, 261642, 261655, 261658, 261665, 261670, 261672, 261750, 261758,
                    262803, 262805, 262806, 262807, 266505, 268706, 275584, 279523, 280683, 280685, 280703})
    # Use local widths on the short forks around Shing Sai Road, May Road and Aberdeen Main Road.
    through.difference_update({160, 458, 524, 817, 1444, 1469, 1661, 1860, 2065, 2436, 2484, 2932, 3121,
                               3594, 4581, 4647, 4970, 4971, 5050, 5157, 5701, 6161, 6162, 6163, 269503})
    through.update(landings)
    district = network.Area(
        survey, retained, start=surface.start, drives=DRIVES, lanes=LANES,
        fixed_lanes=True, bend=.036, loose=251, twins=frozenset({"WONG NAI CHUNG GAP ROAD", "GOUGH HILL PATH", "POK FU LAM ROAD"}))
    district.adjust = partial(adjust, widths=local_streets(roads, through))
    district.alignments = alignments(roads)
    for row in survey["roads"]:
        if row[0] in (1900, 5012):
            row[4] = 1  # Hung Hing Road approach and turnaround need a deck above the tunnel.
        if row[0] == 2178:
            row[4] = 0  # build a bridge only where the estate road crosses the street below
        if row[0] in (164833, 164851, 261655, 262805, 262806, 262807, 261670):
            row[4] = 0  # open approaches to the tunnel, level with the streets they meet.
    return district


def arcades(roads):
    """Retain the upper floors where streets or open ramps pass through a waterfront building."""
    paths = [network.points_line(r["points"]) for r in roads]
    radius = [r["width"]/2 for r in roads]
    lanes = sh.STRtree([sh.force_2d(line).buffer(half+.2) for line, half in zip(paths, radius)])
    result = []
    for building in ground.read("island-building-layout")["buildings"]:
        outline, *courts = building["rings"]
        lot = Polygon(outline, courts)
        near = {}
        for i in lanes.query(lot, predicate="intersects"):
            # Include the sample on either side of the lot. Low roofs can stay under a flyover.
            levels = [y for x, z, y in paths[i].coords
                      if lot.distance(sh.Point(x, z)) < radius[i]+.2+network.MAX_SAMPLE]
            if min(levels) < building["height"]+.65:
                near[i] = max(levels)
        # A building over a deep bore needs no change. At a portal, cut the supports along the
        # whole run so the end face cannot project back across the lane inside the first lined span.
        if not near or max(near.values()) <= -network.LINING:
            continue
        top = max(near.values())
        cut = sh.union_all([sh.force_2d(paths[i]).buffer(radius[i]+.65) for i in near])
        walls = [[list(ring.coords)[:-1] for ring in (part.exterior, *part.interiors)]
                 for part in polygon_parts(lot.difference(cut), .5)]
        if not walls:
            raise ValueError(f"Street leaves no supports under building {building['id']}")
        result.append(dict(center=building["center"], ceiling=round(top+network.LINING, 3), walls=walls))
    return result


def street_obstacles(roads, kept):
    lanes = [sh.force_2d(network.points_line(r["points"])).buffer(r["width"]/2) for r in roads]
    lanes += [sh.force_2d(r.line).buffer(r.width/2) for r in kept.values()]
    lots = [Polygon(b["rings"][0]) for b in ground.read("island-building-layout")["buildings"]]
    return sh.STRtree(lanes + lots + shore_tiles(ground.island()))


def traffic_islands(roads, obstacles):
    """Flat, clockwise turning circles, including rings made up of several TD sections."""
    arcs = [r for r in roads if r["one_way"] and not (r["deck"] or r["tunnel"] or r.get("bridges"))]
    index = sh.STRtree([network.points_line(r["points"]) for r in arcs])
    result = []
    for area in sh.get_parts(sh.polygonize(index.geometries)):
        if area.interiors or area.length > 135:
            continue
        members = index.query(area.exterior, predicate="covers")
        ring = sh.line_merge(sh.multilinestrings(index.geometries[members]), directed=True)
        # World Z points south, so a clockwise turn has positive signed area in (X, Z).
        if not sh.is_ring(ring) or not sh.is_ccw(ring):
            continue
        widths = {arcs[i]["width"] for i in members}
        points = sh.get_coordinates(ring, include_z=True)
        if len(widths) != 1 or np.ptp(points[:, 2]) > .03:
            continue
        half = widths.pop()/2
        centre = area.centroid
        near = centre.distance(ring)
        far = np.max(np.linalg.norm(points[:, :2] - centre.coords[0], axis=1))
        # Leave a shoulder inside the running lane. The low stone apron tucks under
        # the asphalt, even at the furthest point of a slightly irregular circle.
        radius, apron = near-half-.35, far-half+.35
        if radius < .75 or apron > near-.2 or obstacles.query(centre, predicate="dwithin", distance=radius+.15).size:
            continue
        result.append([round(v, 4) for v in (centre.x, min(points[:, 2]), centre.y, radius, apron)])
        for i in members:
            # Only the continuous outside footway belongs on the ring.
            arcs[i]["verges"] = [mask & 1 for mask in arcs[i]["verges"]]
    return sorted(result)


def footway_ends(roads, obstacles):
    """Where a footway can wrap around a dead end. Negative IDs mark the first point."""
    walk = 1.85  # match district_network.verge_masks and BuildDistrictVerges
    ends = []
    for i, road in enumerate(roads):
        if road["deck"] or road["tunnel"]:
            continue
        for sign, at, neighbour in ((-1, 0, 1), (1, -1, -2)):
            flags = road["verges"][at] & 3
            if not flags or min(road["points"][at][1], road["points"][neighbour][1]) < -.035:
                continue
            span = 0 if at == 0 else len(road["points"])-2
            if any(start <= span < stop for start, stop in road.get("bridges", ())):
                continue
            point = np.array(road["points"][at][::2], dtype=float)
            axis = point - road["points"][neighbour][::2]
            axis /= np.linalg.norm(axis)
            # Verge bits refer to the road's stored direction, even at its first point.
            side = axis[::-1] * [-sign, sign]
            a = point - side*(road["width"]/2 + (walk if flags & 1 else 0))
            b = point + side*(road["width"]/2 + (walk if flags & 2 else 0))
            path = Polygon([a, b, b + axis*walk, a + axis*walk])
            # The only road touching the return should be the one that ends here.
            if all(j == i for j in obstacles.query(path, predicate="dwithin", distance=.1)):
                ends.append(sign*road["id"])
    return ends


def ease_peak_road(roads):
    """Round the foot of the descent into Craigmin Road across the overlapping lanes."""
    paths = {r["id"]: r["points"] for r in roads}
    bend = paths[10337][-8:]
    line = sh.force_2d(network.points_line(bend))
    station = np.array([line.project(sh.Point(x, z), normalized=True) for x, _, z in bend])
    # A parabola tangent to the level junction, preserving both end heights.
    height = np.array(bend)[:, 1]
    change = height[-1] + (height[0] - height[-1])*(1 - station)**2 - height
    for points in (bend, paths[841], paths[2377]):
        for point in points:
            at = sh.Point(point[0], point[2])
            if line.distance(at) < 8:
                point[1] = round(point[1] + np.interp(line.project(at, normalized=True), station, change), 4)


def fit_hairpins(roads):
    """Keep both sides of each switchback clear, with 5 m for the inside lane to turn."""
    # Retain the fitted heights and the approach to each bend. Changing the climb
    # before solving the gradients also moves the connecting hillside streets.
    for i, first, last, centre in ((2902, 61, 73, (2.75, 2896.)),       # Wan Chai Gap Road
                                   (3761, 0, 8, (-3774.25, 1747.5)),  # Hatton Road
                                   (269423, 37, 47, (530.5, 5696.5))):  # Southern District access road
        points = next(r["points"] for r in roads if r["id"] == i)
        bend = points[first:last+1]
        # Join the approaches to a 6.8 m circle at their tangents.
        radius = 6.8
        ends = np.array([bend[0][::2], bend[-1][::2]])
        dx, dz = (ends - centre).T
        start, end = np.arctan2(dz, dx) + [1, -1] * np.arccos(radius / np.hypot(dx, dz))
        angle = np.linspace(start, end + 2*np.pi, 65)
        arc = centre + radius * np.column_stack((np.cos(angle), np.sin(angle)))
        path = LineString(np.vstack((ends[0], arc, ends[-1])))
        for j, point in enumerate(bend[1:-1], 1):
            at = path.interpolate(j / (len(bend)-1), normalized=True)
            point[0], point[2] = round(at.x, 4), round(at.y, 4)


def main():
    check = ground.checking(__doc__)
    district = area()
    table = network.compile_network(district, waterfront=True, over_cuts=(5393, 5396), approaches=APPROACHES,
                                    defer_cuts=JORDAN_CUT)
    ease_peak_road(table["roads"])
    fit_hairpins(table["roads"])
    # Crossings refer to TD numbers. Some retained roads are keyed by their KML placemarks in Godot.
    crossed = {i for span in table["crossings"] for i in span[:2] if i in district.kept}
    keys = harbour_ids()
    table["retained"] = {str(i): key for key, i in keys.items() if i in crossed and key != f"TD_{i}"}
    table["profiles"] = {key: sh.get_coordinates(district.kept[i].line, include_z=True)[:, 2].tolist()
                         for key, i in keys.items() if i in (1598, 4730, 4732, 4733, 4735, 5183, 5246)}
    table["approaches"] = {key: dict(width=district.kept[i].width,
                                     points=[[x, y, z] for x, z, y in district.kept[i].line.coords])
                           for key, i in keys.items() if i in APPROACHES}
    # The two arms share the first 8 m of the deck. Start the inner rail where they separate.
    rail = next(r["verges"] for r in table["roads"] if r["id"] == 5012)
    for i in (0, 1, -2, -1):
        rail[i] &= 1
    # Leave room for the front overhang where the Wong Nai Chung Gap parapet starts.
    verge = next(r["verges"] for r in table["roads"] if r["id"] == 3612)
    for i in range(13, 16):
        verge[i] |= 1
    city = ground.city_ground()
    # Keep piers and trees clear of the full painted street, including its shoulders.
    for road in ground.read("cross-harbour-runtime")["roads"]:
        i = keys[road["id"]]
        if i in district.kept and i not in APPROACHES:
            district.kept[i].width = road["width"]
    scenery = compile_scenery(
        table["roads"], district, ground.pinned(PREFIX+"-building-source", SOURCES)["buildings"],
        within=lambda at: not city.contains(at), promenades=PROMENADES, hillside=hillside_trees(table["roads"], 101838),
        planted=city, land=ground.island(), occupied=standing(ground.read("sai-kung-building-source")["buildings"]))
    scenery["arcades"] = arcades(table["roads"])
    obstacles = street_obstacles(table["roads"], district.kept)
    scenery["traffic_islands"] = traffic_islands(table["roads"], obstacles)
    scenery["footway_ends"] = footway_ends(table["roads"], obstacles)
    network.publish(PREFIX, SOURCES | ground.ISLAND_SOURCES, table, scenery, check)


if __name__ == "__main__":
    main()
