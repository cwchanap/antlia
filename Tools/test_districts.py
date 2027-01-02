"""Rebuild the district tables offline and check what the game relies on in them.

The checks also cover the retained eastern roads and the terrain, water and coast that all
areas share. Run from anywhere with the geodata environment. No network or game is needed.
"""
from collections import defaultdict
import dataclasses
from functools import cache
from itertools import combinations, pairwise
import math
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest

import numpy as np
from scipy.cluster.hierarchy import DisjointSet
from scipy.ndimage import binary_dilation, label
from scipy.spatial import cKDTree
import shapely as sh
from shapely.geometry import LineString, Point, Polygon

import district_ground as ground
import district_network as network
from district_motorways import surveyed_spots
from district_widths import road_widths
from fetch_district_survey import access_record
from import_map import ORIGIN
import import_hong_kong_island
import import_sai_kung
import import_sha_tin_district
import import_tai_po
import import_tsuen_wan
from measure_road_widths import SQUARE, carriageways

# Everything the district importers read from Data. They must not need a previous bake.
INPUTS = ("cross-harbour-runtime.json", "cross-harbour-source.geojson",
          "hong-kong-island-source.json", "hong-kong-island-building-source.json",
          "hong-kong-island-elevation-source.json", "hong-kong-island-landscape-source.json", "district-elevation-source.json", "district-landscape-source.json",
          "drive-directions.json", "east-kowloon-open-spaces.json", "kowloon-area-public-spaces.json",
          "kowloon-area-roads.json", "kowloon-area-terrain.json", "sai-kung-building-source.json", "sai-kung-source.json", "sha-tin-district-building-source.json",
          "sha-tin-district-source.json", "sha-tin-landscape.json", "sha-tin-road-profiles.json", "sha-tin-road-widths.json", "sha-tin-roads.json",
          "sha-tin-terrain.json", "sun-tin-wai-building-source.geojson", "sun-tin-wai-road-source.geojson",
          "tai-po-building-source.json", "tai-po-road-widths.json", "tai-po-source.json", "tai-po-survey-source.json",
          "nathan-road.json", "kowloon-districts-source.json",
          "kowloon-districts-building-source.json", "kowloon-districts-landscape-source.json",
          "tsuen-wan-district-source.json", "tsuen-wan-district-building-source.json",
          "tsuen-wan-district-elevation-source.json", "tsuen-wan-district-landscape-source.json",
          "tuen-mun-source.json", "tuen-mun-building-source.json", "tuen-mun-elevation-source.json", "tuen-mun-landscape-source.json",
          *(path.name for path in sorted(ground.DATA.glob("*-layout.json"))))
IMPORTERS = ("import_sha_tin_district.py", "import_sai_kung.py", "import_tai_po.py", "import_hong_kong_island.py",
             "import_kowloon_districts.py", "import_tsuen_wan.py", "import_tuen_mun.py", "import_district_terrain.py",
             "import_sun_tin_wai.py")  # in this order
OUTPUTS = ("sha-tin-district", "sha-tin-district-scenery", "sai-kung", "sai-kung-scenery", "tai-po", "tai-po-scenery",
           "hong-kong-island", "hong-kong-island-scenery", "district-terrain",
           "district-landscape", "sun-tin-wai", "kowloon-districts", "kowloon-districts-scenery",
           "tsuen-wan-district", "tsuen-wan-district-scenery", "tsuen-wan-town", "tsuen-wan-town-scenery",
           "tuen-mun", "tuen-mun-scenery")
UNDRAWN = -.16  # a cell with four such corners is left out

# What differs between the packages. The game asserts the counts of distinct joins as well.
DISTRICTS = {
    "sha-tin-district": dict(
        drives=5, joins={"sha-tin-road-profiles": 41, "kowloon": 8}, lanes=(), crossings=200, walled=400, buried=.05,
        uncovered=80, bores={"MA ON SHAN BYPASS", "SHING MUN TUNNEL", "TATE'S CAIRN TUNNEL", "TSING SHA HIGHWAY"}),
    "sai-kung": dict(
        drives=8, joins={"kowloon": 6, "sha-tin-district": 4}, walled=0,  # no road dips below the flat city
        lanes=("FEI NGO SHAN ROAD", "SHATIN PASS ROAD", "JAT'S INCLINE"), crossings=80,
        # The open cutting of 276991 takes the cover off 277035 beside it, up to 148 m in from the Lam Tin mouth.
        uncovered=149,
        # At 8342,-182 the 32 m grid rises .12 m over Tseung Lam Highway, which the game lowers it under.
        buried=.13, bores={"TSEUNG KWAN O TUNNEL ROAD", "TSEUNG LAM HIGHWAY", "ON YU ROAD"}),
    "tai-po": dict(
        drives=4, joins={"sha-tin-district": 14, "sai-kung": 26}, walled=0, lanes=(), crossings=70, uncovered=0, buried=.05, bores=set()),
    "hong-kong-island": dict(
        drives=6, joins={"kowloon": 312, "sai-kung": 2}, lanes=import_hong_kong_island.LANES, crossings=733, walled=100,
        buried=.05, uncovered=80, bores={"ABERDEEN TUNNEL", "SMITHFIELD", "CENTRAL-WAN CHAI BYPASS TUNNEL",
                                        "EASTERN HARBOUR CROSSING", "WESTERN HARBOUR CROSSING",
                                        "CONNAUGHT ROAD CENTRAL", "ACCESS ROAD"}),
    "tsuen-wan-district": dict(
        drives=0, joins={"tai-po": 1}, lanes=ground.STEEP, crossings=100, walled=300, buried=.05, uncovered=80,
        bores={"TSING LONG HIGHWAY"}, crest=.12),
    # A flat city, whose fit gives way at bends and where two roads cross on one surface.
    "tsuen-wan-town": dict(
        drives=4, joins={"kowloon": 175, "sha-tin-district": 8, "tsuen-wan-district": 24}, lanes=(), crossings=100, walled=100,
        buried=.05, uncovered=0, bores=set(), crest=.125, step=.18),
    "tuen-mun": dict(
        drives=4, joins={"tsuen-wan-district": 30}, lanes=(), crossings=189, walled=0, buried=.05, uncovered=80,
        bores={"TUEN MUN CHEK LAP KOK TUNNEL ROAD"}),
}


@cache
def table(name):
    return ground.read(name)


def survey(name):
    """What the government publishes about the roads of a package. The two of Tsuen Wan share one extract."""
    return table("tsuen-wan-district-source" if name == "tsuen-wan-town" else name+"-source")


def district_roads(*names):
    return [r for name in names or DISTRICTS for r in table(name)["roads"]]


@cache
def kowloon_roads():
    """Retained city streets, with their surveyed game heights."""
    profiles = table("hong-kong-island")["profiles"]
    roads = []
    for name, keys in (("cross-harbour-runtime", ("roads",)), ("kowloon-area-roads", ("roads", "reprofiled_roads"))):
        for key in keys:
            for r in table(name)[key]:
                if r["id"] in profiles:
                    points = [[x, y, z] for (x, _, z), y in zip(r["points"], profiles[r["id"]], strict=True)]
                    r = dict(r, points=points)
                if r["id"] in table("hong-kong-island")["approaches"]:
                    r = dict(r, **table("hong-kong-island")["approaches"][r["id"]])
                roads.append(r)
    return roads


@cache
def all_roads():
    """Every road in the open air near the new scenery as (id, plan line, half width)."""
    rows = [*district_roads(), *kowloon_roads(),
            *table("sha-tin-roads")["roads"], *table("sun-tin-wai")["roads"]]
    return [(r["id"], LineString([(p[0], p[-1]) for p in part]), r["width"]/2)
            for r in rows if "covered" in r or not r.get("tunnel") for part in ground.open_parts(r)]


@cache
def terrain():
    t = table("district-terrain")
    return np.array(t["heights"]).reshape(t["rows"], t["columns"])/100


@cache
def flat_city():
    area = ground.city_ground()
    sh.prepare(area)
    return area


def city_cuts(kind):
    """The openings, lids or walls in the flat city, those of the Kowloon streets included."""
    return [shape for name in (*DISTRICTS, "kowloon-districts") for shape in table(name).get(kind, ())]


@cache
def openings():
    """Where the flat city's ground is cut open, or stays whole as a lid over a road far enough below it."""
    lids = [Polygon(ring) for ring in city_cuts("lids")]
    return sh.union_all([Polygon(outline, islands) for outline, *islands in city_cuts("openings")] + lids).buffer(.05)


@cache
def water_bodies():
    return [(w, [Polygon(ring) for ring in w["pieces"]]) for w in table("district-landscape")["water"]]


@cache
def water():
    area = sh.union_all([p for _, pieces in water_bodies() for p in pieces])
    sh.prepare(area)
    return area


def road_samples(points, width):
    """Points across the carriageway along the road, as plan positions and surface heights."""
    p = np.array(points)
    a, b = p[:-1], p[1:]
    side = np.column_stack((a[:, 2]-b[:, 2], b[:, 0]-a[:, 0]))
    side /= np.linalg.norm(side, axis=1)[:, None]
    along = [(a+(b-a)*t, offset) for t in (0, .5, 1) for offset in (-1, 0, 1)]
    xz = np.vstack([q[:, [0, 2]] + side*offset*width/2 for q, offset in along])
    return xz, np.concatenate([q[:, 1] for q, _ in along])


def ground_above(xz):
    """The surface that hides a road: the grid, or the flat city where it has no opening."""
    height = ground.height_at(xz, terrain())
    # The grid holds a placeholder under the city, and the game lowers it under its own roads.
    height = np.where(height <= -.149, -np.inf, height)
    height = np.where(sh.contains_xy(flat_city(), *xz.T), np.maximum(height, 0), height)
    return np.where(sh.contains_xy(openings(), *xz.T), -np.inf, height)


class RebuildTest(unittest.TestCase):
    def test_clean_rebuild(self):
        with tempfile.TemporaryDirectory() as folder:
            project = Path(folder)
            shutil.copytree(ground.ROOT / "Tools", project / "Tools", ignore=shutil.ignore_patterns("__pycache__"))
            (project / "Data").mkdir()
            for name in INPUTS:
                shutil.copyfile(ground.DATA / name, project / "Data" / name)
            shutil.copytree(ground.DATA / "bus-routes", project / "Data" / "bus-routes")
            for importer in IMPORTERS:
                subprocess.run([sys.executable, project / "Tools" / importer], cwd=project, check=True, stdout=subprocess.DEVNULL)
            for name in OUTPUTS:
                with self.subTest(name):
                    built, committed = (path / (name+".json") for path in (project / "Data", ground.DATA))
                    self.assertTrue(built.read_bytes() == committed.read_bytes(), "differs from the committed file")


class RoadTest(unittest.TestCase):
    def test_island_side_streets(self):
        """A partly mapped street has the right name but still misses some of its TD sections."""
        survey = table("hong-kong-island-source")["roads"]
        small = {i: name for i, name, *_ in survey if name.endswith((" LANE", " PATH", " TERRACE"))}
        self.assertEqual((len(set(small.values())), len(small)), (90, 191))
        streets = {r["id"]: r["name"] for r in table("hong-kong-island")["roads"]}
        self.assertEqual([(i, name) for i, name in small.items() if streets.get(i) != name], [])

    def test_fitted_corner_locations(self):
        """Flag resampling that moves a fitted shoulder or flare away from its bend."""
        roads = {r["id"]: r["points"] for r in district_roads()}
        roads.update({r["id"]: r["points"] for r in table("kowloon-districts")["roads"]})
        roads[261761] = table("hong-kong-island")["approaches"]["TD_261761"]["points"]
        for road, index, x, z in ((164228, 89, 1586.8, -9652.6), (3612, 14, 1515.1, 3605.7),
                                  (261761, -5, -1617.2, 1137.7), (998, 1, -1179.7, 1766.2),
                                  (106817, 20, -728.2, -1905.7), (106822, 19, -1091.4, -1757.2),
                                  (267664, 10, -1238.5, -1195.1)):
            with self.subTest(road=road):
                self.assertLess(math.dist(roads[road][index][::2], (x, z)), 1)

    def test_hoi_po_road_merge(self):
        """The Hoi Po Road ramp shares the Yau Ma Tei deck across the package boundary."""
        ramp = next(r for r in table("kowloon-districts")["roads"] if r["id"] == 106820)
        deck = next(r for r in table("hong-kong-island")["roads"] if r["id"] == 106821)
        line = network.points_line(deck["points"])
        for x, y, z in ramp["points"]:
            at = Point(x, z)
            if line.distance(at) < (ramp["width"] + deck["width"])/2:
                self.assertAlmostEqual(y, line.interpolate(line.project(at)).z, delta=network.SHOULDER)

    def test_west_kowloon_crossings(self):
        """Both Jordan Road decks clear every branch of the highway, including the island landings."""
        kowloon = table("kowloon-districts")
        crossings = {(upper, lower) for upper, lower, *_ in kowloon["crossings"]}
        for deck in (106802, 106804):
            for highway in (106932, 106933, 285409, 285419):
                self.assertIn((deck, highway), crossings)
        access = next(r for r in kowloon["roads"] if r["id"] == 105611)
        self.assertEqual(len(access["bridges"]), 2)

    def test_island_links(self):
        """Account for every TD section, including unnamed ramps and retained waterfront streets."""
        district = table("hong-kong-island")
        roads = {r["id"]: r for r in district["roads"]}
        survey = table("hong-kong-island-source")
        existing = set(survey["retained"])
        landings = set().union(*survey["links"].values())
        self.assertEqual((len(existing), len(landings)), (929, 31))
        self.assertTrue(existing.isdisjoint(roads))
        self.assertTrue(landings <= roads.keys())
        self.assertEqual(len((roads.keys() - landings) | existing), 6926)
        self.assertEqual(len(roads), len(district["roads"]))
        self.assertEqual({i: (name or "ACCESS ROAD", way == 3) for i, name, _, way, *_ in survey["roads"]},
                         {i: (r["name"], r["one_way"]) for i, r in roads.items()})
        aliases = import_hong_kong_island.harbour_ids()
        self.assertLessEqual(existing, {aliases[r["id"]] for r in table("cross-harbour-runtime")["roads"]})
        # Count both packages at the widths the game uses, excluding the Kowloon landings.
        narrow = {i for i, road in roads.items() if road["width"] < 5} - landings
        narrow |= existing & {aliases.get(r["id"]) for r in kowloon_roads() if r["width"] < 5}
        self.assertEqual(len(narrow), 1138)
        self.assertEqual(sum(not name for i, name, *_ in survey["roads"] if i in narrow), 320)
        self.assertTrue({115565, 4973, 3478, 2041} <= narrow)  # one documented entrance per district
        # The Tin Hau slip road crosses the lined tunnel, then merges at grade near its exit.
        self.assertNotIn("bridges", roads[280703])
        retained = {i for crossing in district["crossings"] for i in crossing[:2] if i not in roads}
        mainland = {r["id"] for r in table("sai-kung")["roads"]} | network.kowloon_roads().keys()
        for i in retained:
            if i not in mainland:
                self.assertEqual(aliases[district["retained"].get(str(i), f"TD_{i}")], i)

    def test_island_roads_reach_the_harbour(self):
        """Every street belongs to the same physical network, including the retained tunnel approaches."""
        harbour = import_hong_kong_island.harbour_roads(table("cross-harbour-runtime"))
        lines = [network.points_line(r["points"]) for r in table("hong-kong-island")["roads"]]
        lines.extend(r.line for r in harbour.values())
        # Give both ends of each street one label, then join coincident endpoints in three dimensions.
        ends = [line.coords[k] for line in lines for k in (0, -1)]
        groups = network.endpoint_labels(np.repeat(np.arange(len(lines)), 2), ends)
        self.assertEqual(len(set(groups.values())), 1)

    def test_island_drives_connect(self):
        # A closed circuit on its own could still be isolated from the other starts.
        traffic = network.Traffic(import_hong_kong_island.area())
        starts = [out[0] for out, _ in table("hong-kong-island")["drives"]]
        for start, goal in pairwise(starts+starts[:1]):
            with self.subTest(start=start, goal=goal):
                self.assertEqual(traffic.trace([start, goal])[-1], goal)
        for start, bore, goal in ((4647, 101734, 277105), (100439, 101735, 4595),
                                  (2932, 106784, -106879), (-107180, 106785, 3121)):
            with self.subTest(crossing=bore):
                route = traffic.trace([start, bore, goal])
                self.assertLess(sum(traffic.length[abs(i)] for i in route), 4300)
        # Keep the short, direct paths through the bypass and each of its tunnel branches legal.
        for start, goal in ((261634, 4559), (5077, 261642), (261635, 261748), (261750, 261716),
                            (261665, 279523), (261655, 261642)):
            with self.subTest(start=start, goal=goal):
                path = traffic.trace([start, goal])
                self.assertTrue(any(road["tunnel"] and road["name"] == "CENTRAL-WAN CHAI BYPASS TUNNEL"
                                    for road in table("hong-kong-island")["roads"] if road["id"] in path))
                self.assertLess(sum(traffic.length[abs(i)] for i in path), 6700)
        for stops in ([1056, 4781, 5122], [5280, 4737], [5120, 278563, 2876], [5138, 5128],
                      [5127, 3921], [2978, 4190], [4555, 4190], [3910, 681, 5342], [2807, 5117],
                      [4888, 63434, 1463, 520], [-520, -63434, -4888], [4718, 1867, 5261, 570],
                      [4214, 3719, 5278, 5165], [4214, 3719, 5364, 5164], [371, 376],
                      [4383, 968, 5362, 5355], [4382, 5378, 5362, 5355], [5393, 4991, 64842, 4657],
                      [-4722, -1180, 2316, 1736], [968, 2511, 364, 5432, 4990, 1180], [968, 2511, 5330, 5374],
                      [374, 5007], [270805, 5312], [2412, 998, 5007], [4560, 5065, 3604],
                      [5360, 2448, 958], [63802, 368, 5773, 5003], [368, 3100, 4014, 2412],
                      [1327, 5200, 1868], [5238, 5254, 1817], [1375, 1390, -58, -189],
                      [2178, 323, 3027, 570, -508], [2178, 4945, 889, 3228], [267863, 5181],
                      [2840, 5157], [-4845, 3378], [3738, 1752], [3992, -4378, 1871], [1180, 5000],
                      [-5000, -1180], [1233, 5431], [6258, 6257], [4166, 4475], [5745, -5628]):
            with self.subTest(stops=stops):
                self.assertLess(sum(traffic.length[abs(i)] for i in traffic.trace(stops)), 1600)

    def test_island_access_turns(self):
        """Keep the small turns open for the car without moving their surveyed connections."""
        survey = {row[0]: row[-1] for row in table("hong-kong-island-source")["roads"]}
        streets = {r["id"]: r for r in table("hong-kong-island")["roads"]}
        roads = {i: np.asarray(r["points"]) for i, r in streets.items()}
        # Both turning circles beside Lung Wo Road need more space than the narrow approach.
        for i in (260311, 260313):
            with self.subTest(circle=i):
                self.assertEqual(streets[i]["points"][0], streets[i]["points"][-1])
                self.assertGreaterEqual(streets[i]["width"], 6.8)
        # Include the hairpins on Wan Chai Gap Road, Hatton Road and the Southern District access road.
        for i in (398, 1916, 263049, 263051, 260051, 260116, 2902, 3761, 269423):
            with self.subTest(road=i):
                xy = roads[i][:, ::2]
                for end in (0, -1):
                    self.assertLess(math.dist(xy[end], survey[i][end]), .02)
                dx, dz = np.diff(xy, axis=0).T
                bends = np.diff(np.unwrap(np.arctan2(dz, dx)))
                self.assertLess(np.max(np.abs(bends)), math.radians(70))
        # On a hairpin the upper lane can cut across the lower one even when
        # both centrelines are clear. A strip of constant width loses area there.
        for i in (2902, 3761, 269423):
            with self.subTest(hairpin=i):
                line = LineString(roads[i][:, ::2])
                width = streets[i]["width"]
                surface = line.buffer(width / 2, cap_style="flat", join_style="mitre")
                self.assertAlmostEqual(surface.area, width * line.length, places=2)
        # A steeper first span at these forks lifts the rear wheels off the downhill arm.
        for i, end in ((3228, -1), (262, 0), (63834, 0), (5208, 0), (5208, -1), (40, 0),
                       (262, -1), (2031, 0), (5725, 0)):
            with self.subTest(fork=i, span=end):
                dx, dy, dz = np.diff(roads[i], axis=0)[end]
                limit = .10 if (i, end) == (262, -1) else .05
                self.assertLess(abs(dy) / math.hypot(dx, dz), limit)

        # At Robinson Road the edge of this access road overlaps the front of a bus rounding the bend.
        self.assertLess(abs(roads[2526][-1, 1] - roads[2526][-2, 1]), .01)

        # The level kerb beside the access road extends over the last two spans on Conduit Road.
        self.assertLess(abs(roads[5208][-1, 1] - roads[5208][-3, 1]), .16)

        # The outside of the Hung Hing Road bend already overlaps the retained deck here.
        self.assertLess(np.ptp(roads[1434][-4:, 1]), .02)

        # The two branches of Queensway share a strip of road under the Garden Road flyover.
        harbour = import_hong_kong_island.harbour_roads(table("cross-harbour-runtime"))
        lane, side = harbour[936], harbour[3080]
        for vertex in lane.line.coords:
            point = sh.Point(vertex)
            if point.distance(side.line) < (lane.width + side.width) / 2:
                self.assertLess(abs(point.z - side.line.interpolate(side.line.project(point)).z), .03)

    def test_island_coastal_turnarounds(self):
        # The route can be identical even if the map changes from outward to return kilometres too soon.
        district = table("hong-kong-island")
        roads = {r["id"]: r["points"] for r in district["roads"]}
        beaches = {i: Polygon(rings[0], rings[1:]) for i, code, rings in ground.island()["sites"] if code == "BEA"}
        for drive, beach in ((3, 6544), (5, 11034)):  # Repulse Bay, Shek O
            last = district["drives"][drive][0][-1]
            x, _, z = roads[abs(last)][-1 if last > 0 else 0]
            self.assertLess(beaches[beach].distance(Point(x, z)), 150)

    def test_circuits_use_legal_turns_and_join(self):
        sections, ways = {}, dict(table("drive-directions")["directions"])
        ways |= {f"TD_{i}": road.way for i, road in network.kowloon_roads().items() if road.way is not None}
        for r in kowloon_roads():
            sections[r["id"]] = r["points"]
        for r in table("sha-tin-roads")["roads"]:
            sections[r["id"]] = r["points"]
        for r in table("sun-tin-wai")["roads"]:
            sections[r["id"]], ways[r["id"]] = r["points"], int(r["direction"] != 1)
        sections = {int(ident[3:]): points for ident, points in sections.items() if ident.startswith("TD_")}
        ways = {int(ident[3:]): way for ident, way in ways.items() if ident.startswith("TD_")}
        sections |= {r["id"]: r["points"] for r in district_roads()}
        for name in DISTRICTS:  # TD travel direction
            ways |= {r[0]: {1: 0, 3: 1}[r[3]] for r in survey(name)["roads"]}

        for name, facts in DISTRICTS.items():
            drives = table(name)["drives"]
            banned = [row[1:] for row in survey(name)["prohibited_turns"]]
            with self.subTest(name):
                self.assertEqual(len(drives), facts["drives"])
            for number, (outward, homeward) in enumerate(drives):
                lap = outward + homeward
                for a, b in pairwise(lap + lap[:1]):
                    with self.subTest(name, drive=number, turn=(a, b)):
                        end = sections[abs(a)][-1 if a > 0 else 0]
                        start = sections[abs(b)][0 if b > 0 else -1]
                        self.assertLess(math.dist((end[0], end[-1]), (start[0], start[-1])), .03, "open joint")
                        if len(end) == len(start) == 3:
                            self.assertLess(abs(end[1]-start[1]), .02, "step at a joint")
                        self.assertNotEqual(a, -b, "U-turn")
                        self.assertFalse(ways[abs(a)] == (-1 if a > 0 else 1), "against the one-way direction")
                ids = [abs(a) for a in lap]
                for turn in banned:
                    with self.subTest(name, drive=number, prohibited=turn):
                        doubled = ids + ids[:len(turn)]
                        self.assertFalse(any(doubled[k:k+len(turn)] == turn for k in range(len(ids))))

    def test_joints_share_one_height(self):
        def ends_of(roads):
            points = [p for r in roads for p in (r["points"][0], r["points"][-1])]
            return np.array([(p[0], p[-1]) for p in points]), np.array([p[1] for p in points])

        xz, height = ends_of(district_roads())
        ids = [r["id"] for r in district_roads() for _ in range(2)]
        index = cKDTree(xz)
        split = [(ids[i], ids[j]) for i, j in index.query_pairs(network.JOIN_TOLERANCE) if abs(height[i]-height[j]) > .001]
        self.assertEqual(split, [], "sections that meet at different heights")

        for name, facts in DISTRICTS.items():
            xz, height = ends_of(district_roads(name))
            for other, expected in facts["joins"].items():
                with self.subTest(name, joins=other):
                    there, level = ends_of(kowloon_roads() if other == "kowloon" else table(other)["roads"])
                    distance, nearest = cKDTree(there).query(xz, distance_upper_bound=network.JOIN_TOLERANCE)
                    joined = np.isfinite(distance)
                    self.assertEqual(len(np.unique(xz[joined].round(2), axis=0)), expected)
                    self.assertLess(np.abs(height[joined]-level[nearest[joined]]).max(), .0011)

    def test_grades(self):
        steep = []
        for name, facts in DISTRICTS.items():
            for r in district_roads(name):
                dx, dy, dz = np.diff(np.array(r["points"]), axis=0).T
                excess = np.abs(dy) - (.15 if r["name"] in facts["lanes"] else .085)*np.hypot(dx, dz)
                if excess.max() > 2e-4:  # heights are stored to 0.1 mm
                    steep.append((r["id"], round(float(excess.max()), 4)))
        self.assertEqual(steep, [], "sections over 8.5%, or 15% on the narrow hill lanes")

        # At the Sassoon Road fork the car can still be supported by the flat junction as its
        # front wheels reach the decks. Check the first span on both sides of the fork.
        roads = {r["id"]: r["points"] for r in district_roads("hong-kong-island")}
        for arm in (roads[1383], roads[2579][::-1]):
            self.assertLessEqual(abs(arm[0][1]-arm[1][1]), .16, "Sassoon Road deck drops too quickly")

    def test_no_sharp_crests_or_dips(self):
        """The game lets no tyre hang more than 16 cm over the road. Its bus has 6.85 m between the first and the last axle, so 7.3 m leaves a margin."""
        arms = defaultdict(list)
        for r in district_roads():
            for line in (r["points"], r["points"][::-1]):
                arms[tuple(line[0])].append(line)
        sharp = []
        for r, limit in ((r, facts.get("crest", .11)) for name, facts in DISTRICTS.items() for r in district_roads(name)):
            line = r["points"]
            for _ in range(2):  # go on past the joint at either end, where only one other section meets it
                line = line[::-1]
                onward = [arm for arm in arms[tuple(line[-1])] if arm[1] != line[-2]]
                if len(onward) == 1:
                    line = line + onward[0][1:4]
            p, share = np.array(line), np.linspace(0, 1, 8)
            station = np.r_[0, np.cumsum(np.hypot(*np.diff(p[:, [0, 2]], axis=0).T))]
            at = np.arange(0, station[-1]-7.3, .5)[:, None] + 7.3*share
            height = np.interp(at, station, p[:, 1])
            gap = np.abs(height - height[:, :1]*(1-share) - height[:, -1:]*share).max(initial=0)
            if gap > limit:
                sharp.append((r["id"], round(float(gap), 3)))
        self.assertEqual(sharp, [], "(section, metres between a tyre and the road)")

    def test_overlapping_lanes_are_level(self):
        """Two carriageways that overlap show one surface. Compare their heights halfway between the centrelines.
        The outer lanes of a wide road may be missing beside a ramp (Main.DistrictLanes.cs)."""
        roads, shoulders = district_roads(), import_sha_tin_district.SHOULDERS | import_sai_kung.SHOULDERS | import_hong_kong_island.SHOULDERS
        home = [name for name in DISTRICTS for _ in district_roads(name)]
        lines = np.array([network.points_line(r["points"]) for r in roads])
        points = sh.points(np.array([(p[0], p[2]) for r in roads for p in r["points"]]))
        own = np.repeat(np.arange(len(roads)), [len(r["points"]) for r in roads])
        at, other = sh.STRtree(lines).query(points, predicate="dwithin", distance=network.LANES-.25)  # their edges may touch
        at, other = at[own[at] != other], other[own[at] != other]
        across = sh.line_interpolate_point(lines[other], sh.line_locate_point(lines[other], points[at]))
        middle = sh.points((sh.get_coordinates(points[at])+sh.get_coordinates(across))/2)
        # The old full-width search radius can span the space between two narrow streets.
        half = np.array([r["width"]/2 for r in roads])
        beside = sh.distance(points[at], across) <= half[own[at]]+half[other]-.25
        height = []
        for line in (lines[own[at]], lines[other]):
            along = sh.line_locate_point(line, middle)
            beside &= (along > .01) & (along < sh.length(line)-.01)
            height.append(sh.get_z(sh.line_interpolate_point(line, along)))
        step = abs(height[0]-height[1])
        same = beside & (step < 2)  # else one of them is a bridge or a tunnel
        self.assertGreater(same.sum(), 10_000)
        stepped = defaultdict(float)
        for a, b, d in zip(own[at[same]], other[same], step[same]):
            pair = tuple(sorted((roads[a]["id"], roads[b]["id"])))
            # Districts are fitted one after the other, so the lanes of two of them can part a little where a fork leaves a slope.
            crossing = max(DISTRICTS[home[k]].get("step", 0) for k in (a, b))
            if d > max(crossing, (network.SHOULDER if pair in shoulders or home[a] != home[b] else network.LEVEL)+.02):
                stepped[pair] = max(stepped[pair], round(float(d), 3))
        self.assertEqual(dict(stepped), {}, "metres between the surfaces of two sections")

    def test_ramps_do_not_lift_the_road_beside_them(self):
        """A ramp climbs beside the outer lanes of the wide road that it leaves, and that road goes on at its own height."""
        rows = {r["id"]: r for r in district_roads("sha-tin-district")}
        # Che Kung Miu Road beside two ramps of Tsing Sha Highway, and Tolo Highway beside one of Tate's Cairn Highway.
        for i, along, height in ((59522, 44, 2), (58584, 255, 3), (61875, 775, 2)):
            with self.subTest(section=i):
                self.assertLess(network.points_line(rows[i]["points"]).interpolate(along).z, height)

    def test_junctions_are_level(self):
        """The arms of a junction overlap across their whole width, so each has to leave it level. Two roads can also meet on a slope."""
        # The mainland districts share level aprons. Island streets also have sloping
        # junctions fitted to their neighbours, checked in CheckHongKongIsland.
        slopes = defaultdict(list)
        for r in district_roads("sha-tin-district", "sai-kung", "tai-po"):
            for (x, y, z), (i, j, k) in (r["points"][:2], r["points"][:-3:-1]):
                slopes[round(x, 1), round(z, 1)].append((abs(j-y)/math.dist((x, z), (i, k)), r["id"]))
        self.assertEqual([max(arms) for arms in slopes.values() if len(arms) > 2 and max(arms)[0] > .01], [], "(slope, section)")

    def test_crossings_have_headroom(self):
        lines = {int(r["id"][3:]): network.points_line(r["points"]) for r in kowloon_roads() if r["id"].startswith("TD_")}
        lines.update({i: r.line for i, r in import_hong_kong_island.harbour_roads(table("cross-harbour-runtime")).items()})
        lines.update({r["id"]: network.points_line(r["points"]) for r in (*table("sha-tin-road-profiles")["roads"], *district_roads())})

        def height(i, x, z):
            line = lines[i]
            return line.interpolate(line.project(Point(x, z))).z

        for name, facts in DISTRICTS.items():
            with self.subTest(name):
                crossings = table(name)["crossings"]
                self.assertGreater(len(crossings), facts["crossings"])
                low = [(upper, lower, x, z) for upper, lower, x, z in crossings if height(upper, x, z)-height(lower, x, z) < 6]
                self.assertEqual(low, [], "crossings with less than 6 m between the surfaces")

    def test_surface_roads_are_not_under_the_ground(self):
        allowed = [(district_roads(name), facts["buried"]) for name, facts in DISTRICTS.items()]
        buried = []
        for roads, limit in (*allowed, (kowloon_roads(), .05)):
            for r in roads:
                for part in ground.open_parts(r) if "covered" in r or not r["tunnel"] else ():
                    xz, y = road_samples(part, r["width"])
                    depth = ground_above(xz)-y
                    worst = int(depth.argmax())
                    if depth[worst] > limit:
                        buried.append((r["id"], round(float(depth[worst]), 2), *np.round(xz[worst]).tolist()))
        self.assertEqual(buried, [], "(section, metres under the ground, x, z)")

    def test_tunnels_are_lined_below_the_ground(self):
        """The hill or the city stands on the lining, which only shows near its mouths. It never crosses the flat ground."""
        for name, facts in DISTRICTS.items():
            tunnels = [r for r in district_roads(name) if r["tunnel"]]
            with self.subTest(name):
                self.assertEqual({r["name"] for r in tunnels}, facts["bores"])
            for r in tunnels:
                with self.subTest(name, section=r["id"]):
                    first, last = r["covered"]
                    p = np.array(r["points"][first:last+1])
                    xz, y = p[:, [0, 2]], p[:, 1]
                    self.assertGreaterEqual(LineString(xz).length, network.SHORTEST)
                    in_city = sh.contains_xy(flat_city(), *xz.T)
                    over = ground.height_at(xz, terrain())
                    over = np.where(in_city, np.maximum(over, 0), over)
                    station = np.r_[0, np.cumsum(np.hypot(*np.diff(xz, axis=0).T))]
                    shown = station[over-y < network.LINING]
                    self.assertLess(np.minimum(shown, station[-1]-shown).max(initial=0), facts["uncovered"], "no cover far from the portals")
                    through = in_city & (y > -network.LINING) & (y < .3)
                    self.assertTrue(sh.contains_xy(openings(), *xz[through].T).all(), "flat ground across the bore")

    def test_tsing_sha_highway_runs_below_tai_wai(self):
        """TD's levels put both carriageways above the roads there. They pass through the hill, between two viaducts."""
        highway, rows = {112061, 112216}, {r["id"]: r for r in district_roads("sha-tin-district")}
        crossings = [(upper, lower) for upper, lower, *_ in table("sha-tin-district")["crossings"] if highway & {upper, lower}]
        self.assertEqual(sorted(pair for pair in crossings if {143005, 143611} & set(pair)),
                         [(143005, 112061)]*2 + [(143005, 112216)]*2 + [(143611, 112216)], "(upper, lower)")
        for i in highway:
            with self.subTest(section=i):
                self.assertIn((i, 58286), crossings, "a viaduct over Chik Wan Street")
                self.assertIn("covered", rows[i])
                first, last = rows[i]["covered"]
                covered = LineString([(x, z) for x, _, z in rows[i]["points"][first:last+1]]).length
                self.assertTrue(450 < covered < 550, f"{covered:.0f} m of tunnel")

    def test_cuts_in_the_city_have_walls(self):
        """Beside a road below the flat city stands a wall that reaches down to it, or another cut. The game walls the lids."""
        lids = sh.union_all([Polygon(ring) for ring in city_cuts("lids")]).buffer(.5)
        inner = sh.buffer(openings(), -.45).union(lids)
        walls = [LineString(wall) for wall in city_cuts("walls")]
        index = sh.STRtree([sh.force_2d(wall) for wall in walls])
        checked, missing = dict.fromkeys(DISTRICTS, 0), []
        for name, r in ((name, r) for name in DISTRICTS for r in district_roads(name)):
            for part in ground.open_parts(r):
                xz, y = road_samples(part, r["width"]+2*network.RIM)
                beside = sh.distance(LineString([(p[0], p[2]) for p in part]), sh.points(xz)) > r["width"]/2
                deep = beside & (y < -.5) & sh.contains_xy(flat_city(), *xz.T) & ~sh.contains_xy(inner, *xz.T)
                for point, level in zip(sh.points(xz[deep]), y[deep]):
                    checked[name] += 1
                    # The wall and rim are rounded independently to centimetres during import.
                    near = index.query(point, predicate="dwithin", distance=.4 + .01)
                    if not any(walls[k].interpolate(index.geometries[k].project(point)).z < level for k in near):
                        missing.append((r["id"], round(point.x), round(point.y)))
        for name, facts in DISTRICTS.items():
            with self.subTest(name):
                self.assertGreaterEqual(checked[name], facts["walled"])
        self.assertEqual(missing, [])

    def test_flyovers_stand_at_their_surveyed_height(self):
        """The decks of Tuen Mun lie in two surveys. The lowered hills under the others explain the rest."""
        west = ("tsuen-wan-district-elevation-source", ground.WEST_SOURCES), ("tuen-mun-elevation-source", ground.NORTH_WEST_SOURCES)
        for name, surveys, count in (("tai-po", [("tai-po-survey-source", ground.SOURCES)], 130),
                                     ("tsuen-wan-district", west, 200), ("tuen-mun", west, 200)):
            spots, height = surveyed_spots(surveys, "decks")
            decks = [r for r in district_roads(name) if r["deck"]]
            lines = [LineString([(x, z) for x, _, z in r["points"]]) for r in decks]
            off = []
            for k, i in sh.STRtree(lines).query_nearest(sh.points(spots), max_distance=4, all_matches=False).T:
                xz, y = np.array(decks[i]["points"])[:, [0, 2]], np.array(decks[i]["points"])[:, 1]
                station = np.r_[0, np.cumsum(np.hypot(*np.diff(xz, axis=0).T))]
                off.append(abs(np.interp(lines[i].project(Point(spots[k])), station, y) - .8*(height[k]-8)))
            with self.subTest(name):
                self.assertGreater(len(off), count)
                self.assertGreater(np.mean(np.array(off) < 3), .65)

    def test_surface_roads_bridge_the_open_roads_below(self):
        rows = {r["id"]: r for r in district_roads()}
        line = lambda points: LineString([(p[0], p[2]) for p in points])
        plain = 0
        for upper, lower, x, z in (c for name in DISTRICTS for c in table(name)["crossings"]):
            if upper in rows and lower in rows and not rows[upper]["deck"]:
                # The crossing is on the source line, which the samples of a bend cut by some decimetres.
                top = line(rows[upper]["points"])
                at = top.interpolate(top.project(Point(x, z)))
                if any(line(part).distance(Point(x, z)) < .1 for part in ground.open_parts(rows[lower])):
                    plain += 1
                    spans = [line(rows[upper]["points"][a:b+1]) for a, b in rows[upper].get("bridges", [])]
                    self.assertLess(min(span.distance(at) for span in spans), .1, (upper, lower))
        self.assertGreater(plain, 0)


class WidthTest(unittest.TestCase):
    """The roads of Sha Tin and Tai Po against the width of the paved road on the government's 1:1000 map."""
    DISTRICTS = {"sha-tin-district": "sha-tin-road-widths", "tai-po": "tai-po-road-widths"}

    def test_roads_are_as_wide_as_on_the_map(self):
        for name, metres in (("sha-tin-district", 250_000), ("tai-po", 150_000)):
            measured, right, total = dict(table(self.DISTRICTS[name])["roads"]), 0, 0
            for r in district_roads(name):
                for width in measured.get(r["id"], ()):
                    if width:
                        step = network.points_line(r["points"]).length/len(measured[r["id"]])
                        right, total = right+step*(abs(width-r["width"]) <= 1.5), total+step
            with self.subTest(name):
                self.assertGreater(total, metres)
                self.assertGreater(right/total, .7)

    def test_main_roads_have_room_for_their_lanes(self):
        """One lane for each 4.2 m of width, four at most, as in the game (DistrictLanes)."""
        for name, lanes, share in (("TOLO HIGHWAY", 4, .9), ("TAI CHUNG KIU ROAD", 3, .9), ("SCIENCE PARK ROAD", 2, .9)):
            with self.subTest(name):
                roads = [(network.points_line(r["points"]).length, r["width"]) for r in district_roads("sha-tin-district") if r["name"] == name]
                wide = sum(length for length, width in roads if min(4, int(width/4.2+.501)) == lanes)
                self.assertGreater(wide/sum(length for length, _ in roads), share)

    def test_tolo_highway_keeps_four_lanes_into_tai_po(self):
        """Both carriageways, in the sections that meet at the boundary."""
        rows = {r["id"]: r for r in district_roads("sha-tin-district", "tai-po")}
        for before, after in ((60930, 60489), (62993, 60924)):
            with self.subTest(before=before, after=after):
                self.assertEqual(rows[before]["points"][-1], rows[after]["points"][0])
                self.assertGreater(min(rows[i]["width"] for i in (before, after)), 18)

    def surface_roads(self, district):
        """The sections that the map shows, and the pairs of them that only go on from each other."""
        shown, arms = {r[0] for r in table(district+"-source")["roads"] if r[4] >= 0}, defaultdict(list)
        roads = {r["id"]: r for r in district_roads(district) if r["id"] in shown}
        for r in district_roads(*list(DISTRICTS)[:list(DISTRICTS).index(district)+1]):  # the importer knows the earlier ones
            for end in (0, -1):
                arms[tuple(r["points"][end])].append((r["id"], end))
        return roads, [(a, b) for (a, at), (b, there) in (pair for pair in arms.values() if len(pair) == 2)
                       if {a, b} <= shown and roads[a]["one_way"] == roads[b]["one_way"] and (at != there or not roads[a]["one_way"])]

    def test_a_road_changes_its_width_only_at_junctions(self):
        """Or at the end of a section that the map shows underground, which was not measured. The way off Fanling Highway
        at the edge of the game's map leaves it there."""
        for district in self.DISTRICTS:
            roads, joints = self.surface_roads(district)
            stepped = [(a, b, roads[a]["width"], roads[b]["width"]) for a, b in joints
                       if roads[a]["width"] != roads[b]["width"] and not {a, b} & import_tai_po.NARROWED.keys()]
            with self.subTest(district):
                self.assertGreaterEqual(min(r["width"] for r in district_roads(district)), 6)
                self.assertEqual(stepped, [], "(section, section, width, width)")

    def test_no_road_is_a_lane_wider_than_on_the_map(self):
        """From one junction to the next, as a road has one width there."""
        for district, widths in self.DISTRICTS.items():
            measured, (roads, joints) = dict(table(widths)["roads"]), self.surface_roads(district)
            joined = DisjointSet(roads)
            for a, b in joints:
                joined.merge(a, b)
            stretches = [(sorted(stretch), [w for i in stretch for w in measured.get(i, ()) if w]) for stretch in joined.subsets()]
            wide = [(stretch, roads[stretch[0]]["width"], np.median(widths)) for stretch, widths in stretches
                    if widths and roads[stretch[0]]["width"] > np.median(widths)+4.2]
            with self.subTest(district):
                self.assertEqual(wide, [], "(sections, width, width on the map)")


class TerrainTest(unittest.TestCase):
    def test_size(self):
        t = table("district-terrain")
        x0, z0, x1, z1 = ground.landscape()["metadata"]["bounds_m"]
        self.assertEqual((t["origin"], t["step"]), ([x0, z0], 32))
        self.assertEqual((t["columns"], t["rows"]), ((x1-x0)//32+1, (z1-z0)//32+1))
        self.assertEqual(len(t["heights"]), t["columns"]*t["rows"])
        # A road may only leave the grid where the flat city carries it, west of the district.
        points = np.array([(p[0], p[2]) for r in district_roads() for p in r["points"]])
        outside = points[~((points >= (x0, z0)) & (points <= (x1, z1))).all(1)]
        self.assertEqual(outside[~sh.contains_xy(flat_city(), *outside.T)].tolist(), [], "road points with no ground")

    def test_no_gap_beside_the_city(self):
        """Undrawn cells next to drawn ground must lie in the flat city. South of z=-3000 the retained harbour takes over."""
        low = terrain() <= UNDRAWN
        undrawn = low[:-1, :-1] & low[:-1, 1:] & low[1:, :-1] & low[1:, 1:]
        row, column = np.nonzero(undrawn & binary_dilation(~undrawn, np.ones((3, 3))))
        x0, z0 = table("district-terrain")["origin"]
        cells = sh.box(x0+32*column, z0+32*row, x0+32*column+32, z0+32*row+32)
        cells = cells[(z0+32*row < -3000) & sh.covers(ground.survey_frame().buffer(1), cells)]
        self.assertGreater(len(cells), 500)
        holes = ~sh.covers(flat_city(), cells)
        self.assertEqual([p.bounds[:2] for p in cells[holes]], [], "holes between the hills and the city")

    def test_open_water_at_harbour_edges(self):
        """A single active corner would draw a strip across the harbour at the edge of the island survey."""
        x0, z0 = table("district-terrain")["origin"]
        for west, east, north in ((-6976, -2400, 288), (2048, 5760, -160)):
            row = (north-z0)//ground.STEP
            left, right = (west-x0)//ground.STEP, (east-x0)//ground.STEP
            self.assertLessEqual(terrain()[row:row+2, left:right+1].max(), UNDRAWN)

    def test_no_isolated_knolls(self):
        parts, _ = label(terrain() > UNDRAWN, np.ones((3, 3)))
        small = [(int(n), int(size)) for n, size in enumerate(np.bincount(parts.ravel())) if n and size < 400]
        self.assertEqual(small, [], "(patch, grid points) cut off from the rest of the ground")

    def test_no_cliffs_behind_the_city(self):
        """The hills are eased down to the last streets over their whole foot, not cut off."""
        x, z = ground.lattice()
        behind = (x[:-1, :-1] > -3904) & (x[:-1, :-1] < 6000) & (z[:-1, :-1] > -10000) & (z[:-1, :-1] < -4600)
        slope = np.maximum(abs(np.diff(ground.natural(), axis=1))[:-1], abs(np.diff(ground.natural(), axis=0))[:, :-1])[behind]/ground.STEP
        self.assertLess(slope.max(), 1.85)  # below the Shing Mun Reservoir. The next steepest are under 1.8

    def test_sea_vertices_are_low(self):
        t = table("district-terrain")
        z, x = np.mgrid[0:t["rows"], 0:t["columns"]]*32
        x, z = x+t["origin"][0], z+t["origin"][1]
        tidal = sh.union_all([p for body, pieces in water_bodies() if not body["reservoir"] for p in pieces])
        inner = tidal.buffer(-.05)
        sh.prepare(inner)
        at_sea = sh.contains_xy(inner, x, z)
        self.assertGreater(at_sea.sum(), 100_000)
        self.assertLessEqual(terrain()[at_sea].max(), ground.SEA_BED)

    def test_reservoirs_are_held(self):
        """Every grid point of a cell that holds reservoir water stands above that water."""
        x0, z0 = table("district-terrain")["origin"]
        for body, pieces in water_bodies():
            if not body["reservoir"]:
                continue
            with self.subTest(body["name"]):
                corners = set()
                for p in pieces:
                    west, north, east, south = p.bounds
                    z, x = np.mgrid[(north-z0)//32:math.ceil((south-z0)/32), (west-x0)//32:math.ceil((east-x0)/32)].astype(int)
                    z, x = z.ravel(), x.ravel()
                    wet = sh.area(sh.intersection(sh.box(x0+32*x, z0+32*z, x0+32*x+32, z0+32*z+32), p)) > .5
                    corners |= {(j+b, i+a) for j, i in zip(z[wet], x[wet]) for a in (0, 1) for b in (0, 1)}
                rows, columns = np.array(sorted(corners)).T
                height = terrain()[rows, columns]
                low = np.column_stack((x0+32*columns, z0+32*rows))[height < body["surface"]]
                self.assertEqual(low.tolist(), [], f"grid points below the water at {body['surface']} m")


class WaterTest(unittest.TestCase):
    def test_pieces(self):
        pieces = [p for _, body in water_bodies() for p in body]
        self.assertEqual([p.bounds for p in pieces if not (p.is_valid and p.exterior.is_simple and p.area > 0)], [])
        self.assertLess(abs(sum(p.area for p in pieces) - water().area), 1, "pieces or bodies overlap")

    def test_lattice_cells(self):
        """The game indexes water by cell. A cell may only hold one body, and two pieces of it
        only where the water inside the cell is itself in separate parts."""
        x0, z0 = table("district-terrain")["origin"]
        pieces = [(body["name"], p) for body, rows in water_bodies() for p in rows]
        cells = defaultdict(set)
        for k, (_, p) in enumerate(pieces):
            outline = sh.get_coordinates(sh.segmentize(p.exterior, 8))
            for offset in ((-.02, -.02), (-.02, .02), (.02, -.02), (.02, .02)):
                for cell in np.unique((outline+offset-(x0, z0))//32, axis=0).astype(int).tolist():
                    cells[tuple(cell)].add(k)
        mixed, cut = [], []
        for (i, j), near in cells.items():
            if len(near) < 2:
                continue
            square = sh.box(x0+32*i, z0+32*j, x0+32*i+32, z0+32*j+32)
            inside = [(pieces[k][0], part) for k in near if (part := pieces[k][1].intersection(square)).area > .05]
            if len({name for name, _ in inside}) > 1:
                mixed.append((x0+32*i, z0+32*j))
            if any(a.intersection(b).length > .1 for (_, a), (_, b) in combinations(inside, 2)):
                cut.append((x0+32*i, z0+32*j))
        self.assertEqual(mixed, [], "cells with two bodies of water")
        self.assertEqual(cut, [], "cells where one sheet of water is split between pieces")

    def test_coast(self):
        coast = [LineString(line) for line in table("district-landscape")["coast"]]
        edge = water().boundary
        sh.prepare(edge)
        points = sh.get_coordinates(sh.segmentize(np.array(coast), 10))
        adrift = points[~sh.dwithin(edge, sh.points(points), 2.5)]
        self.assertEqual(adrift[::20].tolist(), [], f"{len(adrift)} coast points away from the water's edge")

        survey = ground.map_frame().boundary
        along = [line.intersection(survey.buffer(1)).length for line in coast]
        self.assertEqual([(k, round(d)) for k, d in enumerate(along) if d > 20], [], "coast along the edge of the survey")


class SceneryTest(unittest.TestCase):
    @staticmethod
    def clearance(shapes, *, skip=lambda shape, road: False):
        """(shape, road id, gap) wherever a shape comes within 1 m of a carriageway in the open air."""
        roads = all_roads()
        index = sh.STRtree([line for _, line, _ in roads])
        at, near = index.query(shapes, predicate="dwithin", distance=1+max(half for _, _, half in roads))
        gap = sh.distance(shapes[at], index.geometries[near])
        return [(int(a), roads[b][0], round(float(d-roads[b][2]), 2)) for a, b, d in zip(at, near, gap)
                if d-roads[b][2] < 1 and not skip(int(a), int(b))]

    def test_trees(self):
        standing = [Polygon(b["rings"][0], b["rings"][1:]) for name in DISTRICTS for cell in table(name+"-scenery")["cells"] for b in cell["buildings"]]
        buildings = sh.STRtree([*standing, *network.ground.buildings().geometries])
        for name in (*(name+"-scenery" for name in DISTRICTS), "sun-tin-wai"):
            scenery = table(name)
            with self.subTest(name):
                trees = np.array(scenery["trees"])
                on_road = [(*trees[a].tolist(), road, gap) for a, road, gap in self.clearance(sh.points(trees))]
                self.assertEqual(on_road, [], "(x, z, section, gap) trees on a carriageway")
                self.assertEqual(trees[sh.contains_xy(water(), *trees.T)].tolist(), [], "trees in the water")
                inside = np.unique(buildings.query(sh.points(trees), predicate="intersects")[0])
                self.assertEqual(trees[inside].tolist(), [], "trees inside buildings")

    def test_buildings(self):
        parts = [b for name in DISTRICTS for cell in table(name+"-scenery")["cells"] for b in cell["buildings"]]
        parts += [b for b in table("sun-tin-wai")["buildings"] if not b["overhead"]]
        shapes = np.array([Polygon(b["rings"][0], b["rings"][1:]) for b in parts])
        covering = [(parts[a]["id"], road, gap) for a, road, gap in self.clearance(shapes) if gap < -.05]
        self.assertEqual(covering, [], "(building, section, gap) buildings on a carriageway")

    def test_island_turning_circles(self):
        """Raised centres must leave the entire surveyed carriageway open."""
        scenery = table("hong-kong-island-scenery")
        circles = np.array(scenery["traffic_islands"])
        self.assertEqual(len(circles), 33)
        self.assertTrue((circles[:, 4] > circles[:, 3]).all())
        centres = sh.points(circles[:, [0, 2]])
        disks = sh.buffer(centres, circles[:, 3], quad_segs=16)
        self.assertFalse(sh.intersects(water(), disks).any())
        self.assertEqual(sh.STRtree(sh.points(scenery["trees"])).query(disks, predicate="intersects").size, 0)
        self.assertEqual([(i, road) for i, road, gap in self.clearance(disks) if gap < .15], [])
        # Nam Fung Path is one clockwise circle made of three IDs.
        roads = {r["id"]: r for r in district_roads("hong-kong-island")}
        centre = Point(438.17, 4934.67)
        self.assertEqual(sh.contains(disks, centre).sum(), 1)
        for i in (2300, 3425, 4908):
            self.assertTrue(roads[i]["one_way"])
            self.assertFalse(any(mask & 2 for mask in roads[i]["verges"]), "isolated footpath inside the circle")

    def test_island_footway_ends(self):
        """The footway behind a dead end belongs on land, clear of other lanes and buildings."""
        scenery = table("hong-kong-island-scenery")
        ends = scenery["footway_ends"]
        self.assertEqual(len(ends), 604)
        self.assertTrue({3478, -2041, 115565, 4078}.issubset(ends))
        self.assertTrue({-2286, 5568}.isdisjoint(ends))  # a building entrance and the water at Wong Ma Kok
        roads = {r["id"]: r for r in district_roads("hong-kong-island")}
        paths = []
        for end in ends:
            road = roads[abs(end)]
            at, other = (0, 1) if end < 0 else (-1, -2)
            self.assertFalse(road["deck"] or road["tunnel"])
            flags = road["verges"][at] & 3
            self.assertIn(flags, (1, 2, 3))
            point = np.array(road["points"][at][::2])
            axis = point - road["points"][other][::2]
            axis /= np.linalg.norm(axis)
            # A single path shifts the centre by half a footway towards the paved side.
            if flags != 3:
                right = axis[::-1] * ([1, -1] if end < 0 else [-1, 1])
                point = point + right*(.925 if flags == 2 else -.925)
            width = road["width"] + 1.85*flags.bit_count()
            paths.append(LineString([point, point+axis*1.85]).buffer(width/2, cap_style="flat"))
        self.assertFalse(sh.intersects(water(), paths).any())
        a, b = sh.STRtree(paths).query(paths, predicate="intersects")
        self.assertTrue((a == b).all())
        lots = [*table("island-building-layout")["buildings"],
                *(part for cell in scenery["cells"] for part in cell["buildings"])]
        buildings = sh.STRtree([Polygon(p["rings"][0], p["rings"][1:]) for p in lots])
        self.assertEqual(buildings.query(paths, predicate="intersects").size, 0)
        hits = self.clearance(np.array(paths))
        self.assertEqual([(ends[i], road) for i, road, gap in hits if abs(ends[i]) != road and gap < .1], [])

    def test_island_arcades(self):
        """The original lot still covers the upper floors. Its supports must leave the lane open below."""
        parts = [(r, network.points_line(part)) for r in district_roads("hong-kong-island") for part in ground.open_parts(r)]
        lines = sh.STRtree([line for _, line in parts])
        reach = max(r["width"]/2 for r, _ in parts) + .15
        arcades = {tuple(a["center"]): a for a in table("hong-kong-island-scenery")["arcades"]}
        covered = set()
        for b in table("island-building-layout")["buildings"]:
            center = tuple(b["center"])
            lot = Polygon(b["rings"][0], b["rings"][1:])
            for k in lines.query(lot, predicate="dwithin", distance=reach):
                road, path = parts[k]
                radius = road["width"]/2
                if lot.distance(path) >= radius+.15:
                    continue
                section = path.intersection(lot.buffer(radius+.15))
                levels = sh.get_coordinates(section, include_z=True)[:, 2]
                if levels.min() > b["height"]+.5 or levels.max() < -network.LINING:
                    continue  # the ramp clears the roof or passes wholly beneath the lot
                with self.subTest(building=b["id"], street=road["id"]):
                    self.assertIn(center, arcades)
                    arcade = arcades[center]
                    covered.add(center)
                    self.assertTrue(arcade["walls"])
                    for outline, *courts in arcade["walls"]:
                        self.assertGreater(Polygon(outline, courts).distance(path), radius+.15)
                    self.assertGreaterEqual(arcade["ceiling"]-levels.max(), 5.5)
        self.assertGreater(len(covered), 50)

    def test_island_beaches(self):
        beaches = [Polygon(rings[0], rings[1:]) for _, code, rings in ground.island()["sites"] if code == "BEA"]
        self.assertEqual(len(beaches), 11)
        sand = next(s for s in table("hong-kong-island-scenery")["surfaces"] if s["kind"] == "sand")
        triangles = np.array(sand["vertices"])[sand["triangles"]].reshape(-1, 3, 2)
        centres = triangles.mean(axis=1)
        for beach in beaches:
            self.assertTrue(sh.contains_xy(beach, *centres.T).any(), f"missing beach at {beach.bounds}")

    def test_sand_ends_at_the_water(self):
        for name in DISTRICTS:
            for surface in table(name+"-scenery")["surfaces"]:
                if surface["kind"] == "sand":
                    triangles = np.array(surface["vertices"])[surface["triangles"]].reshape(-1, 3, 2)
                    wet = triangles[sh.contains_xy(water(), *triangles.mean(axis=1).T)]
                    with self.subTest(name):
                        self.assertLess(sh.area(sh.polygons(wet)).sum(), 1, "sand out in the water")  # m², for rounded corners

    def test_shau_kei_wan_buildings_appear_once(self):
        """The old view across Lei Yue Mun overlaps the new island survey."""
        def ids(area):
            return {b["id"] for cell in table(area+"-scenery")["cells"] for b in cell["buildings"]}

        self.assertFalse(ids("sai-kung") & ids("hong-kong-island"))

    def test_piers(self):
        piers = [p for name in DISTRICTS for p in table(name+"-scenery")["piers"]]
        shapes = sh.points([(p[0], p[2]) for p in piers])  # rows are x, height, z
        roads = all_roads()
        # A pier stands under its own deck. Other carriageways must stay clear, at any height.
        own = lambda a, b: roads[b][1].distance(shapes[a]) < .02
        self.assertEqual([(piers[a], road, gap) for a, road, gap in self.clearance(shapes, skip=own)], [])
        linings = [network.points_line(r["points"][first:last+1]) for r in district_roads() if "covered" in r for first, last in [r["covered"]]]
        at, near = sh.STRtree(linings).query(shapes, predicate="dwithin", distance=3)
        inside = [piers[a] for a, k in zip(at, near) if piers[a][1] < linings[k].interpolate(linings[k].project(shapes[a])).z+network.LINING]
        self.assertEqual(inside, [], "piers in a tunnel")

    def test_footbridges(self):
        bridges = table("district-landscape")["footbridges"]
        ends = np.array([b[k] for b in bridges for k in ("start", "end")])
        roads = all_roads()
        # 3933 ends over an access road of Sai Kung. Its deck is 7 m up, and the game draws no column there.
        over = lambda a, b: (bridges[a//2]["id"], roads[b][0]) == (3933, 101018)
        self.assertEqual([(bridges[a//2]["id"], road, gap) for a, road, gap in self.clearance(sh.points(ends), skip=over)], [])
        self.assertEqual(ends[sh.contains_xy(water(), *ends.T)].tolist(), [], "footbridge ends in the water")
        index = sh.STRtree([line for _, line, _ in all_roads()])
        idle = [b["id"] for b in bridges if not len(index.query(LineString([b["start"], b["end"]]), predicate="intersects"))]
        self.assertEqual(idle, [], "footbridges that cross no road")


def lonlat(x, z):
    return [ORIGIN[0] + x/(111320*math.cos(math.radians(ORIGIN[1]))), ORIGIN[1] - z/111320]


class UnitTest(unittest.TestCase):
    def test_width_of_a_carriageway(self):
        """Lines that share one paved area share its width. A line in a wide open space, or off the road, has no width."""
        road, yard = sh.box(0, -6, 100, 6), sh.box(200, -40, 300, 40)
        lines = {1: ([[0, 0], [100, 0]], 0), 2: ([[0, 3], [100, 3]], 0), 3: ([[0, -20], [100, -20]], 0), 4: ([[200, 0], [300, 0]], 0),
                 5: ([[0, 0], [100, 0]], 1), 6: ([[0, 1], [20, 1]], 0)}
        alone = carriageways({k: lines[k] for k in (1, 4)}, [road, yard], [])
        self.assertEqual(alone, {1: [12]*4, 4: [None]*4})
        self.assertGreater(80, SQUARE)
        both = carriageways({k: lines[k] for k in (1, 2, 3)}, [road], [])
        self.assertEqual(both, {1: [6]*4, 2: [6]*4, 3: [None]*4})
        # A viaduct has its own areas, and does not count among the lines below it. A section under 25 m lies in a junction.
        self.assertEqual(carriageways({k: lines[k] for k in (1, 5, 6)}, [road], [sh.box(0, -4, 100, 4)]), {1: [6, 12, 12, 12], 5: [8]*4})

    def test_a_road_has_one_width(self):
        def widths(measured, *extra):
            """Three one-way sections in a row, each 100 m long, and what joins them."""
            roads = [[i+1, "MAIN ROAD", "", 3, 0, [[100*i, 0], [100*i+100, 0]]] for i in range(3)] + list(extra)
            return road_widths(dict(roads=roads), {i: w if isinstance(w, list) else [w]*4 for i, w in measured.items()}, {})

        side = [4, "SIDE ROAD", "", 1, 0, [[100, 0], [100, 80]]]
        self.assertEqual(widths({1: 10, 2: 12, 3: 13}), {1: 12, 2: 12, 3: 12})
        # A junction lets a road change its width, but not by little.
        self.assertEqual(widths({1: 10.5, 2: 12, 3: 12, 4: 7.4}, side), {1: 12, 2: 12, 3: 12, 4: 7.4})
        self.assertEqual(widths({1: 9, 2: 12, 3: 12}, side), {1: 9, 2: 12, 3: 12})
        # A section too short to measure takes the width of its road. A lane is never under 6 m.
        self.assertEqual(widths({1: 12, 3: 12, 4: 4}, side), {1: 12, 2: 12, 3: 12, 4: 6})
        # On a forecourt, most of which is wider than any road, one narrower spot says nothing about its width.
        self.assertEqual(widths({1: 12, 2: 12, 3: 12, 4: [None, None, 20, None]}, side), {1: 12, 2: 12, 3: 12})

    def test_carriageways_make_room_for_each_other(self):
        def widths(gap, level=0, old=None):
            """Two one-way roads of 14 m side by side."""
            roads = [[1, "A", "", 3, 0, [[0, 0], [400, 0]]], [2, "B", "", 3, level, [[400, gap], [0, gap]]]]
            return road_widths(dict(roads=roads), {1: [14]*16, 2: [14]*16}, {} if old is None else {3: network.Kept(network.points_line([[0, 0, -old], [400, 0, -old]]), 12, 0)})

        self.assertEqual(widths(16), {1: 14, 2: 14})
        self.assertEqual(widths(11.1), {1: 12, 2: 12})  # their edge lines may touch
        self.assertEqual(widths(11.1, 1), {1: 14, 2: 14})  # one above the other
        self.assertEqual(widths(4), {1: 14, 2: 14})  # one surface
        self.assertEqual(widths(16, old=11.1), {1: 12, 2: 14})  # a road that the game has already keeps its 12 m

    def test_endpoint_labels(self):
        labels = network.endpoint_labels("abcd", [(0, 0), (.03, 0), (.015, 0), (.06, 0)])
        self.assertEqual(labels["a"], labels["b"])
        self.assertEqual(labels["b"], labels["c"])
        self.assertNotEqual(labels["c"], labels["d"])

    def test_speed_postings(self):
        road = LineString([(0, 0), (100, 0)])

        def event(bound, kmh, start, end, z=0):
            return dict(properties=dict(SPEED_LIMIT=f"{kmh} km/h", BOUND=bound, ROAD_ROUTE_ID="1"),
                        geometry=dict(coordinates=[[lonlat(start, z), lonlat(end, z)]]))

        self.assertEqual(network.speed_limits(road, []), [(0, 1, 50)])
        self.assertEqual(network.speed_limits(road, [event("0", 70, 50, 100)]), [(0, .5, 50), (.5, 1, 70)])
        # A one-direction posting, drawn against the road, applies both ways.
        self.assertEqual(network.speed_limits(road, [event("1", 30, 25, 0)]), [(0, .25, 30), (.25, 1, 50)])
        # A posting all the way round a loop starts and ends on the same point.
        corners = [(0, 0), (30, 0), (30, 30), (0, 0)]
        ring = event("0", 30, 0, 0) | dict(geometry=dict(coordinates=[[lonlat(*corner) for corner in corners]]))
        self.assertEqual(network.speed_limits(LineString(corners), [ring]), [(0, 1, 30)])
        for events in ([event("0", 70, 0, 100), event("-1", 80, 0, 100)], [event("0", 70, 0, 100, z=10)]):
            with self.assertRaisesRegex(ValueError, "Unreviewed speed limit"):
                network.speed_limits(road, events)

    def test_access_records(self):
        selected = dict(ROAD_ROUTE_ID="149034", VR_ID="140093", MAX_HEIGHT="4.6", BOUND="0")
        row = dict(selected, MAX_WEIGHT="&lt;Null&gt;", MAX_WIDTH="&lt;Null&gt;", REMARKS="note", EFF_ALL_DAYS="Y")
        self.assertEqual(access_record(row), selected)
        for key in ("MAX_WEIGHT", "MAX_WIDTH", "MAX_LENGTH", "MAX_AXLE_WEIGHT"):
            self.assertNotEqual(access_record(row | {key: "2"}), selected)
        self.assertNotEqual(access_record(row | {"EFF_ALL_DAYS": "N"}), selected)

    def test_access_limits_close_circuits(self):
        def drive(any_length=(), **access):
            roads = [[i, "", "", 1, 0, line] for i, line in
                     ((1, [[0, 0], [100, 0]]), (2, [[100, 0], [100, 100]]), (3, [[100, 100], [0, 0]]))]
            survey = dict(roads=roads, prohibited_turns=[], access=dict(PROHIBITION=[], VEHICLE_RESTRICTION=[]) | access)
            return network.Traffic(network.Area(survey, {}, start=1, drives=(((1, 2), (3,)),), any_length=frozenset(any_length))).circuits()

        section = dict(ROAD_ROUTE_ID="2", BOUND="0")
        ban = section | dict(INC_VEH_TYPE="ALL", EXC_VEH_TYPE="")
        self.assertEqual(drive(), [[[1, 2], [3]]])
        self.assertEqual(drive(PROHIBITION=[ban | dict(EXC_VEH_TYPE="FB")]), [[[1, 2], [3]]])
        self.assertEqual(drive(VEHICLE_RESTRICTION=[section | dict(MAX_HEIGHT="4.6m")]), [[[1, 2], [3]]])
        self.assertEqual(drive(VEHICLE_RESTRICTION=[section | dict(BOUND="-1", MAX_HEIGHT="4.0m")]), [[[1, 2], [3]]])
        for access in (dict(PROHIBITION=[ban]), dict(VEHICLE_RESTRICTION=[section | dict(MAX_HEIGHT="4.5m")]),
                       dict(VEHICLE_RESTRICTION=[section | dict(MAX_LENGTH="10")])):
            with self.assertRaisesRegex(ValueError, "cannot follow"):
                drive(**access)
        # Where buses are free of the length limit, every other limit still holds, also one in the same record.
        long = section | dict(MAX_LENGTH="10")
        self.assertEqual(drive(any_length=[2], VEHICLE_RESTRICTION=[long]), [[[1, 2], [3]]])
        for access in (dict(PROHIBITION=[ban]), dict(VEHICLE_RESTRICTION=[long | dict(MAX_HEIGHT="4.2m")]),
                       dict(VEHICLE_RESTRICTION=[long, section | dict(MAX_WEIGHT="16")])):
            with self.assertRaisesRegex(ValueError, "cannot follow"):
                drive(any_length=[2], **access)

    def test_access_limits_on_retained_roads(self):
        # Circuits through Tai Wai, Sau Mau Ping, Ma On Shan, Choi Hung and Tsuen Wan use streets that the game already had.
        for build, sections in ((import_sha_tin_district.area, (58101, 164488)), (import_sai_kung.area, (100164, 61642, 102855)),
                                (import_tsuen_wan.town, (92963, 110711, 57708))):
            area = build()
            records = {int(row["ROAD_ROUTE_ID"]) for rows in area.survey["access"].values() for row in rows}
            self.assertGreater(len(records & area.kept.keys()), 200, "access records of the retained roads")
            turns = {tuple(row[1:]) for row in area.survey["prohibited_turns"]}
            self.assertGreater(sum(area.kept.keys() >= set(turn) for turn in turns), 2000, "turns between retained roads")
            driven = {a for drive in network.Traffic(area).circuits() for arm in drive for a in arm}
            for i in sections:
                for bound in ("0", "1", "-1"):
                    limit = dict(ROAD_ROUTE_ID=str(i), BOUND=bound, MAX_HEIGHT="4.2m")
                    access = area.survey["access"] | dict(VEHICLE_RESTRICTION=[limit])
                    traffic = network.Traffic(dataclasses.replace(area, survey=area.survey | dict(access=access)))
                    with self.subTest(section=i, bound=bound):
                        # District roads follow TD's point order, so a limit on the other bound leaves the circuit open.
                        if area.kept[i].district and bound != "0" and int(bound)*i not in driven:
                            traffic.circuits()
                            continue
                        with self.assertRaisesRegex(ValueError, "cannot follow"):
                            traffic.circuits()

    def test_long_turn_bans(self):
        area = import_sha_tin_district.area()
        lap = [abs(a) for arm in table("sha-tin-district")["drives"][0] for a in arm]
        # TD bans some turns over five sections. The second span runs from the end of the lap into its start.
        for size in (3, 5):
            for start in (0, len(lap)-size+1):
                turn = (lap*2)[start:start+size]
                banned = dataclasses.replace(area, survey=area.survey | dict(prohibited_turns=area.survey["prohibited_turns"] + [[0, *turn]]))
                with self.subTest(turn=turn), self.assertRaisesRegex(ValueError, "cannot follow"):
                    network.Traffic(banned).circuits()

    def test_ramps_together_narrow_a_flat_street(self):
        # Two ramps over a 12 m street. Each alone leaves 7 m of it; side by side they leave 3 m at most.
        street, width, half = np.array([0, 0]), np.array([12., 12.]), np.array([2., 2.])
        for along, expected in (([10, 30], [False, False]), ([10, 10], [True, True])):
            narrow = network.narrowed(street, np.array(along, float), np.array([4., -3.]), half, width, np.array([True, True]))
            self.assertEqual(narrow.tolist(), expected)

    def test_lids_cover_only_the_deep_part(self):
        # Heights are the middle figure. A street stays whole over a road LID_REACH or more below the ground.
        deep = -network.LID_REACH
        for line, expected in (([[0, 0, 0], [10, 2*deep, 0]], [[(5, 0), (10, 0)]]),
                               ([[0, 2*deep, 0], [10, 0, 0]], [[(0, 0), (5, 0)]]),
                               ([[0, -1, 0], [10, -2, 0]], [])):
            self.assertEqual([list(part.coords) for part in network.below_lids(line)], expected)

    def test_verges_under_decks(self):
        old = {1: network.Kept(network.points_line([(5, 0, 0), (5, 0, 20)]), 7, 0)}
        # Only a high deck keeps both shoulders over the street it crosses. Any road that high keeps its rails.
        for height, deck, expected in ((7, True, [3]), (0, True, [0]), (7, False, [4+8])):
            road = dict(points=[[0, height, 10], [10, height, 10]], width=7, deck=deck, tunnel=False)
            network.verge_masks([road], old)
            self.assertEqual(road["verges"], expected)

    def test_rails_beside_other_roads(self):
        """A lane too close to another has room for a rail on its edge. Lanes that touch at one level stay open to each other."""
        for gap, drop, deck, expected in ((1.5, 3, False, 1+8), (.3, 3, False, 1+8), (.3, 0, True, 1), (1.5, 0, True, 1+8), (1.5, 0, False, 1), (3, 3, False, 1+8), (4, 3, False, 1+2)):
            old = {1: network.Kept(network.points_line([(-100, 303-drop, 7+gap), (100, 303-drop, 7+gap)]), 7, 0)}
            road = dict(points=[[0, 303, 0], [10, 303, 0]], width=7, deck=deck, tunnel=False)
            network.verge_masks([road], old)
            with self.subTest(gap=gap, drop=drop, deck=deck):
                self.assertEqual(road["verges"], [expected])

    def test_rails_end_at_a_tunnel(self):
        """A deck that runs into a tunnel has rails up to the portal, and a road beside the deck has them too."""
        def verges(own, other, drop=0):
            line = [[x, 303, 0] for x in range(0, 50, 10)]
            roads = [dict(points=line, width=7, tunnel=False, deck=True) | own,
                     dict(points=[[x, y-drop, z+8.5] for x, y, z in line], width=7, tunnel=False, deck=True) | other]
            network.verge_masks(roads, {})
            return [road["verges"] for road in roads]

        portal = dict(tunnel=True, covered=[2, 4])
        self.assertEqual(verges({}, {}), [[9]*4, [6]*4])
        self.assertEqual(verges(portal, {})[0][:2], [9]*2)
        self.assertEqual(verges({}, portal)[0], [9]*2 + [1]*2)

    def test_barriers_run_on_past_a_split(self):
        """A deck in two sections has a barrier on both edges all the way. Only the edge that another arm leaves from is open."""
        before = [[0, 0], [8, 0], [16, 0]]
        after = [[16, 0], [24, 0], [32, 0]]
        for lines, expected in (([before, after], [[3, 3], [3, 3]]), ([before, after[::-1]], [[3, 3], [3, 3]]),
                                ([before, [[16, 0], [20, 7], [24, 14]]], [[3, 3], [3, 3]]),
                                ([before, after, [[16, 0], [16, 8], [16, 16]]], [[3, 1], [1, 3], [0, 3]]),
                                ([before, after, [[16, 0], [23.5, 2.7], [31, 5.5]]], [[3, 3], [1, 1], [2, 2]]),
                                ([before, after, [[16, 0], [22.1, 5.1], [28.2, 10.3]]], [[3, 3], [1, 1], [2, 2]])):
            roads = [dict(points=[[x, 303, z] for x, z in line], width=7, deck=True, tunnel=False) for line in lines]
            network.verge_masks(roads, {})
            with self.subTest(lines=lines):
                self.assertEqual([road["verges"] for road in roads], expected)
        roads = [dict(points=[[x, 303, z] for x, z in line], width=19, deck=True, tunnel=False) for line in (before, after)]
        network.verge_masks(roads, {})
        self.assertEqual([road["verges"] for road in roads], [[3, 3], [3, 3]], "on a wide deck")


if __name__ == "__main__":
    unittest.main()
