"""Fit a surveyed road network to the ground: legal turns, heights, headroom and verges."""
from collections import defaultdict
from dataclasses import dataclass
import heapq
from itertools import pairwise
import math
from typing import Callable

import numpy as np
from scipy.cluster.hierarchy import DisjointSet
from scipy.sparse import csr_matrix, identity
from scipy.sparse.csgraph import dijkstra
from scipy.sparse.linalg import splu
from scipy.spatial import cKDTree
import shapely as sh
from shapely.geometry import LineString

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
FLUSH = .05  # above or below a retained street that a new road overlaps
LANES = 6.75  # between the centrelines of roads whose lanes overlap
EASING = .18  # what the final fit can take from the headroom at a crossing
BEND = .05  # change of grade at one vertex. From .09 on, a tyre of the game's bus hangs 15 cm over the road
LEVEL = .01  # between the surfaces of overlapping lanes
SHOULDER = .1  # between carriageways that share a shoulder, and across the inside of a sharp bend
CUT = (8, 60), (.8, .5)  # share of a climb that is too steep taken as a cutting, by height; the rest is an embankment
SINK = .5  # share of the headroom at a crossing dug out below, the rest as a higher bridge
STACKED = 5.9  # between carriageways that run above each other
SHARED = 3.8  # between side-by-side carriageways that come together on one surface
COVER = 7.2  # from the ground down to the road in a bore
LINING = 5.6  # from the road up to the ceiling of a bore, as in the game (ShaTinTunnelHeight)
BORE = 5.8  # from the ground down to the road where the lining begins
RIM = .3  # opening in the flat city beside the edge of a road below it
SHORTEST = 40  # metres of lining that make a tunnel. A shorter one stays an open cut


@dataclass
class Kept:
    """A road the game already has. Its line holds x, z and the height."""
    line: LineString
    width: float
    level: int
    deck: bool = False
    way: int | None = None  # 1 along the line, -1 against it, 0 both, None when no guided drive needed it


@dataclass
class Area:
    """One survey, the roads around it, and its reviewed exceptions to the general rules."""
    survey: dict
    kept: dict
    start: int
    drives: tuple = ()  # signed sections that each guided circuit passes, out and back
    beyond: tuple = ()  # lines of the neighbouring district, which has its own survey
    loose: int = 0  # reviewed stubs, private roads and map limits that have no legal round trip
    lanes: frozenset = frozenset()  # streets too narrow and steep for buses
    inverted: frozenset = frozenset()  # crossings with the TD levels the wrong way round
    flush: frozenset = frozenset()  # new roads that cross a retained street on its surface, too close to their join to bridge it
    shoulders: frozenset = frozenset()  # carriageways that share a shoulder
    twins: frozenset = frozenset()  # hillside streets whose two carriageways share one surface
    merged: frozenset = frozenset()  # forks whose arms share a surface although their first fits differ
    recessed: frozenset = frozenset()  # bores whose mouths a lower road cuts out of the hill
    adjust: Callable = lambda network: ()  # fixes heights and aprons, and returns extra (top, base) vertices


def points_line(points):
    return LineString([(x, z, y) for x, y, z in points])


def kowloon_roads():
    """The retained city streets with their exact game heights."""
    area, ways = ground.read("kowloon-area-roads"), ground.read("drive-directions")["directions"]
    rows = {r["id"]: r for r in (*ground.read("cross-harbour-runtime")["roads"], *area["roads"], *area["reprofiled_roads"])}
    return {int(k[3:]): Kept(points_line(r["points"]), r["width"], -1 if r["tunnel"] else r["source_level"], r["elevated"], ways.get(k))
            for k, r in rows.items() if k.startswith("TD_")}


def endpoint_labels(ends, positions):
    groups = DisjointSet(ends)
    for a, b in sorted(cKDTree(positions).query_pairs(JOIN_TOLERANCE)):
        groups.merge(ends[a], ends[b])
    return {end: groups[end] for end in ends}


class Traffic:
    """The legal turns between directed sections. A negative id runs against the stored points."""

    def __init__(self, area):
        self.area, survey = area, area.survey
        self.lines = {r[0]: LineString(r[5]) for r in survey["roads"]}
        if len(self.lines) != len(survey["roads"]) or self.lines.keys() & area.kept.keys():
            raise ValueError("Duplicate district or retained section")
        lines = self.lines | {i: road.line for i, road in area.kept.items()}
        ends = [(i, k) for i in lines for k in (0, -1)]
        outer = [(-1-n, k) for n in range(len(area.beyond)) for k in (0, -1)]
        labels = endpoint_labels(ends+outer, [lines[i].coords[k][:2] for i, k in ends] + [area.beyond[-1-n].coords[k] for n, k in outer])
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
        """Sections with no legal way in from the retained streets, or no way back out to them."""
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
        """The shortest legal drive through these sections."""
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
                raise ValueError(f"No legal drive from {drive[-1]} to {goal}")
        return drive

    def circuits(self):
        """Out and back along legal turns that a full-size bus can make."""
        survey, drives = self.area.survey, []
        banned = [row for row in survey["access"]["PROHIBITION"]
                  if {"ALL", "FB"} & set(row["INC_VEH_TYPE"].split(",")) and "FB" not in row["EXC_VEH_TYPE"].split(",")]
        # The stock bus fits a 4.6 m clearance and an 11 m length limit.
        banned += [row for row in survey["access"]["VEHICLE_RESTRICTION"]
                   if any(float(row.get(k, "99").rstrip("m ")) < v for k, v in (("MAX_HEIGHT", 4.6), ("MAX_LENGTH", 11), ("MAX_WEIGHT", 24)))]
        # Most retained roads run against TD's point order, so a limit on one bound closes them both ways.
        closed = {way*i for i, bound in ((int(row["ROAD_ROUTE_ID"]), row["BOUND"]) for row in banned) for way in (1, -1)
                  if i in self.area.kept or bound in ("0", str(way))}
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
        self.width = {r[0]: LANE_WIDTH if r[1] in area.lanes else 7.4 if r[3] == 1 else 6.8 for r in area.survey["roads"]}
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
        self.ground = ground.height_at(self.xy, ground.natural())
        self.water = ground.water_level(self.xy)
        self.desired = np.maximum(.35, self.ground)
        bridged = np.isfinite(self.water) & np.array([self.level[i] >= 0 for i in self.owner])
        self.low[bridged] = self.water[bridged] + 2.4
        self.cut = np.interp(self.ground, *CUT)
        # Only tunnels dive under the flat ground, or roads that join lower ones.
        self.shallow = np.where([self.level[i] >= 0 for i in self.owner], np.minimum(.2, self.ground), -np.inf)
        self.station = {i: np.r_[0, np.cumsum(np.linalg.norm(np.diff(self.xy[path], axis=0), axis=1))] for i, path in self.paths.items()}
        self.grade = {i: LANE_GRADE if self.names[i] in area.lanes else GRADE for i in lines}
        self.apron = {i: self.junction_distance(i) for i in lines}
        for i, path in self.paths.items():
            if self.level[i] > 0:
                self.desired[path] = np.maximum(self.desired[path], 6*self.level[i])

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
            if len(self.junctions[v]) > 2 or joined or self.sharp(v):
                run = np.minimum(run, (distances[:-1] + distances[1:])/2)
        return run

    def bore_levels(self, floor):
        """Tunnels run straight between their portals, but dive under the ground as soon as the grade allows."""
        bores = [i for i in self.paths if self.level[i] < 0]
        if not bores:
            return
        index = {v: n for n, v in enumerate(sorted({v for i in bores for v in self.paths[i]}))}
        edges = [(index[u], index[v], d) for i in bores for (u, v), d in zip(pairwise(self.paths[i]), np.diff(self.station[i]))]
        u, v, d = (np.array(column) for column in zip(*edges))
        graph = csr_matrix((np.r_[d, d], (np.r_[u, v], np.r_[v, u])), shape=(len(index),)*2)
        portals = [v for v in index if v in self.junctions and any(self.level[i] >= 0 for i in self.junctions[v]) or v in self.anchors]
        reach = dijkstra(graph, indices=[index[v] for v in portals])
        mouth = np.array([self.anchors.get(v, max(self.desired[v], floor[v])) for v in portals])[:, None]
        weight = 1/np.maximum(reach, 1e-3)
        straight = (weight*mouth).sum(axis=0)/weight.sum(axis=0)
        depth = np.array([max(0, self.ground[v]) for v in index]) - COVER
        steepest = (mouth - .07*reach).max(axis=0)
        # Nor does it dive into the open sea: a mouth offshore stays above the water until the shore.
        afloat = np.array([self.water[v] == ground.WATERLINE for v in index])
        if afloat.any():
            self.low[np.array(list(index))[afloat]] = .35
            steepest = np.maximum(steepest, .35 - .07*dijkstra(graph, indices=np.flatnonzero(afloat), min_only=True))
        for v, height, limit in zip(index, np.maximum(np.minimum(straight, depth), steepest), np.maximum(depth, steepest)):
            self.desired[v] = height
            self.high[v] = min(self.high[v], limit+.3)
        # The approaches dive earlier where a building stands close to the mouth.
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
        path, station = self.paths[i], self.station[i]
        deep = np.flatnonzero(np.maximum(0, over[path])-heights >= BORE)
        if len(deep) and np.ptp(station[deep]) >= SHORTEST:
            return [int(deep[0]), int(deep[-1])]
        return None

    def crossings(self):
        """Actual crossings, never a shared end, with the samples that need headroom."""
        spans, over = [], []
        fixed = {i: road for i, road in self.area.kept.items()}
        ids = [*self.lines, *fixed]
        geometry = np.array([*self.lines.values(), *(sh.force_2d(road.line) for road in fixed.values())])
        level = self.level | {i: road.level for i, road in fixed.items()}
        ends = [{(round(x, 1), round(y, 1)) for x, y in (g.coords[0], g.coords[-1])} for g in geometry]
        for a, b in sh.STRtree(geometry).query(geometry[:len(self.lines)], predicate="crosses").T:
            if a >= b:
                continue
            i, j = ids[a], ids[b]
            for point in sh.get_parts(geometry[a].intersection(geometry[b])):
                p = np.array(sh.get_coordinates(point)[0])
                if any(math.dist(p, q) < .2 for q in ends[a] & ends[b]):
                    continue
                if level[i] == level[j]:
                    if ends[a] & ends[b]:
                        continue
                    raise ValueError(f"Unreviewed crossing between {i} and {j} at {p.round()}")
                upper, lower = (i, j) if (level[i] > level[j]) != bool({(i, j), (j, i)} & self.area.inverted) else (j, i)
                # Span the bus and both shoulders, not just the centreline.
                near = {k: self.paths[k][np.linalg.norm(self.xy[self.paths[k]]-p, axis=1) <= 8] for k in (i, j) if k in self.paths}
                if any(not len(n) for n in near.values()):
                    raise ValueError("Missing bridge samples")
                if (i, j) in self.area.flush:
                    self.low[near[i]] = self.high[near[i]] = fixed[j].line.interpolate(fixed[j].line.project(sh.Point(p))).z
                    continue
                spans.append([upper, lower, *p.round(3).tolist()])
                if j in near:
                    over += [(t, v, HEADROOM) for t in near[upper] for v in near[lower]]
                else:
                    height, room = fixed[j].line.interpolate(fixed[j].line.project(sh.Point(p))).z, HEADROOM-EASING
                    if upper == i:
                        self.low[near[i]] = np.maximum(self.low[near[i]], height+room)
                    else:
                        self.high[near[i]] = np.minimum(self.high[near[i]], height-room)
        return sorted(spans), over

    def forks(self, beside, steps):
        """The pairs of vertices on two arms of a junction, from the junction to one step past where their lanes part."""
        near = {node: [node, *(v for v, _ in steps[node])] for node in self.junctions}
        found = {(u, v) for around in near.values() for u in around for v in around if (u, v) in beside}
        pending = list(found)
        while pending:
            u, v = pending.pop()
            if beside[u, v] > LANES:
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
        beside, sideways, stacked = {}, [], []
        for u, v in cKDTree(self.xy).query_pairs(8.3, output_type="ndarray"):
            i, j = self.owner[u], self.owner[v]
            gap = self.xy[v]-self.xy[u]
            along = max(abs(gap @ self.tangent[u]), abs(gap @ self.tangent[v]))
            if i != j and along <= 4.2:
                beside[u, v] = np.linalg.norm(gap), along
        steps = both_ways(links)
        fork = self.forks({pair: gap for pair, (gap, _) in beside.items() if gap < LANES+.85}, steps)
        for (u, v), (gap, along) in beside.items():
            i, j = sorted((self.owner[u], self.owner[v]))
            apart, shoulder = abs(h[u]-h[v]), (i, j) in self.area.shoulders
            if self.level[i] != self.level[j] and apart >= SHARED and (u, v) not in fork and (i, j) not in self.area.merged:
                stacked.append((u, v, STACKED) if h[u] > h[v] else (v, u, STACKED))
            elif u not in self.anchors and v not in self.anchors and (
                    (u, v) in fork or gap*gap - along*along < (7.15 if shoulder else LANES)**2 and
                    (apart < SHARED or (i, j) in self.area.merged or self.names[i] == self.names[j] in self.area.twins)):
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
        half = np.array([self.width[i]/2 for i in self.owner])
        at, k = index.query(points, predicate="dwithin", distance=max(road.width for road in roads)/2+half.max()+1)
        lines, width = index.geometries[k], np.array([road.width/2 for road in roads])[k]
        along = sh.line_locate_point(lines, points[at])
        height = sh.get_z(sh.line_interpolate_point(lines, along))
        # A street does not reach past its ends.
        overlap = np.where((along > .01) & (along < sh.length(lines)-.01), width+half[at]+.35-sh.distance(lines, points[at]), 0)
        streets, shared = defaultdict(list), dict(self.anchors)
        for v, share, y in zip(at, overlap, height):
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

    def hold(self, shared, links):
        """Fix the heights shared with the retained streets, raised where a new road needs more length to climb to them."""
        slopes, v, y = Slopes(len(self.xy), links, []), np.array(list(shared)), np.array(list(shared.values()))
        known = np.full(len(self.xy), -np.inf)
        known[list(self.anchors)] = -np.array(list(self.anchors.values()))
        within_reach = np.minimum(y, -slopes.raised(known)[v])
        known[v] = within_reach
        eased = slopes.raised(known)[v]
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

    def fit(self):
        """Heights for every vertex. TD elevation is a relative level, not a height in metres."""
        reviewed = [(top, base, STACKED) for top, base in self.area.adjust(self)]
        for v, y in self.anchors.items():
            self.desired[v] = self.low[v] = self.high[v] = y
        links = self.climbs({})
        spans, over = self.crossings()
        slopes = Slopes(len(self.xy), links, over)
        self.bore_levels(slopes.raised(self.low, slopes.top, slopes.base))
        h = slopes.fit(self.desired, self.low, self.high, self.shallow, self.cut)
        shared = self.meet_retained(h, links)
        links = self.climbs(shared)
        self.hold(shared, links)
        sideways, stacked = self.neighbours(h, links, over)
        stacked += reviewed
        h = Slopes(len(self.xy), links+sideways, over+stacked).fit(self.desired, self.low, self.high, self.shallow, self.cut)
        return self.settle(h, links, sideways, over+stacked), spans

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
        limits += [(bend, -BEND, BEND, .995) for bend in bends]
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


def verge_masks(roads, kept):
    """Two bits per segment. Keep curbs and parapets out of joining roads."""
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
        row["verges"] = masks[start:end].tolist()
        start = end


def with_crossing(points, y):
    """The line with a point added wherever it passes through this height."""
    out = points[:1]
    for a, b in pairwise(points):
        if (a[1]-y)*(b[1]-y) < 0:
            f = (y-a[1])/(b[1]-a[1])
            out.append([a[i]+(b[i]-a[i])*f for i in range(3)])
        out.append(b)
    return out


def bridges(roads, crossings):
    """Mark the spans of a surface road, by their first and last points, that cross an open road below."""
    index = {road["id"]: road for road in roads}
    for upper, lower, *_ in crossings:
        top, base = index.get(upper), index.get(lower)
        if not top or not base or top["deck"]:
            continue
        below = sh.union_all([sh.force_2d(points_line(part)).buffer(base["width"]/2+2, cap_style="flat")
                              for part in ground.open_parts(base)])
        spans = [LineString([(a[0], a[2]), (b[0], b[2])]).buffer(top["width"]/2, cap_style="flat") for a, b in pairwise(top["points"])]
        over = np.flatnonzero(sh.intersects(spans, below))
        for run in np.split(over, np.flatnonzero(np.diff(over) > 1)+1) if len(over) else ():
            top.setdefault("bridges", []).append([int(run[0]), int(run[-1])+1])


def city_cuts(roads, kept):
    """Openings to cut from the flat city ground, where a road or the lining of a bore passes through it.

    Each is an outline, then the islands of ground in it. Returns them with the retaining walls along
    the open cuts, as [x, z, foot of the wall].
    """
    passages, cuts, floors = [], [], []
    for road in roads:
        points, half = road["points"], road["width"]/2+RIM
        parts = [(points, -.035)]
        if "covered" in road:
            first, last = road["covered"]
            parts = [(points[:first+1], -.035), (points[max(0, first-1):last+2], .3), (points[last:], -.035)]
        for part, top in parts:
            # The cut starts where the surface of the road meets the ground, usually between two points of the line.
            part = with_crossing(part, top)
            below = [k for k, (_, y, _) in enumerate(part) if y < top+1e-9 and (top < 0 or y > -LINING)]
            if len(below) < 2:
                continue
            city = ground.city_ground().intersection(points_line(part))
            inside = [k for k in below if city.distance(sh.Point(part[k][0], part[k][2])) < 1]
            for run in np.split(inside, np.flatnonzero(np.diff(inside) > 1)+1) if inside else ():
                if len(run) > 1:
                    line = [part[k] for k in run]
                    # Fill the outside of the bend where the next section carries on below the ground.
                    bends = [sh.Point(p[0], p[2]).buffer(half) for p in (line[0], line[-1])
                             if p[1] < -.4 and p in (points[0], points[-1])]
                    cut = sh.union_all([sh.force_2d(points_line(line)).buffer(half, cap_style="flat"), *bends])
                    passages.append(cut)
                    if top < 0:
                        cuts.append(cut)
                        floors.append(points_line(line))
    # Closing by 2 cm removes the hairlines where two passages meet.
    joined = sh.union_all(passages).buffer(.02, join_style="mitre").buffer(-.02, join_style="mitre").simplify(.02)
    openings = [[np.round(ring.coords[:-1], 2).tolist() for ring in (part.exterior, *part.interiors)]
                for part in sh.get_parts(joined) if not part.is_empty]
    if not cuts:
        return openings, []
    # Leave the streets open where they come down into a cut.
    near = sh.union_all(cuts).buffer(20)
    lines = [(points_line(r["points"]), r["width"]) for r in roads] + [(k.line, k.width) for k in kept.values()]
    streets = [span.buffer(width/2-.05, cap_style="flat") for line, width in lines if line.intersects(near)
               for a, b in pairwise(line.coords) if min(a[2], b[2]) < 1.5 and (span := LineString([a[:2], b[:2]])).intersects(near)]
    edge = sh.line_merge(sh.union_all(cuts).boundary.difference(sh.union_all(streets).buffer(.01)))
    index, walls, reach = sh.STRtree(floors), [], max(r["width"] for r in roads)/2+1
    for wall in sh.get_parts(edge):
        if wall.length > .5:
            xz = sh.get_coordinates(sh.segmentize(wall, 8))
            foot = np.zeros(len(xz))
            at, k = index.query(sh.points(xz), predicate="dwithin", distance=reach)
            level = sh.get_z(sh.line_interpolate_point(index.geometries[k], sh.line_locate_point(index.geometries[k], sh.points(xz[at]))))
            np.minimum.at(foot, at, level)
            walls.append(np.round(np.column_stack((xz, foot-.5)), 2).tolist())
    return openings, walls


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


def compile_network(area):
    """The road, crossing, circuit and tunnel tables of one district, as the game reads them."""
    traffic = Traffic(area)
    stubs = traffic.without_round_trip()
    if len(stubs) != area.loose:
        raise ValueError(f"Review {len(stubs)} sections without a legal round trip: {sorted(stubs)[:9]}")
    network = Network(area, traffic.lines)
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
        limits = speed_limits(traffic.lines[i], area.survey["postings"].get(str(i), []))
        afloat = np.isfinite(network.water[path]).mean()
        lined = level < 0 and network.lining(i, vertices[path, 1], cut if i in area.recessed else network.ground)
        roads.append(dict(id=i, name=name or "ACCESS ROAD", one_way=way == 3, width=network.width[i],
                          deck=bool(level > 0 or level == 0 and afloat > 0), tunnel=bool(lined), limits=limits,
                          points=vertices[path].tolist()))
        if lined:
            roads[-1] |= dict(zh=chinese, covered=lined)
    verge_masks(roads, area.kept)
    bridges(roads, crossings)
    openings, walls = city_cuts(roads, area.kept)
    return dict(roads=roads, crossings=crossings, drives=traffic.circuits(), openings=openings, walls=walls)


def publish(prefix, sources, table, scenery, check):
    ground.publish({prefix: dict(metadata=dict(version=1, inputs_sha256=sources), **table), prefix+"-scenery": scenery}, check)
    roads = table["roads"]
    print(f"ANTILA_{prefix.replace('-', '_').upper()}_OK: {len(roads)} roads, "
          f"{sum(points_line(r['points']).length for r in roads)/1000:.3f} km, {len(table['crossings'])} crossings, "
          f"{sum(len(cell['buildings']) for cell in scenery['cells'])} building parts, {scenery['parks']} park parts, "
          f"{len(scenery['trees'])} trees, {len(scenery['piers'])} piers")
