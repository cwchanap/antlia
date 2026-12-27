#!/usr/bin/env python3
"""Build the game's bus services from Transport Department route data (standard library only).

    python3 -I Tools/import_bus_routes.py JSON_BUS.json FB_ROUTE_LINE.json

Both inputs are downloads that stay out of the repository:
  JSON_BUS.json      SOURCES["stops"], every stop of every franchised bus route
  FB_ROUTE_LINE.json SOURCES["lines"], saved as GeoJSON in EPSG:4326

Each route listed in ROUTES is matched to the game's own directed road sections. A route that leaves the
map, or cannot be followed legally, stops the import. To add a route, add a line to ROUTES and run again.
Writes Data/bus-routes.json (what the menu needs) and Data/bus-routes/<number>.json (what a drive needs).
"""
import collections
import datetime
import hashlib
import heapq
import json
import math
import re
import sys
import zlib
from pathlib import Path

DATA = Path(__file__).resolve().parent.parent / "Data"

# number, TD routeId, TD routeSeq, area, map colour. The catalog keeps this order.
# first: the TD stop the game starts at. origin: what to call that start.
ROUTES = [
    # KMB 1 starts at its second stop: the Salisbury Road approach from Star Ferry is not joined to Nathan Road.
    ("1", 1001, 2, "Kowloon", "e2231a", {"first": 2, "origin": ("Tsim Sha Tsui", "尖沙咀")}),
    ("211", 1059, 1, "Kowloon", "e2231a", {}),
    ("281", 1000081, 1, "Sha Tin", "d9730d", {}),
    ("81K", 1337, 1, "Sha Tin", "d9730d", {}),
    ("22D", 1000374, 1, "Kowloon", "e2231a", {}),
    ("296M", 1160, 1, "Tseung Kwan O", "0b6bd3", {}),
]

SOURCES = {
    "stops": "https://static.data.gov.hk/td/routes-fares-geojson/JSON_BUS.json",
    "lines": "https://portal.csdi.gov.hk/server/services/common/td_rcd_1638844988873_41214/MapServer/WFSServer"
             "?service=WFS&version=2.0.0&request=GetFeature&typeName=csdi:FB_ROUTE_LINE&outputFormat=geojson&srsName=EPSG:4326",
}

MERGE_METRES = 60    # consecutive stops closer than this become one
FIRST_STOP = 41      # room for the bus to pull up to the first bay
END_MARGIN = 20      # road left beyond the last bay


def game(lon, lat):
    """Game plan coordinates: +x east, -z north, metres."""
    return ((lon - 114.17232) * 111320 * math.cos(math.radians(22.295)), -(lat - 22.295) * 111320)


def read(name):
    return json.loads((DATA / name).read_text(encoding="utf-8-sig"))


def angle(a):
    return abs((a + math.pi) % (2 * math.pi) - math.pi)


def closest(p, a, b, start, end, low, high):
    """(t, gap) of the point nearest p on segment a-b, which runs from distance start to end along its line,
    keeping to the part of it between distances low and high."""
    dx, dz = b[0] - a[0], b[1] - a[1]
    span = max(end - start, 1e-9)
    t = ((p[0] - a[0]) * dx + (p[1] - a[1]) * dz) / max(dx * dx + dz * dz, 1e-9)
    t = max(0, (low - start) / span, min(1, (high - start) / span, t))
    return t, math.hypot(a[0] + dx * t - p[0], a[1] + dz * t - p[1])


class Road:
    def __init__(self, points, one_way, raised, tunnel, name, level):
        # points are (x, y or None, z); one_way is +1 along the points, -1 against them, 0 both ways.
        self.points, self.one_way, self.raised, self.tunnel, self.name, self.level = points, one_way, raised, tunnel, name, level

    def plan_length(self):
        return sum(math.hypot(b[0] - a[0], b[2] - a[2]) for a, b in zip(self.points, self.points[1:]))


def load_roads():
    """The road sections the game loads, keyed by the ids it uses, with their legal directions."""
    survey = {}
    for name in ("cross-harbour-source", "kowloon-area-source", "sha-tin-road-source"):
        for feature in read(name + ".geojson")["features"]:
            shape = feature["geometry"]
            line = shape["coordinates"] if shape["type"] == "LineString" else [p for part in shape["coordinates"] for p in part]
            properties = feature["properties"]
            survey[properties["source_id"]] = (str(properties["TRAVEL_DIRECTION"]), game(*line[0][:2]), game(*line[-1][:2]))
    roads = {}
    area = read("kowloon-area-roads.json")
    for row in (read("cross-harbour-runtime.json")["roads"] + area["roads"] + area["reprofiled_roads"]
                + read("sha-tin-roads.json")["roads"]):
        points = [(p[0], p[1] if len(p) == 3 else None, p[-1]) for p in row["points"]]
        code, start, end = survey[row["id"]]
        one_way = 0
        if code == "3":  # one-way against the digitised order; runtime points may be reversed
            first = (points[0][0], points[0][2])
            one_way = -1 if math.dist(first, start) <= math.dist(first, end) else 1
        level = row.get("source_level", 0)
        roads[row["id"]] = Road(points, one_way, row.get("elevated", level > 0), row.get("tunnel", level < 0), row["name"], level)
    for row in read("sun-tin-wai.json")["roads"]:
        roads[row["id"]] = Road([(p[0], None, p[1]) for p in row["points"]], 1 if row["direction"] == 3 else 0,
                                False, False, row["name"], row["source_level"])
    for name in ("sha-tin-district", "sai-kung", "tai-po"):
        for row in read(name + ".json")["roads"]:
            roads["TD_" + str(row["id"])] = Road([tuple(p) for p in row["points"]], 1 if row["one_way"] else 0,
                                                 row["deck"], row["tunnel"], row["name"],
                                                 1 if row["deck"] else -1 if row["tunnel"] else 0)
    # The separately modelled Nathan Road corridor, northbound, joined to the harbour road that continues it.
    corridor = [(p[0], 0.0, p[1]) for p in read("nathan-road.json")["points"]]
    roads["NATHAN"] = Road(corridor + [(-70.8, 0.0, -1164.2)], 1, False, False, "NATHAN ROAD", 0)
    return roads


class Graph:
    def __init__(self, roads):
        self.roads, self.nodes, self.index = roads, [], collections.defaultdict(list)
        self.out, self.ends = collections.defaultdict(list), {}
        for key, road in roads.items():
            a, b = self.node(road.points[0], road.level), self.node(road.points[-1], road.level)
            self.ends[key] = (a, b)
            if road.one_way >= 0:
                self.out[a].append((b, key, False))
            if road.one_way <= 0:
                self.out[b].append((a, key, True))

    def node(self, p, level):
        """Sections join where their ends meet in plan and at the same height (or survey level)."""
        x, z = int(math.floor(p[0])), int(math.floor(p[2]))
        for i in (-1, 0, 1):
            for j in (-1, 0, 1):
                for n in self.index.get((x + i, z + j), ()):
                    q, other = self.nodes[n]
                    if math.hypot(q[0] - p[0], q[2] - p[2]) <= .6 and (
                            abs(q[1] - p[1]) < 1.5 if p[1] is not None and q[1] is not None else other == level):
                        return n
        self.nodes.append((p, level))
        self.index[(x, z)].append(len(self.nodes) - 1)
        return len(self.nodes) - 1


class Line:
    """A published route line: one part per interval between stops."""

    def __init__(self, parts):
        self.points, self.along, self.marks = [], [], [0]  # marks: line distance of each stop
        d = 0
        for part in parts:
            for q in part:
                p = game(*q[:2])
                if self.points:
                    step = math.dist(self.points[-1], p)
                    if step < .05:
                        continue
                    d += step
                self.points.append(p)
                self.along.append(d)
            self.marks.append(d)
        self.length = d
        self.grid = collections.defaultdict(list)
        for k, (a, b) in enumerate(zip(self.points, self.points[1:])):
            for x in range(int((min(a[0], b[0]) - 40) // 50), int((max(a[0], b[0]) + 40) // 50) + 1):
                for z in range(int((min(a[1], b[1]) - 40) // 50), int((max(a[1], b[1]) + 40) // 50) + 1):
                    self.grid[(x, z)].append(k)

    def project(self, p, low, high):
        """Nearest (gap, distance, heading) on the stretch of line between two distances."""
        best = (1e9, 0, 0)
        for k in self.grid.get((int(p[0] // 50), int(p[1] // 50)), ()):
            if self.along[k + 1] < low or self.along[k] > high:
                continue
            a, b, start, end = self.points[k], self.points[k + 1], self.along[k], self.along[k + 1]
            t, gap = closest(p, a, b, start, end, low, high)
            if gap < best[0]:
                best = (gap, start + t * (end - start), math.atan2(b[1] - a[1], b[0] - a[0]))
        return best


def sample(points, step):
    """(distance, plan point, heading, spacing) along a polyline."""
    d = 0
    yield 0, (points[0][0], points[0][2]), None, 0
    for a, b in zip(points, points[1:]):
        length = math.hypot(b[0] - a[0], b[2] - a[2])
        n = max(1, int(math.ceil(length / step)))
        heading = math.atan2(b[2] - a[2], b[0] - a[0])
        for j in range(1, n + 1):
            t = j / n
            yield d + length * t, (a[0] + (b[0] - a[0]) * t, a[2] + (b[2] - a[2]) * t), heading, length / n
        d += length


def walk(road, reverse, line, progress, skip, corridor=22):
    """Follow one section along the line. Returns (cost, progress, end distance or None) or None if it leaves."""
    cost = 0
    for s, q, heading, ds in sample(road.points[::-1] if reverse else road.points, 4):
        if s < skip or heading is None:
            continue
        ds = min(ds, s - skip)
        gap, at, along = line.project(q, progress - 12, progress + ds + 30)
        if gap > corridor:
            # Leaving the line is only allowed after its end.
            return (cost, line.length, s - ds) if progress >= line.length - 25 else None
        turn = angle(heading - along)
        advance = max(0, at - progress)
        cost += ds * (1 + (gap / 5) ** 2) + abs(advance - ds) * (1.5 if gap < 12 else 3) + (ds * 4 if turn > 2.0 else 0)
        # A stop belongs on the ground road, not on a flyover or in a tunnel beside it.
        if (road.raised or road.tunnel) and any(abs(at - x) < 25 for x in line.marks):
            cost += ds * 6
        progress = max(progress, at)
        if progress >= line.length - .5:
            return cost, line.length, s
    return cost, progress, None


def match(graph, line, begin):
    """Cheapest legal chain of sections from line distance `begin` to its end: [(id, reversed, from, to)]."""
    heap, best, ticket = [], {}, 0
    for key, road in graph.roads.items():
        for reverse in (False, True):
            if road.one_way == (1 if reverse else -1):
                continue
            entry = None  # where on this section the line starts, if it does
            for s, q, heading, _ in sample(road.points[::-1] if reverse else road.points, 2):
                gap, at, along = line.project(q, begin, begin + 60)
                if gap < 22 and heading is not None and angle(heading - along) < 1.2:
                    penalty = (at - begin) * 8 + gap * gap
                    if entry is None or penalty < entry[0]:
                        entry = (penalty, s, at)
            if entry is None:
                continue
            penalty, s, at = entry
            step = walk(road, reverse, line, at, s)
            if step is None:
                continue
            ticket += 1
            to = graph.ends[key][0 if reverse else 1]
            heapq.heappush(heap, (step[0] + penalty, ticket, to, step[1], ((key, reverse, s, step[2]), None)))
    furthest = 0
    while heap:
        cost, _, node, progress, chain = heapq.heappop(heap)
        if progress >= line.length - 35:
            path = []
            while chain:
                path.append(chain[0])
                chain = chain[1]
            return path[::-1]
        furthest = max(furthest, progress)
        state = (node, int(progress // 15), chain[0][0])
        if state in best and best[state] <= cost:
            continue
        best[state] = cost
        for to, key, reverse in graph.out[node]:
            if key == chain[0][0]:
                continue  # no U-turn onto the same section
            step = walk(graph.roads[key], reverse, line, progress, 0)
            if step is None:
                continue
            ticket += 1
            heapq.heappush(heap, (cost + step[0] + .5, ticket, to, step[1], ((key, reverse, 0, step[2]), chain)))
    x, z = line.points[next(i for i, a in enumerate(line.along) if a >= furthest)]
    raise SystemExit(f"no legal road path: stuck {furthest:.0f} m along the {line.length:.0f} m line, at ({x:.0f}, {z:.0f})")


def assemble(roads, path):
    """The plan polyline exactly as the game joins it, with the start and length of the part it drives."""
    points = []
    for key, reverse, _, _ in path:
        section = [(p[0], p[2]) for p in (roads[key].points[::-1] if reverse else roads[key].points)]
        joint = length(points) + math.dist(points[-1], section[0]) if points else 0  # where this section starts
        for p in section:
            if not points or math.dist(points[-1], p) >= .01:
                points.append(p)
    start, end = path[0][2], path[-1][3]
    return points, start, (length(points) if end is None else joint + end) - start


def length(points):
    return sum(math.dist(a, b) for a, b in zip(points, points[1:]))


class Polyline:
    def __init__(self, points):
        self.points, self.along = points, [0]
        for a, b in zip(points, points[1:]):
            self.along.append(self.along[-1] + math.dist(a, b))

    def at(self, d):
        for k in range(len(self.points) - 1):
            if self.along[k + 1] >= d:
                t = (d - self.along[k]) / max(self.along[k + 1] - self.along[k], 1e-9)
                a, b = self.points[k], self.points[k + 1]
                return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)
        return self.points[-1]

    def nearest(self, p, low, high):
        best = (1e9, low)
        for k, (a, b) in enumerate(zip(self.points, self.points[1:])):
            if self.along[k + 1] < low or self.along[k] > high:
                continue
            start, end = self.along[k], self.along[k + 1]
            t, gap = closest(p, a, b, start, end, low, high)
            if gap < best[0]:
                best = (gap, start + t * (end - start))
        return best


def stop_distances(line, path, start, stops, first):
    """Distance along the driven path of each stop, using the line's own order so loops cannot confuse it."""
    progress, reached = max(0, line.marks[first] - 60), []
    d = start
    while d <= path.along[-1]:
        _, at, _ = line.project(path.at(d), progress - 12, progress + 40)
        progress = max(progress, at)
        reached.append((d, progress))
        d += 4
    result, previous = [], start
    for k, stop in enumerate(stops):
        mark = line.marks[first + k]
        rough = next((d for d, p in reached if p >= mark - 1), path.along[-1])
        # The line is not always split exactly at its stops, so look well either side.
        gap, d = path.nearest(game(*stop["geometry"]["coordinates"][:2]), max(previous, rough - 150), rough + 150)
        if gap > 60:
            raise SystemExit(f"stop {k + 1 + first} {stop['properties']['stopNameE']} is {gap:.0f} m from the driven road, "
                             f"searched {max(previous, rough - 150) - start:.0f}-{rough + 150 - start:.0f} m")
        previous = d
        result.append(d - start)
    return result


def title(name):
    """KMB publishes English names in capitals."""
    if name != name.upper():
        return name
    words = re.sub(r"[A-Z]+(?:'[A-Z]+)?", lambda m: m[0] if m[0] in ("BBI", "MTR", "TKO", "HK") else m[0].capitalize(), name)
    return re.sub(r",(?=\S)", ", ", words)


def terminal(properties, seq, which):
    """A route end in (English, Chinese). TD names both ends in the direction of sequence 1."""
    key = "locStartName" if (which == "from") == (seq == 1) else "locEndName"
    english = re.sub(r"\s*\((?:circular)\)", "", title(properties[key + "E"]), flags=re.IGNORECASE)
    return [english.strip(), re.sub(r"\s*\(循環線\)", "", properties[key + "C"]).strip()]


def build(graph, number, seq, stops, parts, options):
    first = options.get("first", 1) - 1
    line = Line(parts)
    if len(line.marks) != len(stops):
        raise SystemExit(f"{len(parts)} line parts do not fit {len(stops)} stops")
    path = match(graph, line, max(0, line.marks[first] - 45) if first else 0)
    points, start, driven = assemble(graph.roads, path)
    polyline = Polyline(points)
    stops = stops[first:]
    distances = stop_distances(line, polyline, start, stops, first)
    kept = []
    for stop, d in zip(stops, distances):
        d = min(max(d, FIRST_STOP), driven - END_MARGIN)
        if kept and d - kept[-1][1] < MERGE_METRES:
            if stop is stops[-1]:
                kept[-1] = (stop, d)  # keep the terminus name
            print(f"  {number}: merged {stop['properties']['stopNameE']} with its neighbour")
            continue
        kept.append((stop, d))
    head = stops[0]["properties"]
    origin = options.get("origin") or terminal(head, seq, "from")
    destination = terminal(head, seq, "to")
    circular = "(CIRCULAR)" in (head["locEndNameE"] + head["locStartNameE"]).upper()
    entry = {
        "number": number, "operator": head["companyCode"], "from": list(origin), "to": destination, "circular": circular,
        "length": round(driven), "stops": [[title(s["properties"]["stopNameE"]), s["properties"]["stopNameC"]] for s, _ in kept],
        "file": f"bus-routes/{number}.json",
    }
    # Waiting passengers are invented (there is no ridership data) but never change between runs.
    detail = {
        "number": number, "sections": [("-" if reverse else "") + key for key, reverse, _, _ in path],
        "from": round(start, 2), "length": round(driven, 2),
        "stops": [{"name": title(s["properties"]["stopNameE"]), "at": round(d, 1),
                   "passengers": 0 if i == len(kept) - 1 else 2 + zlib.crc32(f"{number}:{i}".encode()) % 6}
                  for i, (s, d) in enumerate(kept)],
    }
    return entry, detail


def write(path, value):
    """Compact JSON with one row per route, stop or block, so diffs stay readable."""
    def dump(v, depth):
        if depth < 2 and isinstance(v, dict):
            return "{\n" + ",\n".join(f"{json.dumps(k)}:{dump(x, depth + 1)}" for k, x in v.items()) + "\n}"
        if depth < 2 and isinstance(v, list) and v and isinstance(v[0], dict):
            return "[\n" + ",\n".join(dump(x, depth + 1) for x in v) + "\n]"
        return json.dumps(v, ensure_ascii=False, separators=(",", ":"))
    path.write_text(dump(value, 0) + "\n", encoding="utf-8")


def main():
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    inputs = {"stops": Path(sys.argv[1]), "lines": Path(sys.argv[2])}
    features = {name: json.loads(path.read_text(encoding="utf-8-sig"))["features"] for name, path in inputs.items()}
    graph = Graph(load_roads())
    entries, details = [], []
    for number, route, seq, area, colour, options in ROUTES:
        stops = sorted((f for f in features["stops"] if f["properties"]["routeId"] == route and f["properties"]["routeSeq"] == seq),
                       key=lambda f: f["properties"]["stopSeq"])
        lines = [f["geometry"] for f in features["lines"]
                 if f["properties"]["ROUTE_ID"] == route and f["properties"]["ROUTE_SEQ"] == seq]
        if not stops or len(lines) != 1:
            raise SystemExit(f"{number}: expected stops and one line for route {route}/{seq}")
        parts = lines[0]["coordinates"] if lines[0]["type"] == "MultiLineString" else [lines[0]["coordinates"]]
        try:
            entry, detail = build(graph, number, seq, stops, parts, options)
        except SystemExit as error:
            raise SystemExit(f"{number}: {error}")
        entry.update(area=area, color=colour, td_route=[route, seq])
        entries.append(entry)
        details.append(detail)
        print(f"{number}: {len(detail['sections'])} sections, {detail['length']:.0f} m, {len(detail['stops'])} stops")
    metadata = {
        "generator": "Tools/import_bus_routes.py",
        "source": "Transport Department, Government of the Hong Kong SAR, via DATA.GOV.HK and the CSDI portal",
        "terms": "https://data.gov.hk/en/terms-and-conditions",
        "retrieved": datetime.date.fromtimestamp(inputs["stops"].stat().st_mtime).isoformat(),
        "files": {name: {"url": SOURCES[name], "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}
                  for name, path in inputs.items()},
        "authored": "Route numbers, stop names and positions and route lines follow the sources. "
                    "Waiting passenger counts are invented.",
    }
    (DATA / "bus-routes").mkdir(exist_ok=True)
    for detail in details:
        write(DATA / "bus-routes" / f"{detail['number']}.json", detail)
    write(DATA / "bus-routes.json", {"metadata": metadata, "routes": entries})


if __name__ == "__main__":
    main()
