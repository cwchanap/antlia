"""Rebuild the district from the bundled TD, HAD and LandsD extracts, entirely offline."""
import argparse
from collections import defaultdict
from dataclasses import dataclass
from functools import cache
from hashlib import file_digest, sha256
import heapq
from itertools import pairwise
import json
import math
from pathlib import Path
import re
from shutil import copyfile
from tempfile import TemporaryDirectory
import zipfile

import numpy as np
from pyproj import Transformer
from scipy.cluster.hierarchy import DisjointSet
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import map_coordinates
from scipy.spatial import cKDTree
import shapely as sh
from shapely.geometry import LineString, Polygon, Point

from import_map import ROOT, local
from import_sha_tin_speed_limits import projected_events, limit_ranges
import import_sun_tin_wai as estate

DATA = ROOT / "Data"
PREFIX = "sha-tin-district"
SOURCES = {
    "source": "a0881168abeb62621001b2d6637636134d2e5d748eeaf4a973d35eaec9ef4013",
    "building-source": "204d9116c4d505f81074ddc44f4d9c443b3fc189a42976ec63ace8701371e735",
    "elevation-source": "c443c5ac5278d66d99d5652877b67c81a4011c73980e691f110c4cfe571297d9",
    "landscape": "01c8541ec673a30c0fec1ba10a36651e9c4f09b31677f73890195d0446e52c63",
}
STEP = 32
GRADE = .077
MAX_SAMPLE = 4
JOIN_TOLERANCE = .02


def source(kind):
    payload = (DATA / f"{PREFIX}-{kind}.json").read_bytes()
    if sha256(payload).hexdigest() != SOURCES[kind]:
        raise ValueError(f"Review changes to the district {kind} extract first")
    return json.loads(payload)


def terrain(land):
    """Interpolate local surveyed ground, preserving every sample on the original ridge."""
    controls = np.asarray(source("elevation-source")["controls"])
    east, north, height = controls[:, :3].T / 100
    x, z = local(Transformer.from_crs(2326, 4326, always_xy=True).transform(east + 830000, north + 820000))
    x0, z0, x1, z1 = land["metadata"]["bounds_m"]
    grid = np.mgrid[z0:z1+1:STEP, x0:x1+1:STEP]
    xy = np.column_stack((grid[1].ravel(), grid[0].ravel()))
    previous = json.loads((DATA / "sha-tin-terrain.json").read_bytes())
    retained = np.array(previous["north_context"]["heights"] + previous["heights"]).reshape(-1, previous["columns"])
    col = (previous["origin"][0] - x0)//STEP
    row = (previous["origin"][1] - z0)//STEP - previous["north_context"]["rows"]
    inside = np.s_[row:row+retained.shape[0], col:col+retained.shape[1]]
    edge = np.ones(retained.shape, dtype=bool)
    edge[1:-1, 1:-1] = False
    controls = np.vstack((np.column_stack((x, z)), np.column_stack((grid[1][inside][edge], grid[0][inside][edge]))))
    values = np.concatenate((height, retained[edge]))
    result = LinearNDInterpolator(controls, values)(xy)
    # Only the far edge of the backdrop can lie beyond the surveyed hull.
    missing = ~np.isfinite(result)
    if missing.any():
        _, nearest = cKDTree(controls).query(xy[missing])
        result[missing] = values[nearest]
    result = result.reshape(grid.shape[1:])
    result[inside] = retained
    if result.min() < -20 or result.max() > 1000:
        raise ValueError("Unexpected elevation in the Sha Tin survey")
    return np.round(result, 2)


@cache
def estate_roads():
    # The estate scenery depends on this district. Only its road survey is
    # needed for the first pass, before either generated layout exists.
    roads, _ = estate.compile_roads(estate.source("road", estate.ROADS))
    return roads


def existing_roads():
    original = json.loads((DATA / "sha-tin-roads.json").read_bytes())["roads"]
    return {int(row["id"][3:]): LineString(row["points"]) for row in original + estate_roads()}


def access_record(row):
    # The extract omits audit fields, null limits and standard all-day defaults.
    defaults = {"PART_TIME_PROHIBITION": "N", "EFF_ALL_DAYS": "Y", "OTHER_REST_TYPE_GV": "NA"}
    return {k: v for k, v in row.items()
            if k not in ("REMARKS", "CRE_DATE", "LAST_UPD_DATE_V")
            and v != defaults.get(k) and not (k.startswith("MAX_") and v == "&lt;Null&gt;")}


def verify_td(directory, survey, *, retained=None):
    """Check the optional original archives and replay the signed movements."""
    for table, receipt in survey["metadata"]["archive"].items():
        path = directory / (table + ".kmz")
        with path.open("rb") as stream:
            if file_digest(stream, "sha256").hexdigest() != receipt["sha256"]:
                raise ValueError(f"Review the new {table} archive before replaying this edition")
        if table == "CENTERLINE":
            continue  # CSDI native order is the geometry source, not KMZ order.
        with zipfile.ZipFile(path) as archive:
            rows = archive.read("doc.kml").decode().split("<Placemark ")[1:]
        new = {r[0] for r in survey["roads"]}
        if table == "TURN":
            ids = new | (existing_roads() if retained is None else retained).keys()
            records = []
            for row in rows:
                a = dict(re.findall(r"<td>(\w+)</td>\s*<td>(.*?)</td>", row))
                path_ids = [int(a[f"Edge{i}FID"]) for i in range(1, 9) if a[f"Edge{i}FID"].isdigit()]
                if a["NO_TURN"] == "-1" and set(path_ids) <= ids:
                    records.append([int(a["TURN_ID"]), *path_ids])
            if sorted(records) != survey["prohibited_turns"]:
                raise ValueError("District turn extract does not match TD")
        elif table == "SPEED_LIMIT":
            def posting(a):
                return a["SPEED_LIMIT_ID"], a["ROAD_ROUTE_ID"], a["BOUND"], a["SPEED_LIMIT"]

            present = []
            for road, events in survey["postings"].items():
                for event in events:
                    record = posting(event["properties"])
                    if record[1] != road:
                        raise ValueError(f"Speed posting {record[0]} grouped under the wrong road")
                    present.append(record)
            actual = []
            for row in rows:
                a = dict(re.findall(r"<td>(\w+)</td>\s*<td>(.*?)</td>", row))
                if int(a["ROAD_ROUTE_ID"]) in new:
                    actual.append(posting(a))
            if sorted(actual) != sorted(present):
                raise ValueError("District speed-limit extract does not match TD")
        else:
            events = [dict(re.findall(r"<td>(\w+)</td>\s*<td>(.*?)</td>", row)) for row in rows]
            actual = [a for a in events if int(a["ROAD_ROUTE_ID"]) in new]
            selected = survey["access"][table]
            if [access_record(row) for row in actual] != selected:
                raise ValueError(f"Incomplete {table} extract")
    area = "SHA_TIN_DISTRICT" if retained is None else "TSEUNG_KWAN_O"
    print(f"ANTILA_{area}_TD_OK: six TD archives, turn, access and speed inventories")


def endpoint_labels(ends, positions):
    groups = DisjointSet(ends)
    for a, b in sorted(cKDTree(positions).query_pairs(JOIN_TOLERANCE)):
        groups.merge(ends[a], ends[b])
    return {end: groups[end] for end in ends}


@dataclass
class Connections:
    """Existing roads at the edge of a new district, in game point order."""
    roads: dict
    two_way: set
    reversed: set
    heights: dict
    start: int
    joins: int
    decks: tuple = ()
    shared_shoulders: tuple = ()


def tai_wai_connections():
    # The original Lion Rock package stores its paths in reverse native order.
    rows = json.loads((DATA / "sha-tin-roads.json").read_bytes())["roads"]
    reverse = {int(r["id"][3:]) for r in rows}
    decks = tuple(int(r["id"][3:]) for r in rows if r["source_level"] > 0)
    directions = json.loads((DATA / "drive-directions.json").read_bytes())["directions"]
    two_way = {i for i in reverse if directions[f"TD_{i}"] == 0}
    two_way.update(int(r["id"][3:]) for r in estate_roads() if r["direction"] == 1)
    shoulders = ((58571, 59954), (62348, 63019), (61475, 62547), (64564, 64565),
                 (58286, 112213), (57648, 145520), (92593, 297098))
    return Connections(existing_roads(), two_way, reverse, JOIN_HEIGHTS, 58101, 28, decks, shoulders)


def validate_network(survey, connections, approach_names=()):
    old = connections.roads
    lines = {i: LineString(points) for i, _, _, _, _, points in survey["roads"]}
    two_way = {i for i, _, _, d, _, _ in survey["roads"] if d == 1}
    if len(lines) != len(survey["roads"]) or lines.keys() & old.keys():
        raise ValueError("Duplicate district or retained section")
    district = Polygon(survey["boundary"][0])
    for i, name, *_ in survey["roads"]:
        if name not in approach_names and not district.intersects(lines[i]):
            raise ValueError(f"Unexpected road {i} outside the district")
    for row in survey["access"]["PROHIBITION"]:
        if ("ALL" in row["INC_VEH_TYPE"] or "FB" in row["INC_VEH_TYPE"].split(",")) and "FB" not in row["EXC_VEH_TYPE"].split(","):
            raise ValueError("Bus access prohibited on " + row["ROAD_ROUTE_ID"])
    if survey["access"]["PERMIT"]:
        raise ValueError("The bus circuit requires a permit")
    for row in survey["access"]["VEHICLE_RESTRICTION"]:
        # The stock bus fits a 4.6 m clearance and an 11 m length limit.
        required = {"ROAD_ROUTE_ID", "VR_ID", "BOUND"}
        limits = {k: v for k, v in row.items() if k not in required}
        if not required <= row.keys() or limits not in ({"MAX_HEIGHT": "4.6"}, {"MAX_LENGTH": "11"}, {"MAX_LENGTH": "12"}):
            raise ValueError(f"Unreviewed vehicle restriction {row}")
    all_lines = lines | old
    prohibited = {tuple(row[1:]) for row in survey["prohibited_turns"]}
    two_way.update(connections.two_way)
    if any(len(move) != 2 for move in prohibited):
        raise ValueError("Review multi-section turn restrictions")

    # Each vertex is a legal direction of travel on a section. Join surveyed
    # endpoints within 2 cm, then apply the TD turn table before searching.
    ends = [(i, k) for i in all_lines for k in (0, -1)]
    positions = [all_lines[i].coords[k] for i, k in ends]
    labels = endpoint_labels(ends, positions)
    entries, exits = defaultdict(list), {}
    for i in all_lines:
        first, last = (-1, 0) if i in connections.reversed else (0, -1)
        entries[labels[i, first]].append(i)
        exits[i] = labels[i, last]
        if i in two_way:
            entries[labels[i, last]].append(-i)
            exits[-i] = labels[i, first]
    forward, reverse = defaultdict(set), defaultdict(set)
    for i, end in exits.items():
        for j in entries[end]:
            if i != -j and (abs(i), abs(j)) not in prohibited:
                forward[i].add(j)
                reverse[j].add(i)
    for outward, back in survey["drives"]:
        lap = outward + back
        for i, j in pairwise(lap + lap[:1]):
            if j not in forward[i]:
                raise ValueError(f"Invalid turn or missing join between {i} and {j}")

    def reachable(edges):
        pending, seen = [connections.start], {connections.start}
        while pending:
            new = edges[pending.pop()] - seen
            seen.update(new)
            pending.extend(new)
        return seen

    missing = set(lines) - {abs(i) for i in reachable(forward) & reachable(reverse)}
    if missing:
        raise ValueError(f"No legal round trip through {len(missing)} sections including {sorted(missing)[:6]}")
    return lines


def section_samples(line):
    count = max(1, math.ceil(line.length / MAX_SAMPLE))
    return sh.get_coordinates(sh.line_interpolate_point(line, np.linspace(0, 1, count+1), normalized=True))


def sampled_ground(xz, grid, origin):
    return np.maximum(0, map_coordinates(grid, ((xz - origin)/STEP).T[::-1], order=1, mode="nearest") - 8) * .8


def district_water(land):
    return sh.MultiPolygon([Polygon(r) for r in land["water"]]) if "water" in land else Polygon(land["river"])


def profiles(survey, lines, land, grid, connections, fit_levels=None):
    """Fit continuous profiles. TD elevation is a relative level, not a height in metres."""
    names = {i: name for i, name, *_ in survey["roads"]}
    level = {i: h for i, _, _, _, h, _ in survey["roads"]}
    samples = {i: section_samples(line) for i, line in lines.items()}
    # Three TD junctions differ by a millimetre after projection.
    ends = [p for xy in samples.values() for p in (xy[0], xy[-1])]
    for index, representative in endpoint_labels(range(len(ends)), ends).items():
        ends[index][:] = ends[representative]
    lookup, links, paths = {}, defaultdict(list), {}
    junctions = defaultdict(list)
    for i, xy in samples.items():
        path = [lookup.setdefault(tuple(p), len(lookup)) for p in xy]
        paths[i] = path
        for end in (0, -1):
            junctions[path[end]].append(i)
    xy = np.array(list(lookup))
    terrain_y = sampled_ground(xy, grid, land["metadata"]["bounds_m"][:2])
    desired = np.maximum(.35, terrain_y)
    water = district_water(land)
    sh.prepare(water)
    over_water = sh.contains_xy(water, xy[:, 0], xy[:, 1])
    anchors = {}
    old = connections.roads
    old_points = [(i, end, line.coords[end]) for i, line in old.items() for end in (0, -1)]
    tree = cKDTree([p for _, _, p in old_points])
    for vertex in junctions:
        distance, at = tree.query(xy[vertex])
        if distance <= JOIN_TOLERANCE:
            i, end, p = old_points[at]
            anchors[vertex] = connections.heights.get((i, end), 0)
            xy[vertex] = p
    if len(anchors) != connections.joins:
        raise ValueError(f"Expected {connections.joins} retained junctions, found {len(anchors)}")

    # Keep the curb lanes at the same height on tight two-arm turns.
    def sharp(node):
        arms = junctions[node]
        if len(arms) != 2:
            return False
        a, b = (xy[paths[i][1 if paths[i][0] == node else -2]] - xy[node] for i in arms)
        return np.dot(a, b) > -.3 * np.linalg.norm(a) * np.linalg.norm(b)

    bridge_ids = set()
    for i, path in paths.items():
        if level[i] > 0 or over_water[path].any():
            bridge_ids.add(i)
        if level[i] > 0:
            desired[path] = np.maximum(desired[path], 6 * level[i])
        elif level[i] < 0:
            desired[path] = np.linspace(desired[path[0]], desired[path[-1]], len(path))
        # Keep an apron across the shoulders at junctions. Ease into the hill
        # over a bus length, so both ends of the rigid chassis stay supported.
        lengths = np.linalg.norm(np.diff(xy[path], axis=0), axis=1)
        station = np.r_[0, np.cumsum(lengths)]
        run = np.full(len(lengths), np.inf)
        for v, distances in ((path[0], station), (path[-1], station[-1]-station)):
            if len(junctions[v]) > 2 or sharp(v) or (v in anchors and (station[-1] > 35 or anchors[v] == 0)):
                run = np.minimum(run, (distances[:-1] + distances[1:])/2)
        # Preserve the northbound Hung Mui Kuk split, which shares a steep
        # approach with TD_59506, and match the three existing estate aprons.
        # Both sides of the Rural Committee Road junction are still
        # within the swept path of turning buses. Start the climb on the deck.
        if i in (60559, 61199):
            run[:] = 0
        elif i in (61148, 62332):
            # The slip lanes on Sai Sha Road share a long, shallow merge.
            # Keep the two strips level until the full bus can straddle them.
            run = np.minimum(run, np.maximum(0, station[-1] - station[1:] - 26))
        if i == 59930:
            run[:] = np.inf
            anchors[path[11]] = 34.395
            anchors[path[20]] = 35.6
        elif i == 58745:
            # Run the upper branch beside TD_64501 at the same climbing
            # grade. The junction lands on the crest of Hung Mui Kuk Road.
            run[:] = np.inf
            # Survey stations on the outer curve opposite TD_58552 and
            # TD_64501. Mismatched shoulders would form a vertical ledge.
            for at, height in ((6, 34.68), (12, 34.70), (15, 34.87), (18, 35.33),
                               (22, 36.29), (26, 37.35), (30, 38.43), (33, 39.29), (36, 40.275)):
                anchors[path[at]] = height
        elif i == 58285:
            anchors[path[0]] = 25.46
        elif i == 64859:
            anchors[path[-1]] = 26.15
        elif i == 164230:
            anchors[path[-1]] = 13.53
        grade = .0849 if i in (58745, 59930) else GRADE
        allowances = lengths * grade * np.clip((run - 7) / 14, 0, 1)
        if i == 101404:
            # Po Lam Road South wraps around the hillside. Ease the slope
            # through the bend so the rigid rear axle stays over the surface.
            radius = np.linalg.norm(xy[path] - [8288, -2467], axis=1)
            allowances *= np.interp((radius[:-1] + radius[1:])/2, [5, 25], [.4, 1])
        for (u, v), allowance in zip(pairwise(path), allowances):
            links[u].append((v, float(allowance)))
            links[v].append((u, float(allowance)))

    if fit_levels:
        fit_levels(paths, xy, desired, anchors)

    # Find actual crossings (never a shared endpoint). Raising a lower road
    # later must raise its deck as well, including at stacked interchanges.
    ids = list(lines)
    geometry = [lines[i] for i in ids]
    crossings = []
    for a, b in zip(*sh.STRtree(geometry).query(geometry, predicate="crosses")):
        if a >= b:
            continue
        i, j = ids[a], ids[b]
        if level[i] == level[j]:
            if set((paths[i][0], paths[i][-1])) & {paths[j][0], paths[j][-1]}:
                continue
            raise ValueError(f"Unreviewed crossing between {i} and {j}")
        upper, lower = (i, j) if level[i] > level[j] else (j, i)
        for point in sh.get_parts(geometry[a].intersection(geometry[b])):
            p = point.coords[0]
            if any(math.dist(xy[v], p) < .01 for v in (paths[i][0], paths[i][-1]) if v in (paths[j][0], paths[j][-1])):
                continue
            # Span the bus and both shoulders, not just the centreline.
            top, base = (np.asarray(paths[k]) for k in (upper, lower))
            top = top[np.linalg.norm(xy[top]-p, axis=1) <= 8]
            base = base[np.linalg.norm(xy[base]-p, axis=1) <= 8]
            if not len(top) or not len(base):
                raise ValueError("Missing bridge samples")
            crossings.append((upper, lower, p, top, base))

    def propagate(values, queue):
        heapq.heapify(queue)
        while queue:
            value, u = heapq.heappop(queue)
            if value != values[u]:
                continue
            for v, cost in links[u]:
                if values[v] > value+cost+1e-7:
                    values[v] = value+cost
                    heapq.heappush(queue, (value+cost, v))

    def fit(target_y, neighbours):
        for v, value in anchors.items():
            target_y[v] = value
        # Cut through the hills first, then raise approaches from the constrained
        # points. Unlike independently fitting sections, a join has a single level.
        propagate(target_y, [(y, i) for i, y in enumerate(target_y)])
        h = -target_y
        h[over_water] = np.minimum(h[over_water], -2.4)
        for v, value in anchors.items():
            h[v] = -value
        propagate(h, [(y, i) for i, y in enumerate(h)])
        for _ in range(12):
            queue = []
            for upper, lower, at, top, base in crossings:
                target = h[base].min() - 6.25
                for v in top:
                    if h[v] > target + 1e-6:
                        h[v] = target
                        queue.append((target, v))
            for upper, lower in neighbours:
                target = h[lower] - 5.9
                if h[upper] > target + 1e-6:
                    h[upper] = target
                    queue.append((target, upper))
            if not queue:
                break
            propagate(h, queue)
        else:
            raise ValueError("Unsatisfiable clearance cycle")
        h = -h
        for v, value in anchors.items():
            if abs(h[v]-value) > .001:
                raise ValueError(f"Cannot join {xy[v]} at {value} m from {h[v]} m")
        # Bound the smoothed profile by the grade envelope and the pier clearances.
        pinned = np.zeros(len(h), dtype=bool)
        pinned[list(anchors)] = True
        for u, v in neighbours:
            pinned[u] = pinned[v] = True
        for _, _, _, top, base in crossings:
            pinned[top] = pinned[base] = True
        for v in links:
            if len(links[v]) != 2 or any(d == 0 for _, d in links[v]):
                pinned[v] = True
        free = np.flatnonzero(~pinned)
        a, b = np.array([[n for n, _ in links[v]] for v in free]).T
        da, db = np.array([[d for _, d in links[v]] for v in free]).T
        for _ in range(32):
            mean = (h[a]*db + h[b]*da) / (da+db)
            h[free] = np.clip(.3*h[free]+.7*mean, np.maximum(h[a]-da, h[b]-db), np.minimum(h[a]+da, h[b]+db))
        return h

    # Fit close parallel carriageways as well as centreline crossings.
    owner = np.empty(len(xy), dtype=int)
    tangent = np.empty_like(xy)
    original = fit(desired.copy(), [])
    for i, path in paths.items():
        owner[path] = i
        delta = np.gradient(xy[path], axis=0)
        tangent[path] = delta / np.linalg.norm(delta, axis=1)[:, None]
    main_links = [list(links[i]) for i in range(len(xy))]
    neighbours = []
    # First distinguish side-by-side carriageways from vertically stacked
    # roads. Keep merging ramps free to descend to their common endpoint.
    # The bus overhang crosses both surfaces at these shallow merges.
    # Keep neighbouring shoulders within a kerb height through the overlap.
    shared = set(connections.shared_shoulders)
    for u, v in cKDTree(xy).query_pairs(8.3, output_type="ndarray"):
        i, j = owner[u], owner[v]
        if i == j:
            continue
        shoulder = (min(i, j), max(i, j)) in shared
        gap = xy[v]-xy[u]
        along = max(abs(gap @ tangent[u]), abs(gap @ tangent[v]))
        if along > 4.2:
            continue
        if level[i] != level[j] and abs(original[u]-original[v]) >= 4.6:
            top, base = (u, v) if original[u] > original[v] else (v, u)
            neighbours.append((top, base))
        elif (np.linalg.norm(gap) < (7.15 if shoulder else 6.75) and u not in anchors and v not in anchors
              and (abs(original[u]-original[v]) < 3.0 or names[i] == names[j] == "TAI PO ROAD - SHA TIN HEIGHTS")):
            cost = (along+.13)*GRADE
            if shoulder:
                cost = min(.10, cost)
            links[u].append((v, cost))
            links[v].append((u, cost))

    # The flared edge of the Sha Lek Highway slip road overhangs the
    # outside lane of Sha Tin Wai Road, beyond their centreline crossing.
    if 62293 in paths:
        neighbours.append((paths[62293][47], paths[61431][8]))
    h = fit(desired, neighbours)
    # Ease the grades of the connecting ramps, leaving a vertical reserve at
    # all crossings. The vehicle pitches on a 9 m chord through wheel contact.
    floor = np.full(len(h), -np.inf)
    ceiling = -floor
    for u, v in neighbours:
        floor[u], ceiling[v] = h[u]-.12, h[v]+.12
    for _, _, _, top, base in crossings:
        floor[top], ceiling[base] = h[top]-.18, h[base]+.18
    free = np.array([i for i, incident in enumerate(main_links) if i not in anchors and len(incident) == 2
                     and all(d > 0 for _, d in incident)])
    a, b = np.array([[n for n, _ in main_links[v]] for v in free]).T
    da, db = np.array([[d for _, d in main_links[v]] for v in free]).T
    lateral = [(i, j, d) for i, edges in enumerate(main_links) for j, d in links[i][len(edges):]]
    side, mate, cost = (np.asarray(v) for v in zip(*lateral))
    for _ in range(64):
        target = (h[a] * db + h[b] * da) / (da + db)
        low = np.maximum(h[a] - da, h[b] - db)
        high = np.minimum(h[a] + da, h[b] + db)
        bottom, top = floor.copy(), ceiling.copy()
        np.maximum.at(bottom, side, h[mate] - cost)
        np.minimum.at(top, side, h[mate] + cost)
        h[free] = np.clip(h[free] * .6 + target * .4, np.maximum(bottom[free], low), np.minimum(top[free], high))
    vertices = np.round(np.column_stack((xy[:, 0], h, xy[:, 1])), 4)
    for i, path in paths.items():
        dx, dy, dz = np.diff(vertices[path], axis=0).T
        if (np.abs(dy) > np.hypot(dx, dz)*.085).any():
            raise ValueError(f"Excessive bus grade at {i}")
    spans = [[u, l, round(p[0], 3), round(p[1], 3)] for u, l, p, _, _ in crossings]
    # The retained Lion Rock approaches already have their own fitted profiles.
    # Include roads underneath those decks in GPS and the engine headroom check.
    index = sh.STRtree(geometry)
    for upper, deck in old.items():
        if upper not in connections.decks:
            continue
        for j in index.query(deck, predicate="crosses"):
            for point in sh.get_parts(deck.intersection(geometry[j])):
                if min(deck.boundary.distance(point), geometry[j].boundary.distance(point)) > .02:
                    spans.append([upper, ids[j], round(point.x, 3), round(point.y, 3)])
    return {i: vertices[path].tolist() for i, path in paths.items()}, bridge_ids, sorted(spans)


# Non-zero game levels in metres at the retained Tai Wai endpoints, measured
# after FitShaTinRoadProfiles. The engine check compares all 28 joins at runtime.
JOIN_HEIGHTS = {
    (56784, 0): 30.92605, (57205, 0): 26.0408, (58080, 0): .0768, (58084, 0): .1154,
    (58098, -1): 25.3229, (58552, 0): 34.3632, (58566, 0): .1517, (58566, -1): .2033,
    (59043, -1): .087, (59081, 0): 33.0373, (59506, -1): 30.7354, (64501, -1): 40.8233,
    (64858, 0): 26.1062, (164232, 0): 13.8051, (164234, 0): 13.5259,
}


def compile_roads(survey, land, grid, *, connections=None, approach_names=(), fit_levels=None):
    connections = connections or tai_wai_connections()
    lines = validate_network(survey, connections, approach_names)
    profiles_by_id, decks, crossings = profiles(survey, lines, land, grid, connections, fit_levels)
    roads = []
    for i, name, _, direction, level, _ in survey["roads"]:
        limits = limit_ranges(projected_events(lines[i], survey["postings"].get(str(i), [])))
        if direction not in (1, 3) or any(not limit for _, _, limit in limits):
            raise ValueError(f"Unreviewed direction or limit on {i}")
        width = 7.4 if direction == 1 else 6.8
        roads.append(dict(id=i, name=name or "ACCESS ROAD", one_way=direction == 3, width=width,
                          deck=i in decks, tunnel=level == -1, limits=limits, points=profiles_by_id[i]))
    verge_masks(roads, grid, land["metadata"]["bounds_m"][:2], connections)
    return roads, crossings


def verge_masks(roads, grid, origin, connections=None):
    """Two bits per segment. Keep curbs and parapets out of joining roads."""
    footway = 1.85  # metres, as in BuildDistrictVerges
    axes = [LineString([(x, z, y) for x, y, z in r["points"]]) for r in roads]
    widths = [r["width"]/2 for r in roads]
    old = connections.roads if connections else existing_roads()
    fitted = connections.heights if connections else JOIN_HEIGHTS
    # Retained alignments are 2D. Estimate their levels from the same ground
    # model as the engine and use fitted heights at known district joins.
    for road_id, line in old.items():
        xz = sh.get_coordinates(line)
        heights = sampled_ground(xz, grid, origin)
        for end in (0, -1):
            heights[end] = fitted.get((road_id, end), heights[end])
        axes.append(LineString(np.column_stack((xz, heights))))
    widths.extend([6]*len(old))
    index = sh.STRtree(axes)
    widths = np.asarray(widths)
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
    samples = np.concatenate(samples).reshape(-1, 2)
    points = sh.points(samples)
    own = np.repeat(owners, 2)
    probe, peer = index.query(points, predicate="dwithin", distance=9)
    keep = peer != own[probe]
    probe, peer = probe[keep], peer[keep]
    gap = sh.distance(points[probe], index.geometries[peer]) - widths[peer]
    # A road passing underneath a bridge must not cut holes in its rail.
    def level_at(axes, points):
        return sh.get_z(sh.line_interpolate_point(axes, sh.line_locate_point(axes, points)))

    height = level_at(index.geometries[own[probe]], points[probe])
    other = level_at(index.geometries[peer], points[probe])
    clear = np.ones(len(points), dtype=bool)
    # The retained terrain estimate can sit below a fitted uphill junction.
    # Only bridge decks may carry a barrier over a retained road.
    deck = np.array([r["deck"] for r in roads])
    above = (height > other + 5) & ((peer < len(roads)) | deck[own[probe]])
    clear[probe[(gap < 2.55) & ~above]] = False
    # Check the entire edge against all streets, including its own. Allow
    # one millimetre for rounding on the parallel edge of its own lane.
    ground = np.array([not r["deck"] and not r["tunnel"] for r in roads])[own]
    paths = sh.linestrings(np.concatenate(edges).reshape(-1, 2, 2))
    candidates = np.flatnonzero(ground & clear)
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


def polygon_parts(area, minimum):
    for p in sh.get_parts(sh.set_precision(sh.make_valid(area), .01)):
        if p.geom_type == "Polygon" and p.area >= minimum:
            yield p


def footprint(part):
    rings = [list(ring.coords)[:-1] for ring in (part.exterior, *part.interiors)]
    vertices = {p: index for index, p in enumerate(p for ring in rings for p in ring)}
    triangles = sh.get_parts(sh.constrained_delaunay_triangles(part))
    if not len(triangles) or abs(sh.area(triangles).sum()-part.area) > .01:
        raise ValueError("Invalid district footprint triangulation")
    return dict(rings=rings, roof=[vertices[p] for t in triangles for p in list(t.exterior.coords)[:3]])


def pavement(roads):
    return [LineString([(x, z) for x, y, z in r["points"]]).buffer(r["width"]/2+2.8, quad_segs=4) for r in roads]


def draped_faces(area):
    """Clip each patch to the same 32 m diagonals as ShaTinHeightAt at bake time."""
    x0, z0, x1, z1 = area.bounds
    x, z = np.mgrid[math.floor(x0/STEP):math.ceil(x1/STEP), math.floor(z0/STEP):math.ceil(z1/STEP)]
    origins = np.column_stack((x.ravel(), z.ravel()))[:, None, None, :]
    corners = np.array([[[0, 0], [1, 0], [0, 1]], [[1, 0], [1, 1], [0, 1]]])
    tiles = sh.polygons(((origins + corners) * STEP).reshape(-1, 3, 2))
    sh.prepare(area)
    pieces = sh.intersection(tiles[sh.intersects(area, tiles)], area, grid_size=.01)
    parts = sh.get_parts(pieces)
    faces = sh.constrained_delaunay_triangles(parts[sh.area(parts) > .01])
    return sh.get_coordinates(sh.orient_polygons(sh.get_parts(faces))).reshape(-1, 4, 2)[:, :3]


def public_spaces(land, obstacles, river, waterfront):
    """Trace CEDD courts and tracks, then lay out walks and informal planting."""
    surfaces, planting, clear = defaultdict(list), [], []
    patches = 0

    def add(name, region):
        for p in polygon_parts(region, .2):
            surfaces[name].append(draped_faces(p))

    def cut(poly):
        rows = obstacles.query(poly, predicate="intersects")
        return poly.difference(sh.union_all(obstacles.geometries.take(rows))) if len(rows) else poly

    def plant(line, spacing):
        for d in np.arange(0, line.length-4, spacing):
            planting.append(line.interpolate(d).coords[0])

    # Sports polygons can have holes, notably the three racing ovals.
    for ident, code, rings in land["sports"]:
        area = sh.make_valid(Polygon(rings[0], rings[1:]))
        for p in polygon_parts(cut(area), 80):
            kind = {21155: "turf", 22616: "chute", 22617: "sand", 22618: "training"}.get(ident, code)
            add(kind, p)
            clear.append(p)
            if code in ("RAT", "BAC", "TEC", "FOF"):
                inset = .55 if code == "RAT" else 1.15
                edge = p.buffer(-inset, quad_segs=2)
                add("line", edge.difference(edge.buffer(-(.65 if code == "RAT" else .18), quad_segs=2)))

    for ident, code, rings in land["sites"]:
        site = sh.make_valid(Polygon(rings[0], rings[1:]))
        for p in polygon_parts(cut(site), 80):
            patches += 1
            add("infield" if code == "RCO" else "grass", p)
            if code == "RCO":
                continue
            if p.area > 1800:
                walk = p.buffer(-4, quad_segs=2)
                add("walk", walk.difference(walk.buffer(-3, quad_segs=2)))
            plant(p.exterior, 15)
            if code == "PAR":
                # Cluster trees inside public parks as well as on their boundaries.
                x0, z0, x1, z1 = p.bounds
                for x in np.arange(x0+9, x1, 16):
                    for z in np.arange(z0+9, z1, 16):
                        at = Point(x+4*math.cos(z/11), z+5*math.sin(x/17))
                        if math.cos(x/33)+math.sin(z/24) > .1 and p.contains(at) and p.boundary.distance(at) > 9:
                            planting.append(at.coords[0])

    # Limit promenades to developed banks and shoreline.
    banks = river.buffer(8, quad_segs=3).difference(river.buffer(2, quad_segs=3)).intersection(waterfront)
    for p in polygon_parts(banks, 20):
        add("bank", cut(p).simplify(.18))
    for line in sh.get_parts(river.buffer(12, quad_segs=3).boundary.intersection(waterfront)):
        plant(line, 14)

    result = []
    for kind, batches in sorted(surfaces.items()):
        points = np.round(np.concatenate(batches).reshape(-1, 2), 2)
        vertices, triangles = np.unique(points, axis=0, return_inverse=True)
        result.append(dict(kind=kind, vertices=vertices.tolist(), triangles=triangles.ravel().tolist()))
    return result, planting, clear, patches


def bridge_piers(roads, masks):
    # Columns stay outside every other road envelope, including lower ramps.
    index = sh.STRtree(masks)
    columns = []
    for i, road in enumerate(roads):
        if not road["deck"]:
            continue
        axis = LineString([(x, z, y) for x, y, z in road["points"]])
        for d in np.arange(14, axis.length-8, 34):
            p = axis.interpolate(d)
            if any(j != i for j in index.query(p, predicate="intersects")):
                continue
            columns.append([round(p.x, 2), round(p.z, 2), round(p.y, 2)])
    return columns


def hillside_trees(boundary, land, grid):
    """Plant the northern foothills between the estates and the country parks."""
    # The game already grows its own woodland inside the designated parks.
    parks = [sh.make_valid(Polygon(p[0], p[1:])) for _, p in land["parks"]]
    hills = Polygon(boundary).difference(sh.union_all(parks))
    x0, z0, x1, _ = hills.bounds
    points = np.mgrid[x0:x1:22, z0:-9000:22].reshape(2, -1).T
    points += np.random.default_rng(84132).uniform(-9, 9, points.shape)
    height = sampled_ground(points, grid, land["metadata"]["bounds_m"][:2])
    x, z = points.T
    patches = np.cos(x / 68) + np.sin(z / 71) > .05
    sh.prepare(hills)
    return points[(height > 4) & (height < 180) & patches & sh.contains_xy(hills, x, z)]


def compile_scenery(roads, land, boundary, grid, *, retained_roads=None, buildings_source=None,
                    waterfront=None, planting=None):
    masks = pavement(roads)
    if retained_roads is None:
        retained_roads = existing_roads()
    masks += [line.buffer(8.5, quad_segs=4) for line in retained_roads.values()]
    river = district_water(land)
    piers = bridge_piers(roads, masks)
    masks.append(river)
    spatial = sh.STRtree(masks)

    def cut(area):
        ids = spatial.query(area, predicate="intersects")
        if not len(ids):
            return area
        return area.difference(sh.union_all(spatial.geometries.take(ids)))

    buildings, footprints = [], []
    raw = buildings_source if buildings_source is not None else source("building-source")["buildings"]
    for ident, _, _, base, top, rings in sorted(raw, key=lambda b: b[3]):
        poly = sh.make_valid(Polygon(rings[0], rings[1:]))
        for p in polygon_parts(cut(poly), 30):
            footprints.append(p)
            buildings.append(dict(id=ident, base=base, top=top, overhead=False, **footprint(p)))

    # The first survey contains the Tai Wai depot and Riverpark podiums.
    # Their upper blocks extend into this survey. Keep the original podiums.
    props, retained = (), ()
    if buildings_source is None:
        props, retained = zip(*estate.building_footprints(estate.source("building", estate.BUILDINGS)))
    foundations = sh.STRtree(retained)
    # Group towers with their podium even across a streaming cell edge.
    occupied = sh.STRtree(footprints)
    cells, locations = defaultdict(list), []
    for i, (poly, row) in enumerate(zip(footprints, buildings)):
        place = (math.floor(poly.centroid.x/256), math.floor(poly.centroid.y/256))
        for j in sorted(occupied.query(poly)):
            if (j < i and abs(buildings[j]["top"] - row["base"]) < .15
                    and poly.intersection(footprints[j]).area > .99 * poly.area):
                place, row["support"] = locations[j]
                break
        else:
            for j in foundations.query(poly):
                if (abs(props[j]["TopHeight"] - row["base"]) < .15
                        and poly.intersection(retained[j]).area > .99 * poly.area):
                    row["estate_support"] = props[j]["OBJECTID"]
                    break
        locations.append((place, len(cells[place])))
        cells[place].append(row)
    groups = []
    for key, items in sorted(cells.items()):
        points = np.array([p for b in items for r in b["rings"] for p in r])
        groups.append(dict(bounds=[*points.min(axis=0), *points.max(axis=0)], buildings=items))

    footprints.extend(retained)
    if waterfront is None:
        waterfront = sh.box(610, -15300, 7100, -8640)
    surfaces, candidates, courts, park_count = public_spaces(land, sh.STRtree(masks + footprints), river, waterfront)
    # Only plant on dry ground with space both above and below the crown.
    obstacles = sh.STRtree(masks + footprints + courts)
    for road in roads:
        if road["deck"] or road["tunnel"] or road["name"] == "ACCESS ROAD":
            continue
        line = LineString([(x, z) for x, y, z in road["points"]])
        for distance in np.arange(15, line.length-12, 21):
            x, z = line.interpolate(distance).coords[0]
            dx, dz = line.interpolate(distance+1).coords[0]
            for side in (-1, 1) if not road["one_way"] else (-1,):
                offset = side * (road["width"]/2+6.2)
                candidates.append((x-(dz-z)*offset, z+(dx-x)*offset))
    candidates.extend(hillside_trees(boundary, land, grid) if planting is None else planting)
    trees = []
    seen = set()
    for x, z in candidates:
        if 575 < x < 1750 and -8990 < z < -8140:
            continue  # retained estate planting
        cell = (round(x/7), round(z/7))
        if cell not in seen and not len(obstacles.query(Point(x, z), predicate="dwithin", distance=3)):
            seen.add(cell)
            trees.append([round(x, 2), round(z, 2)])
    return dict(cells=groups, surfaces=surfaces, parks=park_count, trees=trees, piers=piers)


def publish(network, scenery):
    # Stage on the same filesystem. Only the first replacement needs undoing
    # if the second atomic rename fails.
    with TemporaryDirectory(dir=DATA) as folder:
        staged = Path(folder)
        for target, body in (network, scenery):
            (staged / target.name).write_bytes(body)
        roads, scene = network[0], scenery[0]
        backup = staged / "previous"
        if roads.exists():
            copyfile(roads, backup)
        (staged / roads.name).replace(roads)
        try:
            (staged / scene.name).replace(scene)
        except OSError:
            if backup.exists():
                backup.replace(roads)
            else:
                roads.unlink()
            raise


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--td-dir", type=Path, help="Replay the six reviewed TD KMZ archives")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    survey, land = source("source"), source("landscape")
    if args.td_dir:
        verify_td(args.td_dir, survey)
    grid = terrain(land)
    roads, crossings = compile_roads(survey, land, grid)
    # The retained Lion Rock package stores paths in reverse native order.
    reversed_ids = {int(r["id"][3:]) for r in json.loads((DATA / "sha-tin-roads.json").read_bytes())["roads"]}
    drives = [[[-i if abs(i) in reversed_ids else i for i in arm] for arm in pair] for pair in survey["drives"]]
    network = dict(metadata=dict(version=1, inputs_sha256=SOURCES), roads=roads, crossings=crossings, drives=drives)
    scenery = compile_scenery(roads, land, survey["boundary"][0], grid)
    scenery.update(origin=land["metadata"]["bounds_m"][:2], step=STEP, columns=grid.shape[1], rows=grid.shape[0],
                   heights=grid.ravel().tolist())
    outputs = []
    for name, data in ((PREFIX, network), (PREFIX+"-scenery", scenery)):
        body = (json.dumps(data, ensure_ascii=False, separators=(",", ":"), allow_nan=False) + "\n").encode()
        target = DATA / (name + ".json")
        if args.check:
            if target.read_bytes() != body:
                raise ValueError(f"Stale district output: {target}")
        else:
            outputs.append((target, body))
    if not args.check:
        publish(*outputs)
    buildings = sum(len(cell["buildings"]) for cell in scenery["cells"])
    length = sum(LineString([(x, z) for x, y, z in r["points"]]).length for r in roads)
    print(f"ANTILA_SHA_TIN_DISTRICT_OK: {len(roads)} roads, {length/1000:.3f} km, {len(crossings)} crossings, "
          f"{buildings} building parts, {scenery['parks']} park parts, {len(scenery['trees'])} trees, {len(scenery['piers'])} piers")


if __name__ == "__main__":
    main()
