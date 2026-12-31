"""Natural ground and water of the districts on one 32 m grid, eased down to the retained flat city."""
import argparse
from functools import cache
from hashlib import sha256
from itertools import product
import json
import math

import numpy as np
from pyproj import Transformer
from scipy.interpolate import LinearNDInterpolator
from scipy.ndimage import label
from scipy.spatial import cKDTree
from scipy.spatial.distance import cdist
import shapely as sh
from shapely.geometry import LineString, Polygon, shape

from import_map import ROOT, local

DATA = ROOT / "Data"
STEP = 32
UNDER_CITY = -.16
WATERLINE = .025
NOTCH = (-3904, -11808)  # the map ends west and south of here: only Tai Po District reaches further west
RIM = 900  # the hills run out over this distance from the edge of the map
SEA_BED = .07  # under open water, where the game leaves the ground out
VERGE = 5  # metres beside a road that the game keeps below its surface
BEDDING = .14
WALL = 6  # tallest retaining wall below an embankment
CUTTING, BANK = 1.1, .65  # steepest slopes above and below a road
SHORE = (0, 20, 150), (0, 5, 135)  # tallest land by the distance from the water, in metres
SOURCES = {
    "district-elevation-source": "1ac8e5d3e51124c52d00cc60158fc80dfc1839a653fde7bf55ad1217cad6c2e0",
    "district-landscape-source": "bb0817269c64deb02a25a300d57810b6fb25f290e21bf176409374c43554206b",
}
ISLAND_SOURCES = {
    "hong-kong-island-landscape-source": "206768e9e07c6f353f6f1ce1340a53283b6d797a3d4222a4ca998798798112cf",
    "hong-kong-island-elevation-source": "116cd30bcdd341bb902d76d146ba2ed3aa6422e25f6cbc992ba0840f8b1b7f44",
}
# Roads that climb out of the flat city, with the share of the surveyed relief they can reach by each point.
# The hills beside them rise at the same rate, so that they need no canyons or viaducts.
CLIMB_REACH = 750  # metres from a climb where the hills are back to their usual share
CLIMBS = [
    # Tai Po Road over Piper's Hill
    [(-2130, -5860, 0), (-1972, -6019, .14), (-1846, -6224, .28), (-1688, -6416, .43), (-1510, -6577, .58), (-1397, -6800, .73),
     (-1310, -6990, .87), (-1240, -7070, 1)],
    # Cheung Pei Shan Road to the Shing Mun Tunnels
    [(-4124, -9432, 0), (-3900, -9590, .19), (-3666, -9638, .33), (-3420, -9560, .5), (-3219, -9333, .66), (-3050, -9210, .95)],
    # Clear Water Bay Road
    [(4950, -4325, 0), (5432, -4357, .24), (5670, -4382, .35), (5917, -4411, .46), (6157, -4356, .55), (6379, -4241, .62),
     (6800, -4350, .8), (7150, -4420, 1)],
    # Fei Ngo Shan Road
    [(5438, -4358, .24), (5630, -4508, .4), (5800, -4660, .53), (5870, -4841, .63), (5830, -4990, .72), (5760, -5173, .79),
     (5680, -5390, .86), (5570, -5550, .93), (5490, -5699, 1)],
    # Shatin Pass Road
    [(2237, -6121, 0), (2320, -6270, .22), (2440, -6400, .38), (2590, -6530, .53), (2740, -6630, .66), (2950, -6640, .75),
     (3203, -6640, .81), (3567, -6680, .9), (3735, -6740, 1)],
    # Jat's Incline
    [(4721, -4328, 0), (4730, -4554, .28), (4640, -4740, .47), (4540, -4950, .58), (4500, -5170, .66), (4520, -5527, .78),
     (4600, -5858, .86), (4600, -6414, .92), (4560, -6701, 1)],
    # Sau Mau Ping Road and Po Lam Road
    [(5837, -3233, 0), (5954, -3194, .14), (6044, -3077, .26), (6134, -2957, .38), (6226, -2844, .49), (6334, -2742, .58),
     (6438, -2634, .66), (6718, -2606, .75), (7003, -2671, .8), (7210, -2871, .93), (7350, -2891, 1)],
]


@cache
def island_frame():
    """Follow open water between the existing terrain, Victoria Harbour and Hong Kong Island, on grid lines."""
    return sh.union_all([sh.box(-6976, 320, 5760, 12032), sh.box(1952, -128, 5760, 640),
                         sh.box(5760, 1120, 9312, 12032), sh.box(9312, 4096, 10112, 12032)])


def read(name):
    return json.loads((DATA / (name+".json")).read_bytes())


def pinned(name, digests):
    body = (DATA / (name+".json")).read_bytes()
    if sha256(body).hexdigest() != digests[name]:
        raise ValueError(f"Review changes to {name} before rebaking the districts")
    return json.loads(body)


def checking(description):
    """Read the command line before the slow work. True compares the tables with the files instead of writing them."""
    parser = argparse.ArgumentParser(description=description)
    parser.add_argument("--check", action="store_true", help="Fail on a stale table instead of writing it")
    return parser.parse_args().check


def publish(tables, check):
    """Write finished tables, or compare them with the files."""
    for name, data in tables.items():
        body = (json.dumps(data, ensure_ascii=False, separators=(",", ":"), allow_nan=False) + "\n").encode()
        target = DATA / (name+".json")
        if not check:
            target.write_bytes(body)
        elif target.read_bytes() != body:
            raise ValueError(f"Stale district table: {target}")


def open_parts(road):
    """The stretches of a road in the open air. Only the covered part of a bore has a lining."""
    first, last = road.get("covered", (len(road["points"])-1,)*2)
    return [part for part in (road["points"][:first+1], road["points"][last:]) if len(part) > 1]


def feather(t):
    t = np.clip(t, 0, 1)
    return t*t*(3-2*t)


def polygons(rows):
    return sh.union_all([sh.make_valid(Polygon(rings[0], rings[1:])) for rings in rows])


@cache
def mainland():
    return pinned("district-landscape-source", SOURCES)


def surveyed(bounds):
    """The part of the grid with a survey of its own: neither the retained harbour, which ends at Lei Yue Mun, nor the notch."""
    x0, z0, x1, z1 = bounds
    return sh.box(*bounds).difference(sh.union_all([sh.box(x0, -5000, 5760, z1), sh.box(x0, NOTCH[1], NOTCH[0], z1)]))


@cache
def island():
    return pinned("hong-kong-island-landscape-source", ISLAND_SOURCES)


@cache
def island_extension():
    # The Central–Causeway Bay waterfront already has water and a seawall. Keep the harbour at its own level.
    return island_frame().difference(sh.box(-2400, -256, 2048, 1664))


@cache
def survey_frame():
    north = surveyed(mainland()["metadata"]["bounds_m"])
    return north.union(island_extension())


@cache
def landscape():
    return dict(metadata=dict(bounds_m=list(map(int, survey_frame().bounds))),
                **{k: mainland()[k]+island()[k] for k in ("reservoirs", "parks", "footbridges")})


@cache
def sea():
    """Open sea, bays and the Shing Mun River Channel."""
    return polygons(mainland()["water"]).union(polygons(island()["water"]).intersection(island_extension()))


@cache
def city_ground():
    """The retained flat ground, which the game draws at height zero."""
    harbour = read("cross-harbour-runtime")
    parts = [harbour[k] for k in ("island_land", "kowloon_east_land", "kowloon_west_land", "kwun_tong_town_land")]
    land = sh.union_all([sh.make_valid(shape(p)) for p in (*parts, read("kowloon-area-terrain")["land"])])
    sh.prepare(land)
    return land


@cache
def buildings():
    """The retained city's buildings, which have no cellars."""
    return sh.STRtree([Polygon(b["rings"][0]) for path in sorted(DATA.glob("*-layout.json"))
                       for b in json.loads(path.read_bytes())["buildings"]])


@cache
def lattice():
    x0, z0, x1, z1 = landscape()["metadata"]["bounds_m"]
    z, x = np.mgrid[z0:z1+1:STEP, x0:x1+1:STEP]
    return x.astype(float), z.astype(float)


def height_at(points, heights):
    """Interpolate along the same diagonals as the game."""
    x0, z0, *_ = landscape()["metadata"]["bounds_m"]
    grid = (np.asarray(points, dtype=float) - (x0, z0))/STEP
    column = np.clip(grid[:, 0].astype(int), 0, heights.shape[1]-2)
    row = np.clip(grid[:, 1].astype(int), 0, heights.shape[0]-2)
    u, v = np.clip(grid - np.column_stack((column, row)), 0, 1).T
    a, b = heights[row, column], heights[row, column+1]
    c, d = heights[row+1, column], heights[row+1, column+1]
    return np.where(u+v <= 1, a+(b-a)*u+(c-a)*v, d+(c-d)*(1-u)+(b-d)*(1-v))


def controls_for(name, sources):
    e, n, height = np.asarray(pinned(name, sources)["controls"]).T/10
    controls = np.column_stack(local(Transformer.from_crs(2326, 4326, always_xy=True).transform(e+830000, n+810000)))
    # A handful of spot heights are misprints, tens of metres away from every contour around them.
    distance, around = cKDTree(controls).query(controls, k=9)
    sound = np.abs(height - np.median(height[around[:, 1:]], axis=1)) < np.maximum(25, 1.6*distance[:, 1:].mean(axis=1))
    return controls[sound], height[sound], controls[~sound]


@cache
def survey():
    """Interpolate each side of the harbour separately, so a new survey never shifts an existing road."""
    x, z = lattice()
    controls, height, misprints = controls_for("district-elevation-source", SOURCES)
    ridge = read("sha-tin-terrain")
    retained = np.array(ridge["north_context"]["heights"] + ridge["heights"]).reshape(-1, ridge["columns"])
    column = int(ridge["origin"][0] - x[0, 0])//STEP
    row = int(ridge["origin"][1] - z[0, 0])//STEP - ridge["north_context"]["rows"]
    inside = np.s_[row:row+retained.shape[0], column:column+retained.shape[1]]
    edge = np.ones(retained.shape, dtype=bool)
    edge[1:-1, 1:-1] = False
    controls = np.vstack((controls, np.column_stack((x[inside][edge], z[inside][edge]))))
    height = np.concatenate((height, retained[edge]))
    result = LinearNDInterpolator(controls, height)(x, z)
    missing = ~np.isfinite(result)
    _, nearest = cKDTree(controls).query(np.column_stack((x[missing], z[missing])))
    result[missing] = height[nearest]
    # The first grid was drawn with those misprints.
    spoiled = sh.dwithin(sh.multipoints(misprints), sh.points(x[inside], z[inside]), 2*STEP)
    result[inside] = np.where(spoiled, result[inside], retained)
    south = sh.intersects_xy(island_extension(), x, z)
    controls, height, _ = controls_for("hong-kong-island-elevation-source", ISLAND_SOURCES)
    result[south] = LinearNDInterpolator(controls, height, fill_value=0)(x[south], z[south])
    if result.min() < -40 or result.max() > 1000:
        raise ValueError("Unexpected elevation in the district survey")
    return result


@cache
def streets():
    """Retained streets, larger buildings and parks from Shek Kip Mei to Sau Mau Ping, which stay on the flat."""
    area = sh.box(-2500, -7300, 6200, -1300)
    axes = [LineString([(x, z) for x, _, z in r["points"]]) for name in ("cross-harbour-runtime", "kowloon-area-roads")
            for r in read(name)["roads"]]
    parks = [Polygon(p["rings"][0]) for p in read("kowloon-area-public-spaces")["parks"]]
    parks += [Polygon(part[0]) for garden in read("east-kowloon-open-spaces")["gardens"] for part in garden["rings"]]
    axes, lots = (np.array([g for g in group if g.intersects(area)]) for group in (axes, [*buildings().geometries, *parks]))
    # Scattered huts and shrines on the hill are seated on it by the game.
    beside = sh.STRtree(axes).query(lots, predicate="dwithin", distance=40)[0]
    settled = np.union1d(beside, np.flatnonzero(sh.area(lots) > 400))
    return sh.STRtree(np.concatenate((axes, lots[settled])))


def relief_weight(x, z):
    """How much of the surveyed relief to keep. Zero meets the flat city."""
    points = sh.points(x, z)
    weight = feather((x-5910)/1430)
    # The Kowloon ridge rises behind the last streets.
    near = (x > -1900) & (x < 7400) & (z < -1300)
    _, street = streets().query_nearest(points[near], return_distance=True, all_matches=False)
    weight[near] = np.maximum(weight[near], feather((street-25)/420)*feather((-4650-z[near])/500))
    # West of Shek Kip Mei it rises from the edge of the flat ground, clear of the roads to Kwai Chung.
    west = x < -1300
    edge = sh.distance(points[west], city_ground())
    flat_edge = feather((-1300-x[west])/600)
    weight[west] += (feather(edge/260) - weight[west])*flat_edge

    # Beside a climb every stretch of it pulls the hills towards its own share, the nearest ones the most.
    climbs = [LineString(c) for c in CLIMBS]
    stops = np.vstack([sh.get_coordinates(sh.line_interpolate_point(line, np.arange(0, line.length+20, 20)), include_z=True) for line in climbs])
    beside = np.flatnonzero(sh.dwithin(points, sh.union_all(climbs), CLIMB_REACH-1))
    away = np.maximum(cdist(np.column_stack((x, z))[beside], stops[:, :2]), 1)
    pull = np.maximum(1/away - 1/CLIMB_REACH, 0)**4
    weight[beside] += ((pull@stops[:, 2])/pull.sum(axis=1) - weight[beside])*feather((CLIMB_REACH-away.min(axis=1))/500)

    weight[near] *= feather((street-15)/90)
    weight[west] *= 1 - flat_edge*(1-feather(edge/120))
    weight[(x < -250) & (z > -4992)] = 0  # West Kowloon and the harbour
    # Kwun Tong Road leaves the retained city for Lam Tin ahead of the hills. Its dry surroundings stay flat.
    flat = (x > 5670) & (x <= 5888) & (z > -2752) & (z <= -416)
    weight[flat] = np.maximum(weight[flat], 1e-6)
    weight[(x < NOTCH[0]) & (z > NOTCH[1])] = 0
    return weight


@cache
def weights():
    x, z = lattice()
    west, north, east, bottom = mainland()["metadata"]["bounds_m"]
    old = (x >= west) & (z <= bottom)
    weight = np.zeros_like(x)
    weight[old] = relief_weight(x[old], z[old])
    # Any active corner draws its whole cell. Keep the outside corners off so that the last
    # cell ends at the waterline cut, without a strip of dry land across Victoria Harbour.
    south = sh.contains_xy(island_extension(), x, z)
    # The last retained streets below Lugard Road stop well short of the old rectangular limit.
    # Let the Peak rise behind the real streets so that the ridge does not dip at the former boundary.
    roads = sh.STRtree([LineString([(x, z) for x, _, z in r["points"]]) for r in read("cross-harbour-runtime")["roads"]
                        if max(p[2] for p in r["points"]) > 350])
    _, distance = roads.query_nearest(sh.points(x[south], z[south]), return_distance=True, all_matches=False)
    weight[south] = np.maximum(1e-6, feather((distance-56)/530))
    # Leave out the knolls that the streets cut off from the hills.
    parts, _ = label(weight > 0, np.ones((3, 3)))
    weight[np.isin(parts, np.flatnonzero(np.bincount(parts.ravel()) < 400))] = 0
    return weight


@cache
def relief():
    """Surveyed hills eased down to the city and to the edge of the map. The scale matches the original Lion Rock terrain."""
    x, z = lattice()
    west, north, east, south = mainland()["metadata"]["bounds_m"]
    notch = np.hypot(np.maximum(0, x-NOTCH[0]), np.maximum(0, NOTCH[1]-z))
    rim = np.minimum.reduce((x-west, east-x, z-north, south-z, notch))
    rim[sh.intersects_xy(island_extension(), x, z)] = RIM
    # The hills start just below the city, and elsewhere at the level of the coast.
    city = sh.dwithin(city_ground(), sh.points(x, z), 2*STEP)
    base = np.where(city | (weights() == 0), UNDER_CITY, .04)
    return base + (np.maximum(.04, (survey()-8)*.8*feather(rim/RIM)) - base)*weights()


@cache
def reservoirs():
    """Each reservoir among the hills with its water level."""
    x, z = lattice()
    result = {}
    for ident, rings in landscape()["reservoirs"]:
        area = Polygon(rings[0], rings[1:])
        inside = sh.contains_xy(area, x, z)
        if weights()[inside].min(initial=1) > .2:
            result[ident] = area, round(float(np.percentile(relief()[inside], 25)), 2)
    return result


def bank(area, surface):
    """The highest land beside this water: a low strip along the shore, then a steep slope."""
    points = np.column_stack([v.ravel() for v in lattice()])
    away, _ = cKDTree(sh.get_coordinates(area.boundary.segmentize(8))).query(points, distance_upper_bound=SHORE[0][-1])
    rise = np.where(np.isfinite(away), np.interp(away, *SHORE), np.inf)
    return (surface + .04 + rise).reshape(relief().shape)


@cache
def natural():
    """Game heights before any road is cut into them."""
    x, z = lattice()
    height = np.minimum(relief(), bank(sea(), WATERLINE))
    for area, surface in reservoirs().values():
        height = np.minimum(height, bank(area, surface))
    for area, surface in reservoirs().values():
        rim = sh.dwithin(area, sh.points(x, z), 1.5*STEP)
        height[rim] = np.maximum(height[rim], surface+.04)
        height[sh.contains_xy(area, x, z)] = surface+.04
    height[sh.contains_xy(sea(), x, z)] = SEA_BED
    return height


def road_limits(roads):
    """The highest and the lowest ground that roads of (points, width, deck) allow at each vertex."""
    x0, z0, *_ = landscape()["metadata"]["bounds_m"]
    high, low = (np.full(natural().shape, side*np.inf) for side in (1, -1))
    for points, width, deck in roads:
        reach = width/2 + VERGE
        for x, y, z in points:
            beside = tuple(slice(*np.maximum(0, (math.floor((v-start-reach)/STEP), math.ceil((v-start+reach)/STEP)+1)))
                           for v, start in ((z, z0), (x, x0)))
            high[beside] = np.minimum(high[beside], y-BEDDING)
            if not deck:
                low[beside] = np.maximum(low[beside], y-WALL)
    # Let the slopes run out from the road, one cell at a time.
    padded = np.s_[1:-1, 1:-1]
    for _ in range(6):
        above, below = np.pad(high, 1, constant_values=np.inf), np.pad(low, 1, constant_values=-np.inf)
        for dz, dx in product((-1, 0, 1), repeat=2):
            run = STEP*np.hypot(dx, dz)
            high = np.minimum(high, np.roll(above, (dz, dx), (0, 1))[padded] + CUTTING*run)
            low = np.maximum(low, np.roll(below, (dz, dx), (0, 1))[padded] - BANK*run)
    return high, low


def water_level(points):
    """The water surface at each point, or NaN on land."""
    x, z = np.asarray(points, dtype=float).T
    level = np.where(sh.contains_xy(sea(), x, z), WATERLINE, np.nan)
    for area, surface in reservoirs().values():
        level[sh.contains_xy(area, x, z)] = surface
    return level
