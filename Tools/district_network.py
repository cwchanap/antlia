"""Fit a surveyed road network to the ground: legal turns, heights, headroom and verges."""
from collections import defaultdict
from dataclasses import dataclass, field
from functools import cached_property
import heapq
from itertools import pairwise
import math
from types import SimpleNamespace
from typing import Callable

import numpy as np
from scipy.cluster.hierarchy import DisjointSet
from scipy.sparse import csr_matrix, identity
from scipy.sparse.csgraph import dijkstra
from scipy.sparse.linalg import splu
from scipy.spatial import cKDTree
import shapely as sh
from shapely.geometry import LineString
from shapely.ops import substring

import district_ground as ground
from import_map import local
from import_sha_tin_speed_limits import limit_ranges, projected_events

GRADE = .077
RETAINED_GRADE = .085  # as in the game (ShaTinMaximumGrade)
LANE_GRADE = .15
LANE_WIDTH = 6
MAX_SAMPLE = 4
JOIN_TOLERANCE = .02
HEADROOM = 6.25  # between the surfaces of crossing roads
LID_DEPTH = 4.75  # a road any shallower under a flat city's street shares the street's surface instead
MAX_LIP = .35  # as in the game: the highest drop a vehicle rides over
LID_REACH = 4.5  # a road this far below a flat city's street passes under it, which stays whole
FLUSH = .05  # above or below a retained street that a new road overlaps
HALF_BUS = 1.25  # each side of a bus in the middle of a street's lane, a quarter of the width off the centre
UNDERPASS = 4.4  # a bus passes under a road this far above the street
LONG_DECK = 100  # metres of raised road that are worth a ramp standing in one lane of a flat city's street
BY_RAMP = 2.6  # of a street that a bus needs to get past such a ramp
PAST_RAMPS = 3.2  # of a street that must stay clear of all its ramps together
BUS_LENGTH = 12  # ramps closer than half of this along a street cannot be steered between
GUIDED_LANE = 1.8  # from the centre of a street to the left, where the game's guided drives run
SUNK = .25  # a road any shallower counts as at street level
LANES = 6.75  # between the centrelines of roads whose lanes overlap
EASING = .18  # what the final fit can take from the headroom at a crossing
BEND = .05  # change of grade at one vertex. From .09 on, a tyre of the game's bus hangs 15 cm over the road
LEVEL = .01  # between the surfaces of overlapping lanes
SHOULDER = .1  # between carriageways that share a shoulder, and across the inside of a sharp bend
CUT = (8, 60), (.8, .5)  # share of a climb that is too steep taken as a cutting, by height; the rest is an embankment
SINK = .5  # share of the headroom at a crossing dug out below, the rest as a higher bridge
STACKED = 5.9  # between carriageways that run above each other
SHARED = 3.8  # between side-by-side carriageways that come together on one surface
EDGES = .5  # the same where only the outer lanes of a wide road overlap. Beside a ramp they are missing in the game instead
COVER = 7.2  # from the ground down to the road in a bore
LINING = 5.6  # from the road up to the ceiling of a bore, as in the game (ShaTinTunnelHeight)
BORE = 5.8  # from the ground down to the road where the lining begins
RIM = .3  # opening in the flat city beside the edge of a road below it
SHORTEST = 40  # metres of lining that make a tunnel. A shorter one stays an open cut
OFFSHORE = (0, 700), (0, 25)  # depth of the sea over a bore that dives below it, by the distance from the shore


@dataclass
class Kept:
    """A road the game already has. Its line holds x, z and the height."""
    line: LineString
    width: float
    level: int
    deck: bool = False
    way: int | None = None  # 1 along the line, -1 against it, 0 both, None unknown
    district: bool = False  # of another district, whose junctions are level too
    guided: bool = True  # False for a city street that no guided drive passes


@dataclass
class Area:
    """One survey, the roads around it, and its reviewed exceptions to the general rules."""
    survey: dict
    kept: dict
    start: int
    drives: tuple = ()  # signed sections that each guided circuit passes, out and back
    beyond: dict = field(default_factory=dict)  # roads of the districts baked later, with flat lines
    underpasses: tuple = ()  # roads of the other districts that dive in the open below the streets of this one
    exits: tuple = ()  # the ends of other roads left out of the game, where a drive may still come and go
    loose: int = 0  # reviewed stubs, private roads and map limits that have no legal round trip
    lanes: frozenset = frozenset()  # streets too narrow and steep for buses
    any_length: frozenset = frozenset()  # sections whose length limit does not hold for franchised buses
    widths: dict = field(default_factory=dict)  # of the sections that are not as wide as their kind
    inverted: frozenset = frozenset()  # crossings with the TD levels the wrong way round
    flush: frozenset = frozenset()  # crossings on one surface, too close to a join to bridge: a new road, then the other
    shoulders: frozenset = frozenset()  # carriageways that share a shoulder
    twins: frozenset = frozenset()  # hillside streets whose two carriageways share one surface
    merged: frozenset = frozenset()  # forks whose arms share a surface although their first fits differ
    frontage: frozenset = frozenset()  # narrow streets and the ramps beside them, which keep their own heights where the asphalt parts
    apart: frozenset = frozenset()  # viaducts over the edge of a road that their first fits do not clear
    recessed: frozenset = frozenset()  # bores whose mouths a lower road cuts out of the hill
    tunnels: dict = field(default_factory=dict)  # the underground stretch, in metres along it, of a section that TD's level puts above ground
    alignments: dict = field(default_factory=dict)  # local offsets to fit the game's full-width lanes between junctions
    bend: float = BEND  # change of grade at one sample
    fixed_lanes: bool = False  # streets fitted to the original two-lane envelope, without extra outer lanes
    adjust: Callable = lambda network: ()  # fixes heights and aprons, and returns extra (top, base) vertices
    flat: bool = False  # a flat city, where roads that the grades cannot part meet on one surface
    keep_clear: frozenset = frozenset()  # retained streets, besides the guided ones, where no new ramp may stand
    upright: frozenset = frozenset()  # long flyovers that stay up although they would come down on a street that stays clear
    closed: frozenset = frozenset()  # retained turns between carriageways that a flyover's ramps cut through
    limits: dict = field(default_factory=dict)  # speed limits along the sections whose TD records overlap or stray from the road
    viaducts: frozenset = frozenset()  # names of roads that stand on piers where the ground falls away below them
    undersea: frozenset = frozenset()  # bores that dive below the sea instead of staying above the water

    def around(self):
        """The roads of the game and of the neighbouring districts, without the bores under those."""
        return self.kept | {i: road for i, road in self.beyond.items() if road.level >= 0}


def points_line(points):
    return LineString([(x, z, y) for x, y, z in points])


def surveyed_roads(survey, widths={}):
    """The roads of a district before their heights are known. They still open the verges and clear the scenery beside them."""
    return {r[0]: Kept(LineString(r[5]), widths.get(r[0], carriageway(r[3])), r[4], district=True) for r in survey["roads"]}


def baked_roads(name, source=None):
    """The baked roads of a district at their heights, with TD's levels: an unlined end of a bore is not marked in the table."""
    levels = {r[0]: r[4] for r in ground.read((source or name)+"-source")["roads"]}
    return {r["id"]: Kept(points_line(r["points"]), r["width"], levels.get(r["id"], 0), r["deck"], int(r["one_way"]), True)
            for r in ground.read(name)["roads"]}


def carriageway(way):
    return 7.4 if way == 1 else 6.8


def wider(width):
    """How much farther from its centreline the edge of a road lies than that of a two-lane one, for which the distances here are set."""
    return np.maximum(0, np.asarray(width)/2-3.7)


def city_roads(rows):
    """Retained city streets with their exact game heights."""
    data = ground.read("drive-directions")
    guided = {section.lstrip("-") for arms in data["paths"].values() for arm in arms for section in arm}
    return {r["id"]: Kept(points_line(r["points"]), r["width"], -1 if r["tunnel"] else r["source_level"], r["elevated"],
                          data["directions"][r["id"]], guided=r["id"] in guided) for r in rows}


def kowloon_roads():
    """The city streets that the game holds under their TD section number."""
    area = ground.read("kowloon-area-roads")
    rows = {r["id"]: r for r in (*ground.read("cross-harbour-runtime")["roads"], *area["roads"], *area["reprofiled_roads"])}
    return {int(k[3:]): road for k, road in city_roads(rows.values()).items() if k.startswith("TD_")}


def endpoint_labels(ends, positions):
    groups = DisjointSet(ends)
    for a, b in sorted(cKDTree(positions).query_pairs(JOIN_TOLERANCE)):
        groups.merge(ends[a], ends[b])
    return {end: groups[end] for end in ends}


class Traffic:
    """Direct turns between directed sections. A negative id runs against the stored points."""

    def __init__(self, area):
        self.area, survey = area, area.survey
        self.lines = {r[0]: LineString(r[5]) for r in survey["roads"]}
        if len(self.lines) != len(survey["roads"]) or self.lines.keys() & area.kept.keys():
            raise ValueError("Duplicate district or retained section")
        lines = self.lines | {i: road.line for i, road in area.kept.items()}
        ends = [(i, k) for i in lines for k in (0, -1)]
        outer = [(("beyond", i), k) for i in area.beyond for k in (0, -1)]
        points = [lines[i].coords[k][:2] for i, k in ends] + [area.beyond[i].line.coords[k] for (_, i), k in outer] + [*area.exits]
        outer += [("exit", n) for n in range(len(area.exits))]
        labels = endpoint_labels(ends+outer, points)
        self.city = {labels[i, k] for i, k in outer} | {labels[i, k] for i in area.kept for k in (0, -1)}
        self.start, self.end, self.length = {}, {}, {i: line.length for i, line in lines.items()}
        ways = {r[0]: {1: 0, 3: 1}[r[3]] for r in survey["roads"]} | {i: road.way for i, road in area.kept.items()}
        for i, way in ways.items():
            if way in (0, 1):
                self.start[i], self.end[i] = labels[i, 0], labels[i, -1]
            if way in (0, -1):
                self.start[-i], self.end[-i] = labels[i, -1], labels[i, 0]
        arms, leaving = defaultdict(int), defaultdict(list)
        for end in ends:
            arms[labels[end]] += 1
        for a, node in self.start.items():
            leaving[node].append(a)
        banned = {tuple(row[1:]) for row in survey["prohibited_turns"]}
        # Drivers turn round at the end of a road that leads nowhere else.
        self.moves = {a: {b for b in leaving[node] if (b != -a or arms[node] == 1) and (abs(a), abs(b)) not in banned}
                      for a, node in self.end.items()}

    def without_round_trip(self):
        """Sections lacking a way in or out under one-way and direct turn rules.

        This classifies streets for the road bake. Only circuits() checks vehicle
        restrictions and bans spanning multiple turns on a complete drive.
        """
        back = defaultdict(set)
        for a, turns in self.moves.items():
            for b in turns:
                back[b].add(a)

        def reach(edges, nodes):
            pending = [a for a, node in nodes.items() if abs(a) in self.lines and (node in self.city or a == self.area.start)]
            seen = set(pending)
            while pending:
                new = {a for a in edges[pending.pop()] if abs(a) in self.lines} - seen
                seen |= new
                pending.extend(new)
            return seen

        return self.lines.keys() - {abs(a) for a in reach(self.moves, self.start) & reach(back, self.end)}

    def trace(self, stops):
        """The shortest path through these sections under one-way and direct turn rules."""
        drive = stops[:1]
        for goal in stops[1:]:
            best, queue = {drive[-1]: 0}, [(0, drive[-1], ())]
            while queue:
                cost, at, path = heapq.heappop(queue)
                if at == goal and path:
                    drive.extend(path)
                    break
                for b in self.moves[at] if cost <= best[at] else ():
                    total = cost + self.length[abs(b)]
                    if total < best.get(b, math.inf) or b == goal:
                        best[b] = total
                        heapq.heappush(queue, (total, b, (*path, b)))
            else:
                raise ValueError(f"No directed path from {drive[-1]} to {goal}")
        return drive

    def circuits(self):
        """Out and back along legal turns that a full-size bus can make."""
        survey, drives = self.area.survey, []
        banned = [row for row in survey["access"]["PROHIBITION"]
                  if {"ALL", "FB"} & set(row["INC_VEH_TYPE"].split(",")) and "FB" not in row["EXC_VEH_TYPE"].split(",")]
        # The stock bus fits a 4.6 m clearance and an 11 m length limit.
        banned += [row for row in survey["access"]["VEHICLE_RESTRICTION"]
                   if any(float(row.get(k, "99").rstrip("m ")) < v for k, v in (("MAX_HEIGHT", 4.6), ("MAX_LENGTH", 11), ("MAX_WEIGHT", 24))
                          if k != "MAX_LENGTH" or int(row["ROAD_ROUTE_ID"]) not in self.area.any_length)]
        # Most city streets run against TD's point order, so a limit on one bound closes them both ways.
        city = {i for i, road in self.area.kept.items() if not road.district}
        closed = {way*i for i, bound in ((int(row["ROAD_ROUTE_ID"]), row["BOUND"]) for row in banned) for way in (1, -1)
                  if i in city or bound in ("0", str(way))}
        longer = [row[1:] for row in survey["prohibited_turns"] if len(row) > 3]
        for stops in self.area.drives:
            outward, homeward = (self.trace(list(arm)) for arm in stops)
            lap = outward + homeward
            ids = [abs(a) for a in lap]*2
            if any(b not in self.moves[a] for a, b in pairwise(lap + lap[:1])):
                raise ValueError(f"The arms of the drive from {lap[0]} do not meet")
            if closed & set(lap) or any(ids[k:k+len(turn)] == turn for turn in longer for k in range(len(lap))):
                raise ValueError(f"A bus cannot follow the drive from {lap[0]}")
            drives.append([outward, homeward])
        return drives


def section_samples(line):
    count = max(1, math.ceil(line.length / MAX_SAMPLE))
    return sh.get_coordinates(sh.line_interpolate_point(line, np.linspace(0, 1, count+1), normalized=True))


class Slopes:
    """Height limits between vertices: climbs along the road, and headroom between roads."""

    def __init__(self, count, links, over):
        cost = {}
        for u, v, c in links:
            for pair in ((u, v), (v, u)):
                cost[pair] = min(c, cost.get(pair, math.inf))
        u, v = np.array(list(cost), dtype=int).T
        # Sparse graphs drop zero weights.
        self.graph = csr_matrix((np.maximum(np.fromiter(cost.values(), float), 1e-9), (u, v)), shape=(count+1, count+1))
        self.top, self.base, self.gap = (np.array(column) for column in zip(*over)) if over else (np.zeros(0, int),)*2 + (np.zeros(0),)

    def raised(self, heights, top=None, base=None):
        """The lowest profile above these heights that keeps the climbs, and the headroom if given."""
        h = np.array(heights, dtype=float)
        for _ in range(80):
            known, peak = np.flatnonzero(np.isfinite(h)), np.max(h[np.isfinite(h)], initial=0)+1
            graph = csr_matrix((np.r_[self.graph.data, peak-h[known]], np.r_[self.graph.indices, known],
                                np.r_[self.graph.indptr[:-1], self.graph.indptr[-1]+len(known)]), shape=self.graph.shape)
            h = peak - dijkstra(graph, indices=len(h))[:-1]
            if top is None:
                return h
            target = h[base]+self.gap
            short = target > h[top]+1e-6
            if not short.any():
                return h
            np.maximum.at(h, top[short], target[short])
        raise ValueError("Unsatisfiable clearance cycle at " + str(np.unique(top[short])[:12]))

    def fit(self, desired, low, high, shallow, cut):
        """Share the cut and fill within the grades, then part the crossing roads. The highest, the lowest and the
        mean of profiles that keep every limit keep them too."""
        floor, ceiling = self.raised(low, self.top, self.base), -self.raised(-high, self.base, self.top)
        if (floor > ceiling+1e-4).any():
            worst = np.argsort(ceiling-floor)
            raise Conflict(worst[(floor > ceiling+1e-4)[worst]], floor-ceiling)
        floor = np.maximum(floor, np.minimum(self.raised(shallow, self.top, self.base), ceiling))
        middle = -self.raised(-(cut*-self.raised(-desired) + (1-cut)*self.raised(desired)))
        middle = np.clip(middle, floor, ceiling)
        lifted, dug = self.raised(middle, self.top, self.base), -self.raised(-middle, self.base, self.top)
        return SINK*np.maximum(dug, floor) + (1-SINK)*np.minimum(lifted, ceiling)


def both_ways(links):
    steps = defaultdict(list)
    for u, v, cost in links:
        steps[u].append((v, cost))
        steps[v].append((u, cost))
    return steps


def within(steps, start, climb):
    """The vertices whose height can differ from this one by less than the climb, with the possible difference."""
    best, queue = {start: 0}, [(0, start)]
    while queue:
        cost, at = heapq.heappop(queue)
        for n, step in steps[at] if cost <= best[at] else ():
            total = cost + max(step, 1e-9)
            if total < min(climb, best.get(n, math.inf)):
                best[n] = total
                heapq.heappush(queue, (total, n))
    return best


class Conflict(ValueError):
    def __init__(self, vertices, short):
        super().__init__(f"No profile fits between the fixed heights at {len(vertices)} vertices")
        self.vertices, self.short = vertices, short


class Network:
    """The survey sampled every few metres, with one shared vertex at each junction."""

    def __init__(self, area, lines):
        self.area, self.lines = area, lines
        self.names = {r[0]: r[1] for r in area.survey["roads"]}
        self.level = {r[0]: r[4] for r in area.survey["roads"]}
        self.width = {r[0]: LANE_WIDTH if r[1] in area.lanes else carriageway(r[3]) for r in area.survey["roads"]} | area.widths
        samples = {i: section_samples(line) for i, line in lines.items()}
        # Some TD junctions differ by a millimetre after projection.
        ends = [p for xy in samples.values() for p in (xy[0], xy[-1])]
        for index, representative in endpoint_labels(range(len(ends)), ends).items():
            ends[index][:] = ends[representative]
        lookup, self.paths, self.junctions = {}, {}, defaultdict(list)
        for i, xy in samples.items():
            self.paths[i] = path = np.array([lookup.setdefault(tuple(p), len(lookup)) for p in xy])
            for end in (0, -1):
                self.junctions[path[end]].append(i)
        self.xy = np.array(list(lookup))
        self.owner = np.empty(len(self.xy), dtype=int)
        self.tangent = np.empty_like(self.xy)
        for i, path in self.paths.items():
            delta = np.gradient(self.xy[path], axis=0)
            self.owner[path], self.tangent[path] = i, delta / np.linalg.norm(delta, axis=1)[:, None]

        self.low, self.high = np.full(len(self.xy), -np.inf), np.full(len(self.xy), np.inf)
        self.anchors = self.retained_joins()
        self.station = {i: np.r_[0, np.cumsum(np.linalg.norm(np.diff(self.xy[path], axis=0), axis=1))] for i, path in self.paths.items()}
        # The part of each path that runs underground, and the level of each vertex.
        self.bores = {i: slice(None) for i in self.paths if self.level[i] < 0}
        self.bores |= {i: slice(*np.searchsorted(self.station[i], stretch)) for i, stretch in area.tunnels.items()}
        self.tier = np.array([self.level[i] for i in self.owner])
        for i in area.tunnels:
            self.tier[self.paths[i][self.bores[i]]] = -1
        # The roads of other districts that end at each junction count as its arms. The city streets keep their slopes.
        others = [road for road in (*area.kept.values(), *area.beyond.values()) if road.district]
        ends, nodes = [road.line.coords[k][:2] for road in others for k in (0, -1)], list(self.junctions)
        self.outer = dict(zip(nodes, cKDTree(np.asarray(ends).reshape(-1, 2)).query_ball_point(self.xy[nodes], JOIN_TOLERANCE, return_length=True)))
        self.ground = ground.height_at(self.xy, ground.natural())
        self.water = ground.water_level(self.xy)
        # The sea bed over these bores falls away from the shore.
        self.seabed = np.full(len(self.xy), np.nan)
        for i in area.undersea:
            below = self.paths[i][np.isfinite(self.water[self.paths[i]])]
            offshore = sh.distance(sh.points(self.xy[below]), ground.sea().boundary)
            self.seabed[below] = self.water[below] - np.interp(offshore, *OFFSHORE)
        self.desired = np.maximum(.35, self.ground)
        bridged = np.isfinite(self.water) & (self.tier >= 0)
        self.low[bridged] = self.water[bridged] + 2.4
        self.cut = np.interp(self.ground, *CUT)
        # Only tunnels dive under the flat ground, or roads that join lower ones.
        self.shallow = np.where(self.tier >= 0, np.minimum(.2, self.ground), -np.inf)
        self.grade = {i: LANE_GRADE if self.names[i] in area.lanes else GRADE for i in lines}
        self.apron = {i: self.junction_distance(i) for i in lines}
        for i, path in self.paths.items():
            if self.level[i] > 0:
                raised = np.delete(path, self.bores.get(i, slice(0)))
                self.desired[raised] = np.maximum(self.desired[raised], 6*self.level[i])

    def at(self, i, x, z):
        """The vertex of a section nearest to a position."""
        return self.paths[i][np.linalg.norm(self.xy[self.paths[i]]-(x, z), axis=1).argmin()]

    def retained_joins(self):
        """Fix the district ends of retained roads at their game heights."""
        ends = np.array([p for road in self.area.kept.values() for p in (road.line.coords[0], road.line.coords[-1])])
        distance, nearest = cKDTree(ends[:, :2]).query(self.xy[list(self.junctions)])
        anchors = {}
        for vertex, d, at in zip(self.junctions, distance, nearest):
            if d <= JOIN_TOLERANCE:
                self.xy[vertex], anchors[vertex] = ends[at, :2], ends[at, 2]
        return anchors

    def sharp(self, node):
        """Keep the curb lanes at the same height on tight two-arm turns."""
        arms = self.junctions[node]
        if len(arms) != 2:
            return False
        a, b = (self.xy[self.paths[i][1 if self.paths[i][0] == node else -2]] - self.xy[node] for i in arms)
        return a @ b > -.82 * np.linalg.norm(a) * np.linalg.norm(b)

    def junction_distance(self, i):
        """Metres from each segment to the nearest level apron, across which the shoulders of a junction meet."""
        path, station = self.paths[i], self.station[i]
        run = np.full(len(path)-1, np.inf)
        for v, distances in ((path[0], station), (path[-1], station[-1]-station)):
            joined = v in self.anchors and (station[-1] > 35 or self.anchors[v] == 0)
            if len(self.junctions[v]) + self.outer[v] > 2 or joined or self.sharp(v):
                run = np.minimum(run, (distances[:-1] + distances[1:])/2)
        return run

    def bore_levels(self, floor):
        """Tunnels run straight between their portals, but dive under the ground as soon as the grade allows."""
        if not self.bores:
            return
        bores = {i: self.paths[i][part] for i, part in self.bores.items()}
        index = {v: n for n, v in enumerate(sorted({v for path in bores.values() for v in path}))}
        edges = [(index[u], index[v], d) for i, path in bores.items() for (u, v), d in zip(pairwise(path), np.diff(self.station[i][self.bores[i]]))]
        u, v, d = (np.array(column) for column in zip(*edges))
        graph = csr_matrix((np.r_[d, d], (np.r_[u, v], np.r_[v, u])), shape=(len(index),)*2)
        ends = {v for i in self.area.tunnels for v in bores[i][[0, -1]]}
        portals = [v for v in index if v in ends or v in self.junctions and any(self.level[i] >= 0 for i in self.junctions[v]) or v in self.anchors]
        reach = dijkstra(graph, indices=[index[v] for v in portals])
        mouth = np.array([self.anchors.get(v, max(self.desired[v], floor[v])) for v in portals])[:, None]
        weight = 1/np.maximum(reach, 1e-3)
        straight = (weight*mouth).sum(axis=0)/weight.sum(axis=0)
        depth = np.array([max(0, self.ground[v]) if np.isnan(self.seabed[v]) else self.seabed[v] for v in index]) - COVER
        steepest = (mouth - .07*reach).max(axis=0)
        # Nor does it dive into the open sea: a mouth offshore stays above the water until the shore.
        afloat = np.array([self.water[v] <= ground.WATERLINE and np.isnan(self.seabed[v]) for v in index])
        if afloat.any():
            self.low[np.array(list(index))[afloat]] = .35
            steepest = np.maximum(steepest, .35 - .07*dijkstra(graph, indices=np.flatnonzero(afloat), min_only=True))
        for v, height, limit in zip(index, np.maximum(np.minimum(straight, depth), steepest), np.maximum(depth, steepest)):
            self.desired[v] = height
            if not self.area.flat:
                self.high[v] = min(self.high[v], limit+.3)
        # The approaches dive earlier where a building stands close to the mouth.
        # A flat city's underpasses are too short to be held to this.
        if self.area.flat:
            return
        bore = np.array(list(index))
        below = bore[np.unique(ground.buildings().query(sh.points(self.xy[bore]), predicate="dwithin", distance=4.3)[0])]
        self.high[below] = np.minimum(self.high[below], self.ground[below]-BORE)

    def cut_ground(self, heights):
        """The ground above each vertex once the roads around the bores are cut into the hills."""
        bores = sh.multipoints(self.xy[[v for i, path in self.paths.items() if self.level[i] < 0 for v in path]])
        # Not the bores' own open ends: each cut would move its mouth further in.
        rows = [(np.column_stack((self.xy[path, 0], heights[path], self.xy[path, 1])), self.width[i], False)
                for i, path in self.paths.items() if self.level[i] >= 0]
        rows += [(np.array(road.line.coords)[:, [0, 2, 1]], road.width, True) for road in self.area.kept.values() if road.level >= 0]
        high, _ = ground.road_limits(row for row in rows if sh.dwithin(bores, sh.linestrings(row[0][:, [0, 2]]), 200))
        return ground.height_at(self.xy, np.minimum(ground.natural(), high))

    def lining(self, i, heights, over):
        """The first and the last point of the part of a bore that lies below the ground."""
        path, station, part = self.paths[i], self.station[i], self.bores[i]
        deep = np.arange(len(path))[part][(np.maximum(0, over[path])-heights >= BORE)[part]]
        if len(deep) and np.ptp(station[deep]) >= SHORTEST:
            return [int(deep[0]), int(deep[-1])]
        return None

    def level_at(self, i, p):
        """The level of a road where it crosses another."""
        if i in self.area.kept:
            return self.area.kept[i].level
        start, end = self.area.tunnels.get(i, (1, 0))
        return -1 if start <= self.lines[i].project(sh.Point(p)) <= end else self.level[i]

    def crossings(self):
        """Actual crossings, never a shared end, with the samples that need headroom."""
        spans, over, self.beside_retained = [], [], []
        fixed = {i: road for i, road in self.area.kept.items()}
        ids = [*self.lines, *fixed]
        geometry = np.array([*self.lines.values(), *(sh.force_2d(road.line) for road in fixed.values())])
        ends = [{(round(x, 1), round(y, 1)) for x, y in (g.coords[0], g.coords[-1])} for g in geometry]
        for a, b in sh.STRtree(geometry).query(geometry[:len(self.lines)], predicate="crosses").T:
            if a >= b:
                continue
            i, j = ids[a], ids[b]
            for point in sh.get_parts(geometry[a].intersection(geometry[b])):
                p = np.array(sh.get_coordinates(point)[0])
                # Two surveyed ends can straddle a rounding boundary while sharing a junction.
                if (any(math.dist(p, q) < .2 for q in ends[a] & ends[b]) or
                        all(min(math.dist(p, geometry[k].coords[e]) for e in (0, -1)) < JOIN_TOLERANCE for k in (a, b))):
                    continue
                level, other = self.level_at(i, p), self.level_at(j, p)
                if level == other:
                    # Ends that round apart still meet.
                    if ends[a] & ends[b] or all(any(math.dist(p, q) < .2 for q in ends[k]) for k in (a, b)):
                        continue
                    raise ValueError(f"Unreviewed crossing between {i} and {j} at {p.round()}")
                upper, lower = (i, j) if (level > other) != bool({(i, j), (j, i)} & self.area.inverted) else (j, i)
                # Span the bus and both shoulders, not just the centreline, and the outer lanes of a wide road in the hills.
                width = {k: 0 if self.area.flat or self.area.fixed_lanes else self.width[k] if k in self.width else fixed[k].width for k in (i, j)}
                near = {k: self.paths[k][np.linalg.norm(self.xy[self.paths[k]]-p, axis=1) <= max(8, width[other]/2+3)]
                        for k, other in ((i, j), (j, i)) if k in self.paths}
                if any(not len(n) for n in near.values()):
                    raise ValueError("Missing bridge samples")
                if (i, j) in self.area.flush or j in near and (j, i) in self.area.flush:
                    if j in near:
                        over += [link for t in near[i] for v in near[j] for link in ((t, v, 0.0), (v, t, 0.0))]
                    else:
                        self.low[near[i]] = self.high[near[i]] = fixed[j].line.interpolate(fixed[j].line.project(sh.Point(p))).z
                    continue
                spans.append([upper, lower, *p.round(3).tolist()])
                if j in near:
                    over += [(t, v, HEADROOM) for t in near[upper] for v in near[lower]]
                else:
                    height, room = fixed[j].line.interpolate(fixed[j].line.project(sh.Point(p))).z, HEADROOM-EASING
                    floor, ceiling = (height+room, np.inf) if upper == i else (-np.inf, height-room)
                    if self.area.flat:
                        self.beside_retained.append(((i, j) if upper == i else (j, i), near[i], floor, ceiling, height))
                    else:
                        self.low[near[i]] = np.maximum(self.low[near[i]], floor)
                        self.high[near[i]] = np.minimum(self.high[near[i]], ceiling)
        return sorted(spans), over

    def forks(self, beside, steps, reach=LANES):
        """The pairs of vertices on two arms of a junction, from the junction to one step past where their lanes part."""
        near = {node: [node, *(v for v, _ in steps[node])] for node in self.junctions}
        found = {(u, v) for around in near.values() for u in around for v in around if (u, v) in beside}
        pending = list(found)
        while pending:
            u, v = pending.pop()
            if beside[u, v] > reach:
                continue
            for a in (u, *(n for n, _ in steps[u])):
                for b in (v, *(n for n, _ in steps[v])):
                    pair = (a, b) if a < b else (b, a)
                    if pair in beside and pair not in found:
                        found.add(pair)
                        pending.append(pair)
        return found

    def neighbours(self, h, links, over):
        """Tell side-by-side carriageways, which share a surface, from roads stacked above each other."""
        more, sideways, stacked = wider([self.width[i] for i in self.owner]), [], []
        if self.area.fixed_lanes:
            more.fill(0)
        u, v = cKDTree(self.xy).query_pairs(8.3+2*more.max(), output_type="ndarray").T
        gap, extra = self.xy[v]-self.xy[u], more[u]+more[v]
        along = np.maximum(abs((gap*self.tangent[u]).sum(axis=1)), abs((gap*self.tangent[v]).sum(axis=1)))
        gap = np.linalg.norm(gap, axis=1)
        near = (self.owner[u] != self.owner[v]) & (along <= 4.2) & (gap <= 8.3+extra)
        # Separate single-lane flyovers once the asphalt parts (Canal Road).
        widths = np.array([self.width[i] for i in self.owner])
        frontage = np.isin(self.owner, list(self.area.frontage))
        narrow = (np.maximum(widths[u], widths[v]) <= 4) | frontage[u] & frontage[v]
        near &= ~narrow | (gap**2-along**2 <= ((widths[u]+widths[v])/2)**2)
        beside = {(a, b): row for a, b, *row in zip(*(column[near].tolist() for column in (u, v, gap, along, extra)))}
        steps = both_ways(links)
        fork = self.forks({pair: gap for pair, (gap, _, _) in beside.items() if gap < LANES+.85}, steps)
        # A ramp may climb beside the outer lanes of the wide road that it leaves.
        ramp = {pair for pair in self.forks({pair: gap for pair, (gap, _, _) in beside.items()}, steps, math.inf) if beside[pair][0] > 8.3}
        for (u, v), (gap, along, extra) in beside.items():
            i, j = sorted((self.owner[u], self.owner[v]))
            apart, shoulder = abs(h[u]-h[v]), (i, j) in self.area.shoulders
            aside = math.sqrt(max(0, gap*gap - along*along))
            if (i, j) in self.area.apart and (u, v) not in fork:
                stacked.append((u, v, STACKED) if self.tier[u] > self.tier[v] else (v, u, STACKED))
            elif self.tier[u] != self.tier[v] and apart >= SHARED and (u, v) not in fork and (u, v) not in ramp and (i, j) not in self.area.merged:
                stacked.append((u, v, STACKED) if h[u] > h[v] else (v, u, STACKED))
            elif u not in self.anchors and v not in self.anchors and (
                    (u, v) in fork or aside < (7.15 if shoulder else LANES) and
                    (apart < SHARED or (i, j) in self.area.merged or self.names[i] == self.names[j] in self.area.twins) or
                    extra > 0 and aside < LANES+extra and apart < EDGES):
                cost = (along+.13)*GRADE
                sideways.append((u, v, min(SHOULDER, cost) if shoulder else cost))
        # Ramps part before one crosses the other, and stay free to come together at their shared end.
        beside, parted = both_ways(sideways), set()
        for top, base in {(top, base) for top, base, _ in over}:
            below = within(steps, base, HEADROOM)
            parted |= {(u, v) for u, climb in within(steps, top, HEADROOM).items() for v, cost in beside[u]
                       if climb+below.get(v, math.inf)+cost < HEADROOM}
        sideways = [link for link in sideways if not {link[:2], link[1::-1]} & parted]
        steps = both_ways(links + sideways)
        return sideways, [pair for pair in stacked if pair[1] not in within(steps, pair[0], STACKED)]

    def meet_retained(self, h, links):
        """Share the surface of the retained streets that a new road overlaps, and return their heights there."""
        roads = list(self.area.kept.values())
        index = sh.STRtree([road.line for road in roads])
        points = sh.points(self.xy)
        half = np.array([self.width[i]/2-wider(self.width[i]) for i in self.owner])  # its outer lanes may be missing there
        at, k = index.query(points, predicate="dwithin", distance=max(road.width for road in roads)/2+half.max()+1)
        lines, width = index.geometries[k], np.array([road.width/2 for road in roads])[k]
        along = sh.line_locate_point(lines, points[at])
        height = sh.get_z(sh.line_interpolate_point(lines, along))
        # A street does not reach past its ends.
        overlap = np.where((along > .01) & (along < sh.length(lines)-.01), width+half[at]+.35-sh.distance(lines, points[at]), 0)
        streets, shared = defaultdict(list), dict(self.anchors)
        for v, share, y, n in zip(at, overlap, height, k):
            # A flat city holds a flyover above the streets that run below it, whatever the first fit made of it.
            if self.area.flat and roads[n].level != self.tier[v]:
                continue
            if share > 0 and v not in self.anchors:
                streets[v].append((share, y))

        def meet(v, near, reach, edge):
            """The top surface counts where two streets overlap."""
            same = [y for share, y in streets[v] if abs(near-y) < reach and share > edge]
            if same:
                shared[v] = max(same)
            return bool(same)

        for v in list(streets):
            meet(v, h[v], 3, .7)  # the lanes keep clear of the outermost edge of the asphalt
        # An arm of a fork stays on the street until its lanes part from it.
        steps, pending = both_ways(links), list(shared)
        while pending:
            v = pending.pop()
            pending += [n for n, _ in steps[v] if n not in shared and meet(n, shared[v], 1, 0)]
        return shared

    def surfacing(self, h, links):
        """Where a flat city's ground street lies over a new road of another level that is too shallow to pass below it,
        the two share one surface, as far along as that keeps the road shallow."""
        spans = [LineString([a, b]) for road in self.area.kept.values() for a, b in pairwise(road.line.coords)
                 if max(abs(a[2]), abs(b[2])) < .05]
        widths = np.array([road.width/2 for road in self.area.kept.values() for a, b in pairwise(road.line.coords)
                           if max(abs(a[2]), abs(b[2])) < .05])
        at, k = sh.STRtree(spans).query(sh.points(self.xy), predicate="dwithin", distance=widths.max())
        distance = sh.distance(np.array(spans)[k], sh.points(self.xy[at]))
        # Only a road whose centreline the street covers: one that just clips its edge is free to dive, behind a wall.
        under = {int(v) for v in at[distance < widths[k]] if self.tier[v] != 0}
        # Carriageways side by side at one height move together, or one would stand inside the other's bore.
        half = np.array([self.width[i]/2 for i in self.owner])
        a, b = sh.STRtree(sh.points(self.xy)).query(sh.points(self.xy), predicate="dwithin", distance=2*half.max())
        close = (np.hypot(*(self.xy[a]-self.xy[b]).T) < half[a]+half[b]) & (abs(h[a]-h[b]) < .5) & (self.owner[a] != self.owner[b])
        beside = defaultdict(set)
        for v, w in zip(a[close].tolist(), b[close].tolist()):
            beside[v].add(w)
        steps, pending = both_ways(links), [v for v in under if -LID_DEPTH < h[v] < -.05]
        found = set(pending)
        while pending:
            v = pending.pop()
            near = under & within(steps, v, LID_DEPTH).keys()
            if v in under:  # not from a twin's vertex, or the pairs would hand it down the whole tunnel
                near |= beside[v]
            pending += near - found
            found |= near
        return dict.fromkeys(found - self.anchors.keys(), 0.0)

    def hold(self, shared, links):
        """Fix the heights shared with the retained streets, raised where a new road needs more length to climb to them.
        In a flat city, a road that cannot climb to a street passes it at its own height."""
        slopes, v, y = Slopes(len(self.xy), links, []), np.array(list(shared)), np.array(list(shared.values()))
        known = np.full(len(self.xy), -np.inf)
        known[list(self.anchors)] = -np.array(list(self.anchors.values()))
        within_reach = np.minimum(y, -slopes.raised(known)[v])
        known[v] = within_reach
        eased = slopes.raised(known)[v]
        if self.area.flat:
            unreachable = [int(n) for n in v[abs(eased-y) > .15] if n not in self.anchors]
            if unreachable:
                for n in unreachable:
                    del shared[n]
                return self.hold(shared, links)
        if abs(eased-y).max() > .15:
            worst = abs(eased-y).argmax()
            raise ValueError(f"{self.owner[v[worst]]} cannot follow the retained street at {self.xy[v[worst]].round()}")
        slack = np.where(np.isin(v, list(self.anchors)), 0, np.maximum(0, FLUSH-abs(eased-y)))
        # Not below the flat city ground, which would have to be cut open there.
        self.desired[v], self.low[v], self.high[v] = eased, np.maximum(eased-slack, np.minimum(eased, 0)), eased+slack

    def climbs(self, shared):
        """The most that each segment can climb. Junctions are level, except where a retained street slopes through them."""
        links = []
        for i, path in self.paths.items():
            run = np.diff(self.station[i])
            level = run*self.grade[i]*np.clip((self.apron[i]-7)/14, 0, 1)
            for u, v, d, climb in zip(path[:-1], path[1:], run, level):
                if u in shared and v in shared and abs(shared[u]-shared[v]) > climb:
                    climb = RETAINED_GRADE*d
                links.append((u, v, float(climb)))
        return links

    def parting(self, links, over):
        """The headroom to ask for: between new roads, and as the lowest and highest heights beside retained ones.
        A flat city asks only what the grades can give: where two roads cannot part, they meet on one surface, and
        where they cannot meet either, their heights stay free."""
        low, high = self.low, self.high
        if not self.area.flat:
            return over, low, high
        groups = defaultdict(lambda: ([], []))
        for top, base, gap in over:
            groups[int(self.owner[top]), int(self.owner[base]), gap < 0][0].append((top, base, gap))
        for pair, vertices, floor, ceiling, level in self.beside_retained:
            groups[(*pair, False)][1].append((vertices, floor, ceiling, level))

        slopes = Slopes(len(self.xy), links, [])

        def lowest(rows, start, high):
            """The lowest profile from these heights that gives these clearances, unless one rises above the highest."""
            top, base, gap = (np.array(column) for column in zip(*rows)) if rows else (np.zeros(0, int),)*2 + (np.zeros(0),)
            h = slopes.raised(start)
            for _ in range(80):
                if (h > high+1e-4).any():
                    break
                target = h[base]+gap
                short = target > h[top]+1e-6
                if not short.any():
                    return h
                np.maximum.at(h, top[short], target[short])
                h = slopes.raised(h)

        def limited(batch, low, high, level):
            low, high = low.copy(), high.copy()
            for _, (_, bounds) in batch:
                for vertices, floor, ceiling, surface in bounds:
                    low[vertices] = np.maximum(low[vertices], surface if level else floor)
                    high[vertices] = np.minimum(high[vertices], surface if level else ceiling)
            return low, high

        kept = []
        # The lowest profile with the clearances kept so far, from which each larger set starts.
        floor = lowest([], low, high)

        def take(rows, bounds):
            nonlocal low, high, floor
            found = floor is not None and lowest(kept + rows, np.maximum(floor, bounds[0]), bounds[1])
            if found is None or found is False:
                return False
            kept.extend(rows)
            (low, high), floor = bounds, found
            return True

        failed = []

        def part(rows):
            """Keep every clearance of a pair of roads that can be kept, halving the set around those that cannot."""
            if not rows or take(rows, (low, high)):
                return
            if len(rows) > 1:
                part(rows[:len(rows)//2])
                part(rows[len(rows)//2:])
            else:
                failed.extend(rows)

        def add(batch):
            rows = [row for _, (group, _) in batch for row in group]
            if take(rows, limited(batch, low, high, False)):
                return
            if len(batch) > 1:
                add(batch[:len(batch)//2])
                add(batch[len(batch)//2:])
            else:
                if not take([], limited(batch, low, high, False)):
                    take([], limited(batch, low, high, True))
                part(rows)

        # Clearances first: lanes level only where that leaves a road room to pass over another.
        ordered = sorted(groups.items(), key=lambda item: (item[0][2], item[0]))
        for start in range(0, len(ordered), 64):
            add(ordered[start:start+64])
        for top, base, _ in failed:
            take([(top, base, 0.0), (base, top, 0.0)], (low, high))
        return kept, low, high

    def fit(self):
        """Heights for every vertex. TD elevation is a relative level, not a height in metres."""
        reviewed = [(top, base, STACKED) for top, base in self.area.adjust(self)]
        for v, y in self.anchors.items():
            self.desired[v] = self.low[v] = self.high[v] = y
        links = self.climbs({})
        spans, wanted = self.crossings()
        over, low, high = self.parting(links, wanted)
        slopes = Slopes(len(self.xy), links, over)
        floors = self.low.copy()
        self.bore_levels(slopes.raised(low, slopes.top, slopes.base))
        # A bore over open water raises its floor, and a flat city's clearances are then fitted over that again.
        if not np.array_equal(floors, self.low):
            over, low, high = self.parting(links, wanted)
        h = Slopes(len(self.xy), links, over).fit(self.desired, low, high, self.shallow, self.cut)
        shared = self.meet_retained(h, links)
        if self.area.flat:
            shared |= self.surfacing(h, links)
        links = self.climbs(shared)
        self.hold(shared, links)
        sideways, stacked = self.neighbours(h, links, over)
        stacked += reviewed
        # A flat city also gives up the shared surface of side-by-side carriageways that the grades cannot hold.
        if self.area.flat:
            joined = links
            wanted = wanted + stacked + [(a, b, -cost) for u, v, cost in sideways for a, b in ((u, v), (v, u))]
        else:
            joined, wanted = links+sideways, wanted+stacked
        over, self.low, self.high = self.parting(joined, wanted)
        h = Slopes(len(self.xy), joined, over).fit(self.desired, self.low, self.high, self.shallow, self.cut)
        if self.area.flat:
            # Levelling lanes to a centimetre would tear a ramp off the neighbour that could only stay near it.
            sideways = [link for link in sideways if abs(h[link[0]]-h[link[1]]) < .25]
        h = self.settle(h, links, sideways, over)
        if self.area.flat:
            h = self.clear_streets(h, links, sideways, over)
            # Only the roads that did part are grade separations.
            spans = [span for span in spans if self.separated(h, *span[:4])]
        return h, spans

    @cached_property
    def beside_streets(self):
        """Each pair of a vertex and a retained street near it, with all that blocked() asks of them at any height."""
        roads = list(self.area.kept.values())
        index = sh.STRtree([road.line for road in roads])
        points = sh.points(self.xy)
        half = np.array([self.width[i]/2 for i in self.owner])
        width = np.array([road.width for road in roads])
        at, k = index.query(points, predicate="dwithin", distance=width.max()/2+half.max())
        lines = index.geometries[k]
        along = sh.line_locate_point(lines, points[at])
        offset = sh.distance(lines, points[at])
        half, width = half[at], width[k]
        inside = (along > .01) & (along < sh.length(lines)-.01)
        inner, outer = width/4-HALF_BUS, width/4+HALF_BUS
        # A guided drive along one direction keeps left of the centre, so a ramp right of that leaves it alone.
        way = np.array([np.nan if road.way is None or not road.guided else road.way for road in roads])[k]
        ahead = sh.get_coordinates(sh.line_interpolate_point(lines, along+1))-sh.get_coordinates(sh.line_interpolate_point(lines, along-1))
        aside = self.xy[at]-sh.get_coordinates(sh.line_interpolate_point(lines, along))
        side = (aside[:, 1]*ahead[:, 0]-aside[:, 0]*ahead[:, 1])/np.maximum(np.linalg.norm(ahead, axis=1), 1e-9)
        right = way*side
        driven = (way == 0) | (right-half < HALF_BUS-GUIDED_LANE) & (right+half > -HALF_BUS-GUIDED_LANE)
        keep_clear = np.array([i in self.area.keep_clear for i in self.area.kept])[k]
        closed = np.array([i in self.area.closed for i in self.area.kept])[k]
        return SimpleNamespace(
            at=at, street=k, along=along, side=side, half=half, width=width,
            height=sh.get_z(sh.line_interpolate_point(lines, along)),
            lane=inside & (offset-half < outer) & (offset+half > inner),
            stops=driven | keep_clear | (width/2+offset-half < BY_RAMP),
            # A ramp beside the street takes no room from it, nor does one over a turn that is closed.
            across=inside & (offset-half < width/2) & ~closed)

    def blocked(self, h):
        """Vertices whose road stands in a lane of a retained street, proud of its surface and too low to pass under,
        with the height of the lowest such street; those of them in a street that no ramp may stand in; and, with
        their streets' heights, the vertices where the ramps together leave a bus too little room."""
        near = self.beside_streets
        rise = h[near.at]-near.height
        low = (rise > FLUSH) & (rise < UNDERPASS)
        which = low & near.lane

        def lowest(rows):
            found = {}
            for v, y in zip(near.at[rows].tolist(), near.height[rows].tolist()):
                found[v] = min(y, found.get(v, math.inf))
            return found

        # A lip that a vehicle rides over takes no room from the street.
        across = low & (rise > MAX_LIP) & near.across
        return (lowest(which), set(near.at[which & near.stops].tolist()),
                lowest(narrowed(near.street, near.along, near.side, near.half, near.width, across)))

    def clear_streets(self, h, links, sideways, over):
        """Lay a flat city's new road down on a retained street where it would otherwise stand in its lanes, as far
        as the fixed heights allow. The grades then bring its ramps down too. A long flyover that this would put on
        the ground stays up instead, with its ramp in one lane, unless the street has to stay clear."""
        slopes = Slopes(len(self.xy), links, [])
        fixed = np.full(len(self.xy), -np.inf)
        fixed[list(self.anchors)] = list(self.anchors.values())
        # A road over or along a sunk one cannot meet it at street level, so it stays high enough for a bus under it,
        # with something to spare for the lower road falling between two vertices.
        room = UNDERPASS+.15
        half = np.array([self.width[i]/2 for i in self.owner])
        below = np.flatnonzero(h < -SUNK)
        # The spans between vertices reach a little further than the vertices do.
        near = cKDTree(self.xy[below]).query_ball_point(self.xy, half+half.max()+.25)
        sunk = [(top, base) for top, found in enumerate(near) for base in below[found]
                if self.owner[top] != self.owner[base] and h[top]-h[base] >= UNDERPASS
                and np.linalg.norm(self.xy[top]-self.xy[base]) < half[top]+half[base]+.25]
        for top, base in sunk:
            fixed[top] = max(fixed[top], min(h[base]+room, h[top]))
        lowest, caps = slopes.raised(fixed), np.full(len(self.xy), np.inf)
        a, b = np.array([pair for path in self.paths.values() for pair in pairwise(path)]).T
        length = np.linalg.norm(self.xy[a]-self.xy[b], axis=1)

        def raised_length(h):
            return length[np.minimum(h[a], h[b]) >= UNDERPASS].sum()

        def in_lanes(h, caps, skip):
            """The heights that vertices standing in a lane have to come down to."""
            found, must, _ = self.blocked(h)
            # A road comes down as far as those above allow, but never below ground: a street beside an older
            # trench would then run into the trench's coping.
            return {v: cap for v, y in found.items()
                    if v not in skip and (cap := max(y+.02, .02, lowest[v])) < caps[v]}, must

        def lay(h, caps, start, skip):
            """Bring these down, and whatever that then pulls into a lane, until nothing more stands in one."""
            low, caps, new, stops = h, caps.copy(), start, False
            while new:
                caps[list(new)] = list(new.values())
                low = np.minimum(h, -slopes.raised(-caps))
                new, must = in_lanes(low, caps, skip)
                stops = stops or bool(must & new.keys())
            return low, caps, stops

        spared = set(self.anchors)
        while wanted := in_lanes(h, caps, spared)[0]:
            groups = DisjointSet(wanted)
            for u, v, _ in links:
                if u in wanted and v in wanted:
                    groups.merge(u, v)
            # Each stretch that stands in a lane is tried on its own, to see how much it would take down with it.
            for group in groups.subsets():
                start = {v: wanted[v] for v in group if wanted[v] < caps[v]}
                if not start:
                    continue
                low, trial, stops = lay(h, caps, start, spared | (wanted.keys()-group))
                stops = stops and not {self.owner[v] for v in start} <= self.area.upright
                if raised_length(h)-raised_length(low) > LONG_DECK and not (stops or self.blocked(h)[1] & start.keys()):
                    spared |= group
                else:
                    h, caps = low, trial
        # One ramp may stand in a lane, but several together can close a street. Lay them there and nowhere else.
        while dipped := {v: cap for v, y in self.blocked(h)[2].items()
                         if v not in self.anchors and (cap := max(y+.02, .02, lowest[v])) < caps[v]}:
            caps[list(dipped)] = list(dipped.values())
            h = np.minimum(h, -slopes.raised(-caps))
        # Ease the new bends, keeping only what the lowered roads can still hold.
        self.high = np.minimum(self.high, -slopes.raised(-caps))
        # Nor may easing push a road into the ground, which would cut a new opening in the flat city.
        self.low = np.maximum(np.minimum(self.low, self.high), np.minimum(h, 0))
        over = [(top, base, gap) for top, base, gap in over if h[top]-h[base] >= gap-EASING]
        over += [(top, base, min(room, h[top]-h[base])+EASING) for top, base in sunk]
        sideways = [link for link in sideways if abs(h[link[0]]-h[link[1]]) < .25]
        return self.settle(h, links, sideways, over)

    def separated(self, h, upper, lower, x, z):
        """Whether one road passes over the other at this crossing with room for a bus below."""
        def height(i):
            if i not in self.paths:
                line = self.area.kept[i].line
                return line.interpolate(line.project(sh.Point(x, z))).z
            return h[self.paths[i][np.linalg.norm(self.xy[self.paths[i]]-(x, z), axis=1).argmin()]]

        return height(upper) - height(lower) > HEADROOM-.5

    def beside(self, v, point, edges):
        """The height of a road beside this point, as shares of the heights of this vertex and of the next one toward the point."""
        share, n = max(((point-self.xy[v]) @ (self.xy[n]-self.xy[v]) / ((self.xy[n]-self.xy[v])**2).sum(), n) for n, _ in edges)
        share = min(1, max(0, share))
        return (v, 1-share), (n, share)

    def settle(self, first, links, sideways, over):
        """Heights near the first fit that bend about as little as they can within all limits. Where these cannot all be met, the limits
        on bends and between overlapping lanes give way, by as little as possible. A convex problem, solved by ADMM."""
        steps, count = both_ways(links), len(first)
        # Each limit keeps a weighted sum of heights between two bounds, with a stiffness of 1 where it holds exactly.
        limits = [(((u, 1), (v, -1)), -climb, climb, 1) for u, v, climb in links]
        limits += [(((v, 1),), low, high, 1) for v, (low, high) in enumerate(zip(self.low, self.high)) if low > -np.inf or high < np.inf]
        limits += [(((top, 1), (base, -1)), gap-EASING, np.inf, 1) for top, base, gap in over]
        bends = []
        for v, edges in steps.items():
            if len(edges) == 2:
                (a, p), (b, q) = ((n, 1/np.linalg.norm(self.xy[n]-self.xy[v])) for n, _ in edges)
                bends.append(((a, p), (b, q), (v, -p-q)))
                # On the inside of a sharp bend, the lane before it runs into the lane after it.
                straight = (self.xy[v]-self.xy[a]) @ (self.xy[b]-self.xy[v]) * p*q
                reach = min(3*math.sqrt(max(0, 1-straight)/max(1e-9, 1+straight)), 1/p, 1/q)
                if reach > .3:
                    limits.append((((a, -reach*p), (b, reach*q), (v, reach*(p-q))), -SHOULDER, SHOULDER, .995))
        limits += [(bend, -self.area.bend, self.area.bend, .995) for bend in bends]
        for u, v, _ in sideways:
            middle, pair = (self.xy[u]+self.xy[v])/2, tuple(sorted((self.owner[u], self.owner[v])))
            gap = [*self.beside(u, middle, steps[u]), *((n, -share) for n, share in self.beside(v, middle, steps[v]))]
            apart = SHOULDER if pair in self.area.shoulders else LEVEL
            limits.append((gap, -apart, apart, .995))

        def matrix(rows):
            column, share = np.array([term for row in rows for term in row]).T
            return csr_matrix((share, (np.repeat(np.arange(len(rows)), [len(row) for row in rows]), column.astype(int))), shape=(len(rows), count))

        terms, low, high, stiffness = zip(*limits)
        low, high, stiffness, terms, bends = *map(np.array, (low, high, stiffness)), matrix(terms), matrix(bends)
        # 1000 weighs a bend against a move from the first fit. After 400 rounds the strict limits hold to within a millimetre,
        # but some heights would still move by up to 14 cm in the next thousands. The number of rounds is part of the bake.
        solve = splu((identity(count) + 1000*(bends.T@bends) + 300*(terms.T@terms)).tocsc()).solve
        within, excess = np.clip(terms@first, low, high), 0
        for _ in range(400):
            h = solve(first + 300*(terms.T@(within-excess)))
            value = terms@h + excess
            within = value - stiffness*(value - np.clip(value, low, high))
            excess = value - within
        return np.clip(h, self.low, self.high)


def narrowed(street, along, side, half, width, across):
    """Which of the ramp vertices standing across their streets leave a bus too little of one to get past,
    counting every ramp alongside."""
    narrow = np.zeros(len(street), dtype=bool)
    order = np.flatnonzero(across)
    order = order[np.lexsort((along[order], street[order]))]
    for rows in np.split(order, np.flatnonzero(np.diff(street[order]))+1):
        if not len(rows):
            continue
        s, edge = along[rows], width[rows[0]]/2
        left, right = np.clip(side[rows]-half[rows], -edge, edge), np.clip(side[rows]+half[rows], -edge, edge)
        for n, v in enumerate(rows):
            near = np.arange(*np.searchsorted(s, (s[n]-BUS_LENGTH/2, s[n]+BUS_LENGTH/2)))
            near = near[np.argsort(left[near])]
            reach = np.maximum.accumulate(np.concatenate(([-edge], right[near])))
            narrow[v] = (np.append(left[near], edge)-reach).max() < PAST_RAMPS
    return narrow


def verge_masks(roads, kept, flat=False):
    """Four bits per segment: a kerb or parapet behind a shoulder on the left (1) and right (2), which keep out of joining roads,
    or room only for a rail on the edge of the lane (4, 8), see close_edges.
    The game keeps the rails where the ground drops (KeepRailsOverDrops), and sets those of a flat city itself."""
    footway = 1.85  # metres, as in BuildDistrictVerges
    axes = [points_line(r["points"]) for r in roads] + [road.line for road in kept.values()]
    widths = np.array([r["width"]/2 for r in roads] + [road.width/2 for road in kept.values()])
    index = sh.STRtree(axes)
    samples, owners, edges = [], [], []
    for i, road in enumerate(roads):
        p = sh.get_coordinates(axes[i])
        delta = np.diff(p, axis=0)
        side = np.column_stack((-delta[:, 1], delta[:, 0]))/np.linalg.norm(delta, axis=1)[:, None]
        middle = (p[:-1]+p[1:])/2
        # Test both verges. Avoid blocking junctions even when a
        # branch immediately turns back on itself beside the main carriageway.
        offset = (widths[i] + (0 if road["deck"] else .9))*side
        samples.append(np.stack((middle-offset, middle+offset), axis=1))
        owners.extend([i]*(len(p)-1))
        # Match DistrictCorner so the outside edge of a footway follows
        # the actual bend. One TD line can loop back across its own entrance.
        normal = np.vstack((side[0], side[:-1]+side[1:], side[-1]))
        normal /= np.maximum(1e-9, np.linalg.norm(normal, axis=1))[:, None]
        normal[1:-1] /= np.maximum(.74, (normal[1:-1]*side[1:]).sum(axis=1))[:, None]
        offset = normal*(widths[i]+footway)
        pair = np.stack((p-offset, p+offset), axis=1)
        edges.append(np.stack((pair[:-1], pair[1:]), axis=2))
    points = sh.points(np.concatenate(samples).reshape(-1, 2))
    own = np.repeat(owners, 2)
    probe, peer = index.query(points, predicate="dwithin", distance=3+widths.max())
    keep = peer != own[probe]
    probe, peer = probe[keep], peer[keep]
    decks = np.array([r["deck"] for r in roads])
    if not flat:  # a street keeps its pavement out of every section, also of the one that goes on from it
        keep = ~(decks[own[probe]] & runs_on(axes, widths, decks, own[probe], peer, probe % 2, points[probe]))
        probe, peer = probe[keep], peer[keep]
    gap = sh.distance(points[probe], index.geometries[peer]) - widths[peer]

    def level_at(axes, points):
        return sh.get_z(sh.line_interpolate_point(axes, sh.line_locate_point(axes, points)))

    height = level_at(index.geometries[own[probe]], points[probe])
    other = level_at(index.geometries[peer], points[probe])
    clear = np.ones(len(points), dtype=bool)
    # A road passing underneath a bridge must not cut holes in its rail.
    above = height > other + 5
    clear[probe[(gap < 2.55) & ~above]] = False
    # Check the entire edge against all streets, including its own. Allow
    # one millimetre for rounding on the parallel edge of its own lane.
    ground_level = np.array([not r["deck"] and not r["tunnel"] for r in roads])[own]
    paths = sh.linestrings(np.concatenate(edges).reshape(-1, 2, 2))
    candidates = np.flatnonzero(ground_level & clear)
    a, b = index.query(paths[candidates], predicate="dwithin", distance=widths.max()+footway)
    gap = sh.distance(paths[candidates[a]], index.geometries[b]) - widths[b]
    clear[candidates[a[gap < footway-.001]]] = False
    masks = clear[::2].astype(int) + 2*clear[1::2].astype(int)
    start = 0
    for row, axis in zip(roads, axes):
        end = start + len(row["points"])-1
        # Small turning loops have one continuous outer walk and a grass island.
        if not row["deck"] and not row["tunnel"] and axis.is_closed and axis.length <= 120:
            masks[start:end] &= 1 if sh.is_ccw(axis) else 2
        start = end
    if not flat:
        # Where walls or a lining take the place of rails, in metres along each road: a whole bore, or what of a viaduct is a tunnel.
        whole, none = (0, math.inf), (math.inf, math.inf)
        bored = np.array([none if not r["tunnel"] else whole if not r["deck"] else [sh.line_locate_point(axis, sh.Point(r["points"][k][::2])) for k in r["covered"]]
                          for r, axis in zip(roads, axes)] + [whole if road.level < 0 else none for road in kept.values()])
        masks |= close_edges(roads, index, widths, bored) & ~(masks*4)
    start = 0
    for row in roads:
        end = start + len(row["points"])-1
        row["verges"] = masks[start:end].tolist()
        start = end


def runs_on(axes, widths, decks, own, peer, right, spots):
    """Which spots on the edge of a road only meet the section that goes on from its end, or an arm that leaves on the other side.
    `right` tells the edge. An arm opens the edge that it turns off from: the next one round the node, unless that arm goes nearly straight on."""
    ends = [(i, k) for i in range(len(axes)) for k in (0, -1)]
    tips = np.array([axes[i].coords[k][:2] for i, k in ends])
    arms = defaultdict(list)
    for (i, k), node in endpoint_labels(ends, tips).items():
        ahead = sh.line_interpolate_point(axes[i], -6 if k else 6)
        x, z = tips[2*i-k]
        arms[node].append((math.atan2(ahead.y-z, ahead.x-x), i, k))
    meets, opens = defaultdict(list), set()
    for node in arms.values():
        for angle, i, k in node:
            others = [((other-angle) % math.tau, j) for other, j, _ in node if j != i]
            if not others:
                continue
            for j in {j for _, j in others}:
                meets[i, j].append(tips[2*i-k])
            for turn, (sector, j) in ((1, min(others)), (-1, max(others))):
                # The game mitres a plain joint. At a fork the barriers of two decks cross within the shoulder, up to a bend
                # of 45 degrees. A street has no shoulder there, and a turning bus needs the room.
                straight = 75
                if len(node) > 2:
                    straight = math.inf if not (i < len(decks) and decks[i]) else 135 if j < len(decks) and decks[j] else 160
                if math.degrees(sector if turn > 0 else math.tau-sector) < straight:
                    opens.add((i, j, (turn > 0) == (k == 0)))
    reach = 8+wider(2*widths)
    return np.array([any(math.dist(tip, (p.x, p.y)) < reach[i] for tip in meets.get((i, j), ())) and (i, j, bool(r)) not in opens
                     for i, j, r, p in zip(own.tolist(), peer.tolist(), right, spots)], dtype=bool)


def close_edges(roads, index, widths, bored):
    """The rail bits of the decks with a road too close beside the lane for a shoulder, and of streets with a lower one there.
    A road that joins at the same level keeps them away."""
    points = [np.array(road["points"]) for road in roads]
    a, b = (np.concatenate([p[cut] for p in points]) for cut in (slice(None, -1), slice(1, None)))
    own = np.repeat(np.arange(len(roads)), [len(p)-1 for p in points])
    delta = (b-a)[:, [0, 2]]
    side = np.column_stack((-delta[:, 1], delta[:, 0]))/np.linalg.norm(delta, axis=1)[:, None]
    # The left edge at the start, the middle and the end of each segment, then the right one.
    middle = np.concatenate([a, (a+b)/2, b]*2)
    out = np.concatenate([-side]*3 + [side]*3)
    own, half = np.tile(own, 6), np.tile(widths[own], 6)[:, None]
    # The distance at which verge_masks leaves the shoulder out. Bores have their own walls.
    decks = np.array([road["deck"] for road in roads])
    reach = np.where(decks, 2.55, 3.7)[own]
    spots = sh.points(middle[:, [0, 2]] + out*half)

    def walled(road, spots):
        along = sh.line_locate_point(index.geometries[road], spots)
        return (along >= bored[road, 0]) & (along <= bored[road, 1])

    at, peer = index.query(spots, predicate="dwithin", distance=widths.max()+3.7)
    gap = sh.distance(spots[at], index.geometries[peer]) - widths[peer]
    near = (peer != own[at]) & (gap < reach[at]) & ~walled(peer, spots[at]) & ~walled(own, spots)[at]
    near[near] = ~runs_on(index.geometries, widths, decks, own[at[near]], peer[near], at[near] // (len(middle)//2), spots[at[near]])
    at, line, gap = at[near], index.geometries[peer[near]], gap[near]
    rise = sh.get_z(sh.line_interpolate_point(line, sh.line_locate_point(line, spots[at]))) - middle[at, 1]
    close, joined = np.zeros((2, len(own)), dtype=bool)
    # A street on an embankment has its pavement beside it, so there only a lower road counts.
    close[at[decks[own[at]] | (rise < -1)]] = True
    joined[at[(gap < .7) & ~(abs(rise) > 1)]] = True  # so does a road that has no heights yet
    rail = close.reshape(2, 3, -1).any(axis=1) & ~joined.reshape(2, 3, -1).any(axis=1)
    return 4*rail[0] + 8*rail[1]


def with_crossing(points, y):
    """The line with a point added wherever it passes through this height."""
    out = points[:1]
    for a, b in pairwise(points):
        if (a[1]-y)*(b[1]-y) < 0:
            f = (y-a[1])/(b[1]-a[1])
            out.append([a[i]+(b[i]-a[i])*f for i in range(3)])
        out.append(b)
    return out


def bridges(roads, crossings, others):
    """Mark the spans of a surface road, by their first and last points, that cross an open road below, also one of another district."""
    index = {road["id"]: road for road in roads}
    lanes = index | {i: dict(points=[[x, 0, z] for x, z, *_ in road.line.coords], width=road.width) for i, road in others.items()}
    named = {tuple(row[:2]) for row in crossings}
    crossings = crossings + [(road["id"], i, x, z) for i, lane in others.items() for road in roads if (road["id"], i) not in named
                             for x, z in sh.get_coordinates(points_line(road["points"]).intersection(lane.line))]
    for upper, lower, x, z in crossings:
        top, base = index.get(upper), lanes.get(lower)
        if not top or not base or top["deck"]:
            continue
        below = sh.union_all([sh.force_2d(points_line(part)).buffer(base["width"]/2+2, cap_style="flat")
                              for part in ground.open_parts(base)])
        spans = [LineString([(a[0], a[2]), (b[0], b[2])]).buffer(top["width"]/2, cap_style="flat") for a, b in pairwise(top["points"])]
        over = np.flatnonzero(sh.intersects(spans, below))
        for run in np.split(over, np.flatnonzero(np.diff(over) > 1)+1) if len(over) else ():
            # The same roads can merge again beyond the tunnel portal. A parapet there would
            # close the joining lane. Keep the deck only where it spans the surveyed crossing.
            start, end = int(run[0]), int(run[-1])+1
            if points_line(top["points"][start:end+1]).distance(sh.Point(x, z)) <= top["width"]/2:
                top.setdefault("bridges", []).append([start, end])


def below_lids(line):
    """The parts of a road far enough below the ground for a street to stay whole above them."""
    for a, b in pairwise(np.array(line)):
        if min(a[1], b[1]) > -LID_REACH:
            continue
        if max(a[1], b[1]) > -LID_REACH:
            reach = a+(b-a)*(-LID_REACH-a[1])/(b[1]-a[1])
            a, b = (a, reach) if a[1] < b[1] else (reach, b)
        yield LineString([(a[0], a[2]), (b[0], b[2])])


def city_cuts(roads, kept, flat=False, *, waterfront=False, over_cuts=(), onward=()):
    """Openings to cut from the flat city ground, where a road or the lining of a bore passes through it.

    Each is an outline, then the islands of ground in it. Returns them with the retaining walls along
    the open cuts, as [x, z, foot of the wall], and the lids: in a flat city, the parts of a retained
    street that stay whole over a road far enough below it. The last list indexes walls capped at ground level.
    """
    threshold = -.001 if waterfront else -.035
    passages, cuts, floors, lids = [], [], [], []
    spans = [LineString([a[:2], b[:2]]).buffer(k.width/2, cap_style="flat") for k in kept.values()
             for a, b in pairwise(k.line.coords) if max(abs(a[2]), abs(b[2])) < .05] if flat else []
    ground_streets = sh.STRtree(spans)
    for road in roads:
        points, half = road["points"], road["width"]/2+RIM
        parts = [(points, threshold)]
        if "covered" in road:
            first, last = road["covered"]
            parts = [(points[:first+1], threshold), (points[max(0, first-1):last+2], .3), (points[last:], threshold)]
        for part, top in parts:
            # The cut starts where the surface of the road meets the ground, usually between two points of the line.
            part = with_crossing(part, top)
            below = [k for k, (_, y, _) in enumerate(part) if y < top+1e-9 and (top < 0 or y > -LINING)]
            if len(below) < 2:
                continue
            city = ground.city_ground().intersection(points_line(part))
            reach = half+MAX_SAMPLE if waterfront else 1
            inside = [k for k in below if city.distance(sh.Point(part[k][0], part[k][2])) < reach]
            for run in np.split(inside, np.flatnonzero(np.diff(inside) > 1)+1) if inside else ():
                if len(run) > 1:
                    line = [part[k] for k in run]
                    # Fill the outside of bends, including the gap between parallel waterfront
                    # approaches where one reaches the mouth of its bore before the other.
                    portal = waterfront and "covered" in road and top < 0
                    bends = [sh.Point(p[0], p[2]).buffer(half) for p in (line[0], line[-1])
                             if p[1] < -.4 and (portal or p in (points[0], points[-1]))]
                    cut = sh.union_all([sh.force_2d(points_line(line)).buffer(half, cap_style="flat"), *bends])
                    deep = list(below_lids(line)) if flat and top < 0 else []
                    if deep:
                        # One outline along each deep run, whose bends leave no wedges between its spans.
                        under = sh.line_merge(sh.union_all(deep)).buffer(half+.1, cap_style="flat", join_style="mitre")
                        # The lid covers a deep bend too, or a street over it would lose a bite to the next section.
                        under = under.union(sh.union_all([sh.Point(p[0], p[2]).buffer(half+.1) for p in (line[0], line[-1])
                                                          if p[1] < -LID_REACH and p in (points[0], points[-1])]))
                        lid = cut.intersection(under).intersection(
                            sh.union_all([spans[n] for n in ground_streets.query(under, predicate="intersects")]))
                        if lid.area > 1:
                            lids.append(lid)
                            cut = cut.difference(lid)
                    if flat:
                        # A street keeps every part of itself with no road beneath, which would be a hole in it.
                        own = sh.union_all([sh.force_2d(points_line(line)).buffer(road["width"]/2-.02, cap_style="flat"), *bends])
                        over = sh.union_all([spans[n] for n in ground_streets.query(cut, predicate="intersects")])
                        # Touching edges can leave a line behind, which has no boundary to wall.
                        cut = sh.union_all([part for part in sh.get_parts(cut.difference(over.difference(own))) if part.geom_type == "Polygon"])
                    passages.append(cut)
                    if top < 0:
                        cuts.append(cut)
                        floors.append(points_line(line))
    # Closing by 2 cm removes the hairlines where two passages meet. A flat city's lids leave notches beside
    # their cuts too, too narrow to mesh, so it closes wider.
    close = .3 if flat else .02
    joined = sh.union_all(passages).buffer(close, join_style="mitre").buffer(-close, join_style="mitre").simplify(.02)
    # A flat city's lids also leave slivers of cut, too thin for the ground to be meshed around.
    openings = [[np.round(ring.coords[:-1], 2).tolist() for ring in (part.exterior, *part.interiors)]
                for part in sh.get_parts(joined) if not part.is_empty and (not flat or part.area > 1)]
    covers = [np.round(part.exterior.coords[:-1], 2).tolist()
              for part in sh.get_parts(sh.union_all(lids).simplify(.02)) if part.geom_type == "Polygon" and part.area > 1]
    if not cuts:
        return openings, [], covers, []
    index, walls, reach = sh.STRtree(floors), [], max(r["width"] for r in roads)/2+1

    def depth(xz):
        """The level of the lowest road in a cut beside each point."""
        low = np.zeros(len(xz))
        at, k = index.query(sh.points(xz), predicate="dwithin", distance=reach)
        level = sh.get_z(sh.line_interpolate_point(index.geometries[k], sh.line_locate_point(index.geometries[k], sh.points(xz[at]))))
        np.minimum.at(low, at, level)
        return low

    def bridged(a, b):
        """Whether a road stays so high above the cut here that a bus passes below it, between walls that go on."""
        low = depth(np.linspace(a[:2], b[:2], 5))
        return low.min() < -SUNK and min(a[2], b[2])-low.max(where=low < -SUNK, initial=-np.inf) > UNDERPASS

    # Leave the streets open where they come down into a cut.
    near = sh.union_all(cuts).buffer(20)
    lines = [(points_line(r["points"]), r["width"], True) for r in roads if r["id"] not in over_cuts]
    lines += [(k.line, k.width, k.district) for k in kept.values()]
    low = [(span, width/2, decked and bridged(a, b)) for line, width, decked in lines if line.intersects(near)
           for a, b in pairwise(line.coords) if min(a[2], b[2]) < 1.5 and (span := LineString([a[:2], b[:2]])).intersects(near)]
    streets = [span.buffer(half-.05, cap_style="flat") for span, half, over in low if not over]
    streets += onward

    rim = sh.union_all(cuts).boundary
    edge = rim.difference(sh.union_all(streets).buffer(.01))
    if flat:
        # A cut that takes the edge of a ground street is walled off from it where the drop is deep enough to
        # fall into, clear of the road down in the cut.
        own = [sh.force_2d(line).buffer(width/2-.05, cap_style="flat") for line, width, _ in lines[:len(roads)] if line.intersects(near)]
        beside = sh.union_all([spans[n] for n in ground_streets.query(rim, predicate="intersects")])
        guards = []
        for part in sh.get_parts(sh.line_merge(rim.intersection(beside).difference(sh.union_all(own)))):
            if part.geom_type != "LineString":
                continue
            xz = sh.get_coordinates(sh.segmentize(part, 2))
            deep = np.flatnonzero(depth(xz) < -MAX_LIP)
            guards += [LineString(xz[run]) for run in np.split(deep, np.flatnonzero(np.diff(deep) > 1)+1) if len(run) > 1]
        # A sliver of cut too small to be opened in the ground needs no wall around it.
        opened = sh.union_all([part for part in sh.get_parts(joined) if part.area > 1]).buffer(RIM+.1)
        edge = sh.union_all([edge, *guards]).intersection(opened)
    edge = sh.line_merge(edge)
    parts, flush = sh.get_parts(edge), []
    # Low decks cross the opening without joining the street in the cut.
    # Keep the retaining wall underneath, but stop the parapet before it reaches the deck.
    decks = [points_line(r["points"]).buffer(r["width"]/2+2) for r in roads if r["id"] in over_cuts]
    decks += [span.buffer(half+.2, cap_style="flat") for span, half, over in low if over]
    if decks:
        decks = sh.union_all(decks)
        above = sh.get_parts(sh.line_merge(edge.difference(decks)))
        under = sh.get_parts(sh.line_merge(edge.intersection(decks)))
        parts = np.concatenate((above, under))
    for k, wall in enumerate(parts):
        if wall.length > .5:
            if decks and k >= len(above):
                flush.append(len(walls))
            xz = sh.get_coordinates(sh.segmentize(wall, 8))
            walls.append(np.round(np.column_stack((xz, depth(xz)-(1 if waterfront else .5))), 2).tolist())
    return openings, walls, covers, flush


def speed_limits(road, events):
    """Ranges along the road. The game keeps one limit for both directions, so a limit that
    TD draws beside the centreline for one direction applies to the other one too."""
    spans = projected_events(road, [e for e in events if e["properties"]["BOUND"] == "0"])
    for event in events:
        if spans is not None and event["properties"]["BOUND"] in ("1", "-1"):
            line = [point for part in event["geometry"]["coordinates"] for point in part]
            start, end = sorted(road.project(sh.Point(local(point)), normalized=True) for point in (line[0], line[-1]))
            spans.append((round(start, 6), round(end, 6), int(event["properties"]["SPEED_LIMIT"].split()[0])))
    ranges = limit_ranges(spans)
    if any(not limit for _, _, limit in ranges):
        raise ValueError(f"Unreviewed speed limit on {events[0]['properties']['ROAD_ROUTE_ID']}")
    return ranges


def compile_network(area, *, waterfront=False, over_cuts=(), approaches=(), defer_cuts=()):
    """The road, crossing, circuit and tunnel tables of one district, as the game reads them."""
    traffic = Traffic(area)
    stubs = traffic.without_round_trip()
    if len(stubs) != area.loose:
        raise ValueError(f"Review {len(stubs)} sections without a directed round trip: {sorted(stubs)[:9]}")
    # Speed limits and legal paths use the untouched TD lines. Fit the roadway to any reviewed offsets.
    network = Network(area, traffic.lines | area.alignments)
    try:
        heights, crossings = network.fit()
    except Conflict as conflict:
        places = (f"{network.owner[v]} at {network.xy[v].round().tolist()}, {conflict.short[v]:.2f} m short" for v in conflict.vertices[:6])
        raise ValueError(f"{conflict}: {'; '.join(places)}") from conflict
    vertices = np.round(np.column_stack((network.xy[:, 0], heights, network.xy[:, 1])), 4) + 0.0  # +0.0 turns -0.0 into 0.0
    roads, cut = [], network.cut_ground(vertices[:, 1]) if area.recessed else None
    for i, name, chinese, way, level, _ in area.survey["roads"]:
        path = network.paths[i]
        dx, dy, dz = np.diff(vertices[path], axis=0).T
        if (np.abs(dy) > np.hypot(dx, dz)*network.grade[i]*1.105).any():
            raise ValueError(f"Excessive grade at {i}")
        limits = area.limits.get(i) or speed_limits(traffic.lines[i], area.survey["postings"].get(str(i), []))
        afloat = np.isfinite(network.water[path]).mean()
        aloft = name in area.viaducts and (vertices[path, 1]-network.ground[path] > ground.WALL).mean() > .3
        lined = i in network.bores and network.lining(i, vertices[path, 1], cut if i in area.recessed else network.ground)
        roads.append(dict(id=i, name=name or "ACCESS ROAD", one_way=way == 3, width=network.width[i],
                          deck=bool(level > 0 or level == 0 and (afloat > 0 or aloft)), tunnel=bool(lined), limits=limits,
                          points=vertices[path].tolist()))
        if lined:
            roads[-1] |= dict(zh=chinese, covered=lined)
    verge_masks(roads, area.around(), area.flat)
    others = area.kept | area.beyond
    bridges(roads, crossings, {i: others[i] for i in area.underpasses})
    # A few of the original city's flat streets now descend into the same openings.
    ramps = [dict(id=i, width=area.kept[i].width, points=[[x, y, z] for x, z, y in area.kept[i].line.coords])
             for i in approaches]
    # Where a road goes on in a district baked later, so does its cut: no wall closes its end.
    ends = sh.MultiPoint([road["points"][k][::2] for road in roads for k in (0, -1)])
    onward = [sh.force_2d(substring(line, 0, 20)).buffer(road.width/2-.05, cap_style="flat")
              for road in area.beyond.values() for line in (road.line, road.line.reverse())
              if ends.distance(sh.Point(line.coords[0][:2])) < JOIN_TOLERANCE]
    local = [r for r in roads if r["id"] not in defer_cuts]
    openings, walls, lids, flush = city_cuts(local + ramps, area.kept, area.flat, waterfront=waterfront, over_cuts=over_cuts, onward=onward)
    table = dict(roads=roads, crossings=crossings, drives=traffic.circuits(), openings=openings, walls=walls)
    if area.flat:
        table["lids"] = lids
    if flush:
        table["flush_walls"] = flush
    return table


def publish(prefix, sources, table, scenery, check):
    ground.publish({prefix: dict(metadata=dict(version=1, inputs_sha256=sources), **table), prefix+"-scenery": scenery}, check)
    roads = table["roads"]
    print(f"ANTILA_{prefix.replace('-', '_').upper()}_OK: {len(roads)} roads, "
          f"{sum(points_line(r['points']).length for r in roads)/1000:.3f} km, {len(table['crossings'])} crossings, "
          f"{sum(len(cell['buildings']) for cell in scenery['cells'])} building parts, {scenery['parks']} park parts, "
          f"{len(scenery['trees'])} trees, {len(scenery['piers'])} piers")
