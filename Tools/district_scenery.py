"""Lay out surveyed buildings, parks, planting and bridge piers around the finished district roads."""
from collections import defaultdict
from itertools import chain
import math

import numpy as np
import shapely as sh
from shapely.geometry import LineString, Point, Polygon

import district_ground as ground
from district_network import BORE, points_line

SPORT_KINDS = {21155: "turf", 22616: "chute", 22617: "sand", 22618: "training"}  # the racecourse ovals


def polygon_parts(area, minimum):
    for p in sh.get_parts(sh.set_precision(sh.make_valid(area), .01)):
        if p.geom_type == "Polygon" and p.area >= minimum:
            yield p


def pavement(line, width, tunnel, lined=None):
    """Plan outlines of a road and its footways, without the stretches that run in a bore."""
    points = sh.get_coordinates(line, include_z=True)
    # An open road deep in a cutting still has to stay clear.
    covered = tunnel & (ground.height_at(points[:, :2], ground.natural()) - points[:, 2] > BORE+.6)
    if lined:
        covered[:lined[0]] = covered[lined[1]+1:] = False
    if not covered.any():
        return [sh.force_2d(line).buffer(width/2+2.8, quad_segs=4)]
    return [LineString(points[k:k+2, :2]).buffer(width/2+2.8, quad_segs=4)
            for k in np.flatnonzero(~covered[:-1] | ~covered[1:])]


def shore_tiles(land):
    """The sea and the reservoirs in small pieces, so that each lookup touches few vertices."""
    # Tile each survey from its own origin so adding the island cannot recut an existing footprint.
    lakes = ground.reservoirs()
    water = sh.union_all([ground.polygons(land["water"]), *(lakes[i][0] for i, _ in land["reservoirs"] if i in lakes)])
    sh.prepare(water)
    x0, z0, x1, z1 = water.bounds
    boxes = [sh.box(x, z, x+256, z+256) for x in np.arange(x0, x1, 256) for z in np.arange(z0, z1, 256)]
    return [water.intersection(b) for b in boxes if water.intersects(b)]


class Obstacles:
    def __init__(self, outlines):
        self.index = sh.STRtree(outlines)

    def cut(self, area):
        rows = self.index.query(area, predicate="intersects")
        return area.difference(sh.union_all(self.index.geometries.take(rows))) if len(rows) else area

    def near(self, points, distance):
        return np.unique(self.index.query(points, predicate="dwithin", distance=distance)[0])


def footprint(part):
    rings = [list(ring.coords)[:-1] for ring in (part.exterior, *part.interiors)]
    vertices = {p: index for index, p in enumerate(p for ring in rings for p in ring)}
    triangles = sh.get_parts(sh.constrained_delaunay_triangles(part))
    if not len(triangles) or abs(sh.area(triangles).sum()-part.area) > .01:
        raise ValueError("Invalid district footprint triangulation")
    return dict(rings=rings, roof=[vertices[p] for t in triangles for p in list(t.exterior.coords)[:3]])


def building_cells(rows, obstacles, podiums):
    """Footprints clear of the roads, in 256 m blocks that keep each tower with its podium."""
    buildings, outlines = [], []
    for ident, _, base, top, rings in sorted(rows, key=lambda b: b[2]):
        for p in polygon_parts(obstacles.cut(sh.make_valid(Polygon(rings[0], rings[1:]))), 30):
            outlines.append(p)
            buildings.append(dict(id=ident, base=base, top=top, overhead=False, **footprint(p)))
    props, retained = zip(*podiums) if podiums else ((), ())
    foundations, occupied = sh.STRtree(retained), sh.STRtree(outlines)
    cells, locations = defaultdict(list), []
    for i, (poly, row) in enumerate(zip(outlines, buildings)):
        place = (math.floor(poly.centroid.x/256), math.floor(poly.centroid.y/256))
        for j in sorted(occupied.query(poly)):
            if (j < i and abs(buildings[j]["top"] - row["base"]) < .15
                    and poly.intersection(outlines[j]).area > .99 * poly.area):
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
    for _, items in sorted(cells.items()):
        points = np.array([p for b in items for r in b["rings"] for p in r])
        groups.append(dict(bounds=[*points.min(axis=0), *points.max(axis=0)], buildings=items))
    return groups, [*outlines, *retained]


def draped_faces(area):
    """Clip each patch to the same 32 m diagonals as ShaTinHeightAt at bake time."""
    step = ground.STEP
    x0, z0, x1, z1 = area.bounds
    x, z = np.mgrid[math.floor(x0/step):math.ceil(x1/step), math.floor(z0/step):math.ceil(z1/step)]
    origins = np.column_stack((x.ravel(), z.ravel()))[:, None, None, :]
    corners = np.array([[[0, 0], [1, 0], [0, 1]], [[1, 0], [1, 1], [0, 1]]])
    tiles = sh.polygons(((origins + corners) * step).reshape(-1, 3, 2))
    sh.prepare(area)
    pieces = sh.intersection(tiles[sh.intersects(area, tiles)], area, grid_size=.01)
    parts = sh.get_parts(pieces)
    faces = sh.constrained_delaunay_triangles(parts[sh.area(parts) > .01])
    return sh.get_coordinates(sh.orient_polygons(sh.get_parts(faces))).reshape(-1, 4, 2)[:, :3]


def public_spaces(sites, sports, obstacles, promenades):
    """Trace CEDD courts and tracks, then lay out walks and informal planting."""
    surfaces, planting, courts = defaultdict(list), [], []
    patches = 0

    def add(name, region):
        for p in polygon_parts(region, .2):
            surfaces[name].append(draped_faces(p))

    def plant(line, spacing):
        planting.extend(line.interpolate(d).coords[0] for d in np.arange(0, line.length-4, spacing))

    # Sports polygons can have holes, notably the three racing ovals.
    for ident, code, rings in sports:
        for p in polygon_parts(obstacles.cut(sh.make_valid(Polygon(rings[0], rings[1:]))), 80):
            add(SPORT_KINDS.get(ident, code), p)
            courts.append(p)
            if code in ("RAT", "BAC", "TEC", "FOF"):
                edge = p.buffer(-(.55 if code == "RAT" else 1.15), quad_segs=2)
                add("line", edge.difference(edge.buffer(-(.65 if code == "RAT" else .18), quad_segs=2)))

    for ident, code, rings in sites:
        site = sh.make_valid(Polygon(rings[0], rings[1:]))
        # Beach sites also include the swimming area and hillside facilities. Keep a strip
        # by the water, then cut out the sea, buildings and roads like any other site.
        if code == "BEA":
            site = site.intersection(site.intersection(ground.sea()).buffer(65))
        for p in polygon_parts(obstacles.cut(site), 80):
            patches += 1
            if code == "BEA":
                add("sand", p)
                courts.append(p)
                continue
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

    # Limit promenades to the built-up banks and shoreline.
    for built_up in promenades:
        shore = ground.sea().intersection(built_up.buffer(40))
        banks = shore.buffer(8, quad_segs=3).difference(shore.buffer(2, quad_segs=3)).intersection(built_up)
        for p in polygon_parts(banks, 20):
            add("bank", obstacles.cut(p).simplify(.18))
        for line in sh.get_parts(shore.buffer(12, quad_segs=3).boundary.intersection(built_up)):
            plant(line, 14)

    result = []
    for kind, batches in sorted(surfaces.items()):
        points = np.round(np.concatenate(batches).reshape(-1, 2), 2)
        vertices, triangles = np.unique(points, axis=0, return_inverse=True)
        result.append(dict(kind=kind, vertices=vertices.tolist(), triangles=triangles.ravel().tolist()))
    return result, planting, courts, patches


def roadside_trees(roads):
    for road in roads:
        if road["deck"] or road["tunnel"] or road["name"] == "ACCESS ROAD":
            continue
        line = points_line(road["points"])
        for distance in np.arange(15, line.length-12, 21):
            (x, z), (dx, dz) = (line.interpolate(d).coords[0][:2] for d in (distance, distance+1))
            for side in (-1, 1) if not road["one_way"] else (-1,):
                offset = side * (road["width"]/2+6.2)
                yield x-(dz-z)*offset, z+(dx-x)*offset


def hillside_trees(roads, seed):
    """Woodland on the slopes that can be seen from a road."""
    seen = sh.union_all([points_line(r["points"]).buffer(260, quad_segs=2) for r in roads if not r["tunnel"]])
    x0, z0, x1, z1 = seen.bounds
    points = np.mgrid[x0:x1:27, z0:z1:27].reshape(2, -1).T
    points += np.random.default_rng(seed).uniform(-11, 11, points.shape)
    x, z = points.T
    sh.prepare(seen)
    patches = (np.cos(x/63) + np.sin(z/54) > -.18) & sh.contains_xy(seen, x, z)
    return points[patches & (ground.height_at(points, ground.natural()) > 9)]


def bridge_piers(roads, outlines):
    """Columns under the decks, outside every other road envelope, including lower ramps."""
    owners = np.repeat(range(len(outlines)), [len(parts) for parts in outlines])
    index = sh.STRtree([p for parts in outlines for p in parts])
    columns = []
    for i, road in enumerate(roads):
        for axis in map(points_line, ground.open_parts(road)) if road["deck"] else ():
            for d in np.arange(14, axis.length-8, 34):
                p = axis.interpolate(d)
                if all(owners[j] == i for j in index.query(p, predicate="intersects")):
                    columns.append([round(p.x, 2), round(p.z, 2), round(p.y, 2)])
    return columns


def standing(*rows):
    """The outlines of the city's buildings and of other districts' building extracts, to keep planting clear of."""
    return [*ground.buildings().geometries, *(sh.make_valid(Polygon(rings[0], rings[1:])) for *_, rings in chain(*rows))]


def compile_scenery(roads, area, buildings, *, within, promenades, hillside, podiums=(), planted=None, land=None, occupied=()):
    """The scenery table of one district. `within` selects its courts and gardens, and `planted` has trees of its own.
    `land` replaces the shared courts, gardens and footbridges, and `occupied` outlines are kept clear of planting."""
    land = land or ground.mainland()
    outlines = [pavement(points_line(r["points"]), r["width"], r["tunnel"], r.get("covered")) for r in roads]
    reach = sh.box(*sh.total_bounds(sh.union_all([p for parts in outlines for p in parts]))).buffer(600)
    outlines += [pavement(road.line, road.width, road.level < 0) for road in area.around().values() if road.line.intersects(reach)]
    streets = [p for parts in outlines for p in parts]
    obstacles = Obstacles(streets + shore_tiles(land if "water" in land else ground.mainland()))
    cells, lots = building_cells(buildings, obstacles, podiums)
    sites, sports = ([row for row in land[k] if within(Polygon(row[2][0]).representative_point())] for k in ("sites", "sports"))
    lots = [*lots, *occupied]
    surfaces, planting, courts, parks = public_spaces(sites, sports, Obstacles([*obstacles.index.geometries, *lots]), promenades)

    # Only plant on dry ground with space both above and below the crown.
    walkways = [LineString([b["start"], b["end"]]).buffer(b["width"]/2) for b in land["footbridges"]]
    candidates = np.array([*planting, *roadside_trees(roads), *hillside])
    blocked = Obstacles([*obstacles.index.geometries, *lots, *courts, *walkways]).near(sh.points(candidates), 3)
    candidates = np.delete(candidates, blocked, axis=0)
    if planted is not None:
        candidates = candidates[~sh.contains_xy(planted, *candidates.T)]
    _, first = np.unique(np.round(candidates/7), axis=0, return_index=True)
    trees = np.round(candidates[np.sort(first)], 2).tolist()
    return dict(cells=cells, surfaces=surfaces, parks=parks, trees=trees, piers=bridge_piers(roads, outlines))
