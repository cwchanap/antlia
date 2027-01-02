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
from scipy.ndimage import binary_opening, label
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import dijkstra
from scipy.spatial import cKDTree
import shapely as sh
from shapely.geometry import LineString, Polygon, shape

from import_map import ROOT, local

DATA = ROOT / "Data"
STEP = 32
UNDER_CITY = -.16
WATERLINE = .025
NOTCH = (-3904, -11808)  # the first survey ends west and south of here
RIM = 900  # the hills run out over this distance from the edge of the map
HARBOUR = -2  # the water of the retained harbour, which the sea of the west runs into
SEA_BED = .07  # under open water, where the game leaves the ground out
VERGE = 5  # metres beside a road that the game keeps below its surface
BEDDING = .14
WALL = 6  # tallest retaining wall below an embankment
CUTTING, BANK = 1.1, .65  # steepest slopes above and below a road
SHORE = (0, 20, 150), (0, 5, 135)  # tallest land by the distance from the water, in metres
# The pinned extracts. A changed one stops every importer that reads it, and each table records those that it was made from.
DIGESTS = {
    "district-elevation-source": "1ac8e5d3e51124c52d00cc60158fc80dfc1839a653fde7bf55ad1217cad6c2e0",
    "district-landscape-source": "bb0817269c64deb02a25a300d57810b6fb25f290e21bf176409374c43554206b",
    "sha-tin-district-source": "60ff0562573d7098ec13a18497a8aff31fb2fdc9668718a3d25062145411b936",
    "sha-tin-district-building-source": "07993cc5418a9743f887629a9342e08fe11681852b2507de8d819b5e325f582d",
    "sha-tin-road-widths": "0ecf607467fc9e876bea7936d1084dfe0437edc14745c07ed5df313bac9d99a2",
    "sai-kung-source": "f1a8e9e321d38098bdbc61380993fe89012e9c49be8f73de9f80842752532998",
    "sai-kung-building-source": "87edefaa67fa2bfdcedb6784d7ed76aaed104dcd70f31d4509cba1c751b4c899",
    "tai-po-source": "db53f2b99b85f05b453a719149ae91ce79af2a0e53d57c8ea34320527ba509be",
    "tai-po-road-widths": "075a78f54d3c0ac8aed6797264b9cc566fd69c5b54df4e7b0b15ff13360ec4f7",
    "tai-po-survey-source": "64f294562cee72a91f59ea6d5fae655b76c5258b08a57c40f323709e66ea824f",
    "tai-po-building-source": "539e40fafe55a394421552d6d6ba68b0059aeff980da864be2fa439375debe65",
    "hong-kong-island-source": "eaa5be53f868c002b762f8db82b983af23efaee79f3900871323bb02622f38fe",
    "hong-kong-island-building-source": "db02e4723803ce71e1ef8396b5a90f1cfa7eda201864a69cf7e48f82e72c7c21",
    "hong-kong-island-elevation-source": "116cd30bcdd341bb902d76d146ba2ed3aa6422e25f6cbc992ba0840f8b1b7f44",
    "hong-kong-island-landscape-source": "206768e9e07c6f353f6f1ce1340a53283b6d797a3d4222a4ca998798798112cf",
    "kowloon-districts-source": "11d26ea115c8b3fcaa66d86edd67009c3164460db0a52f6d8a328c2d600925c0",
    "kowloon-districts-building-source": "a98543b91072350c9a66d1c6a3cc69c1d4c2ddbd1b194e4148242589e6adf09c",
    "kowloon-districts-landscape-source": "754d40bb2f021884b5e64ebb0b3c42392d923adea864149fb69fa6f38cdd51fe",
    "tsuen-wan-district-source": "deebb320148d3206bf49cbf28dfbc2e9968d1f0bee5a2a55d287cafea927903d",
    "tsuen-wan-district-building-source": "99f77815a9bd46cb55fcf0c5f8554f08a3a2fd25522138e62e3204405278afcd",
    "tsuen-wan-district-elevation-source": "3abdf0440daca40bfdeb262d13fd661f07ae48918d8f71b7886064f52cc0ee1f",
    "tsuen-wan-district-landscape-source": "c410a3b48c709089b4e608384b29dacec6971832e0b8ad6eadc925c2d9a25422",
    "tuen-mun-source": "9effe4baa0dc677c39b8a77fd3d7fe4bf01d33a4882dcf09fc5db910b9f8395a",
    "tuen-mun-building-source": "0f108bf82d58132d47161525dac247b816cefb0291f1fa0c83411e85c51b19cf",
    "tuen-mun-elevation-source": "709756f237f262a075a756c9f521f6025c69445b1d3d43eb12c522c5d91580c0",
    "tuen-mun-landscape-source": "dee70430e9f1162bda92bcfdf257658e360aa5d773d0088c67be07d557392f84",
}


def inputs(*names):
    """The extracts that an importer reads, with their hashes."""
    return {name: DIGESTS[name] for name in names}


SOURCES = inputs("district-elevation-source", "district-landscape-source", "tai-po-survey-source")
ISLAND_SOURCES = inputs("hong-kong-island-landscape-source", "hong-kong-island-elevation-source")
NORTH_WEST_SOURCES = inputs("tuen-mun-landscape-source", "tuen-mun-elevation-source")
# The roads shape the land of the west too: the hills rise beside the new ones, and stay as they are beside the finished ones.
WEST_SOURCES = inputs("tsuen-wan-district-landscape-source", "tsuen-wan-district-elevation-source", "tsuen-wan-district-source",
                      "sha-tin-district-source", "tai-po-source")
# Roads that climb out of the flat city, with the share of the surveyed relief they can reach by each point.
# The hills beside them rise at the same rate, so that they need no canyons or viaducts.
CLIMB_REACH = 750  # metres from a climb where the hills are back to their usual share
CLIMB, STEEP_CLIMB = .06, .12  # metres that a road of the west gains on each metre, a little less than the steepest grade
BESIDE = .3  # slope of the hill between two roads side by side
STEEP = frozenset({  # its village lanes on the hillside, too narrow and steep for buses
    "FU YUNG SHAN ROAD", "HILLTOP ROAD", "LO WAI LANE", "LO WAI ROAD", "SHEUNG KOK SHAN ROAD", "SHING MUN ROAD", "TAI MO SHAN ROAD",
    "TUNG LAM TERRACE", "TUNG WO STREET",
})
SHING_MUN = 1100143493  # the reservoir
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


@cache
def west_frame():
    """Tsuen Wan District, Tsing Yi and the hills around them, on grid lines, where the first terrain has its notch."""
    return sh.union_all([sh.box(-20288, -14592, -8000, 1024), sh.box(-8000, NOTCH[1], NOTCH[0], -3200)])


@cache
def north_west_frame():
    """Tuen Mun District with the sea and the islands before it, on grid lines, west and north of the first western survey."""
    return sh.union_all([sh.box(-29888, -18400, -15296, -14592), sh.box(-29888, -14592, west_frame().bounds[0], 1024)])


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
    """The landscape of the first terrain, whose sea runs up the rivers of Tai Po New Town."""
    land = pinned("district-landscape-source", SOURCES)
    return land | dict(water=land["water"] + pinned("tai-po-survey-source", SOURCES)["rivers"])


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
def west():
    return pinned("tsuen-wan-district-landscape-source", WEST_SOURCES)


@cache
def north_west():
    return pinned("tuen-mun-landscape-source", NORTH_WEST_SOURCES)


@cache
def west_extension():
    """The cells of the west that hold new land, or sea that is nearer to it than to the retained city."""
    x0, z0, x1, z1 = map(int, west_frame().bounds)
    z, x = np.mgrid[z0:z1:STEP, x0:x1:STEP] + STEP/2
    # Leave out the slivers along the coast of the city, and Stonecutters Island.
    dry = west_frame().difference(sh.union_all([polygons(west()["water"]), city_ground().buffer(1)]))
    land = sh.union_all([p for p in sh.get_parts(dry) if p.area > 1e6 or p.distance(city_ground()) > 800])
    new = np.zeros(x.shape, dtype=bool)
    inside = sh.contains_xy(west_frame(), x, z) & ~sh.contains_xy(city_ground(), x, z)
    points = np.column_stack((x[inside], z[inside]))
    shores = (cKDTree(sh.get_coordinates(g.boundary.segmentize(STEP/2))).query(points)[0] for g in (land, city_ground()))
    new[inside] = np.less(*shores) | sh.contains_xy(land, *points.T)
    new[inside] |= sh.dwithin(channel(), sh.points(points), STEP/2)
    return sh.coverage_union_all(sh.box(x-STEP/2, z-STEP/2, x+STEP/2, z+STEP/2)[binary_opening(new, np.ones((2, 2)))])


@cache
def west_tide():
    """The cells that draw the sea of the west. Along its quays the channel reaches into cells of the retained ground."""
    x0, z0, x1, z1 = map(int, west_frame().bounds)
    z, x = np.mgrid[z0:z1:STEP, x0:x1:STEP]
    cells = sh.box(x, z, x+STEP, z+STEP)
    return sh.union_all([west_extension(), *cells[sh.area(sh.intersection(channel(), cells)) > .5]])


@cache
def survey_frame():
    north = surveyed(mainland()["metadata"]["bounds_m"])
    return sh.union_all([north, island_extension(), west_extension(), north_west_frame()])


@cache
def map_frame():
    """The survey and the quays that its sea reaches. A bank along the edge of this is only where the data ends."""
    return survey_frame().union(west_tide())


@cache
def landscape():
    return dict(metadata=dict(bounds_m=list(map(int, survey_frame().bounds))),
                **{k: [row for part in (mainland(), island(), west(), north_west()) for row in part[k]] for k in ("reservoirs", "parks", "footbridges")})


@cache
def tides():
    """The open water of the districts by name, with its level."""
    south = polygons(island()["water"]).intersection(island_extension())
    western = polygons(west()["water"]).intersection(west_tide()).union(polygons(north_west()["water"]))
    return dict(TidalWater=(polygons(mainland()["water"]).union(south), WATERLINE), WesternWater=(western, HARBOUR))


@cache
def sea():
    """Open sea, bays and the rivers of Sha Tin, Tai Po and Tuen Mun."""
    # The two bodies lie far apart. A union would only start their rings at other points.
    return sh.multipolygons([part for area, _ in tides().values() for part in sh.get_parts(area)])


@cache
def retained_ground():
    harbour = read("cross-harbour-runtime")
    parts = [harbour[k] for k in ("island_land", "kowloon_east_land", "kowloon_west_land", "kwun_tong_town_land")]
    return sh.union_all([sh.make_valid(shape(p)) for p in (*parts, read("kowloon-area-terrain")["land"])])


@cache
def channel():
    """The Rambler Channel with the container basin. The retained ground runs across it, so the game cuts it open there."""
    return max(sh.get_parts(polygons(west()["water"]).intersection(retained_ground())), key=sh.area)


@cache
def city_ground():
    """The retained flat ground, which the game draws at height zero."""
    land = retained_ground().difference(channel())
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


def lattice_origin():
    """A corner of the grid that stays when the map grows: lattice points lie a whole number of steps from it."""
    return mainland()["metadata"]["bounds_m"][:2]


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


def controls_for(name, sources, key="controls"):
    e, n, height = np.asarray(pinned(name, sources)[key]).T/10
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
    first = sh.intersects_xy(surveyed(mainland()["metadata"]["bounds_m"]), x, z)
    for name, sources, inside in (
            ("hong-kong-island-elevation-source", ISLAND_SOURCES, sh.intersects_xy(island_extension(), x, z)),
            ("tuen-mun-elevation-source", NORTH_WEST_SOURCES, sh.intersects_xy(north_west_frame(), x, z)),
            ("tsuen-wan-district-elevation-source", WEST_SOURCES, sh.intersects_xy(west_frame(), x, z) & ~first)):
        controls, height, _ = controls_for(name, sources)
        result[inside] = LinearNDInterpolator(controls, height, fill_value=0)(x[inside], z[inside])
    if result.min() < -40 or result.max() > 1000:
        raise ValueError("Unexpected elevation in the district survey")
    return result


@cache
def retained_streets():
    return [LineString([(x, z, y) for x, y, z in r["points"]]) for name in ("cross-harbour-runtime", "kowloon-area-roads")
            for r in read(name)["roads"]]


def settled(area, extra=(), reach=math.inf):
    """Retained streets, and the larger buildings and parks within reach of them, which stay on the flat."""
    axes = [*map(sh.force_2d, retained_streets()), *extra]
    parks = [Polygon(p["rings"][0]) for p in read("kowloon-area-public-spaces")["parks"]]
    parks += [Polygon(part[0]) for garden in read("east-kowloon-open-spaces")["gardens"] for part in garden["rings"]]
    axes, lots = (np.array([g for g in group if g.intersects(area)]) for group in (axes, [*buildings().geometries, *parks]))
    # Scattered huts and shrines on the hill are seated on it by the game.
    _, away = sh.STRtree(axes).query_nearest(lots, return_distance=True, all_matches=False)
    return sh.STRtree(np.concatenate((axes, lots[(away <= 40) | (sh.area(lots) > 400) & (away <= reach)])))


@cache
def streets():
    """From Shek Kip Mei to Sau Mau Ping."""
    return settled(sh.box(-2500, -7300, 6200, -1300))


@cache
def west_streets():
    """From Kwai Chung to Tsing Lung Tau, with the flyovers that the town of Tsuen Wan lacked."""
    town = sh.box(-7000, -9700, -3800, -6900)
    decks = [LineString(r[5]) for r in pinned("tsuen-wan-district-source", WEST_SOURCES)["roads"] if r[4] > 0]
    return settled(sh.box(-14300, -11300, -3000, -6500), [line for line in decks if town.contains(line)], reach=150)


def away_from(area, x, z, reach):
    """The distance from each point to an area, as far as the reach."""
    near = np.isfinite(cKDTree(sh.get_coordinates(area.boundary.segmentize(8))).query(np.column_stack((x, z)), distance_upper_bound=reach+8)[0])
    result = np.where(sh.contains_xy(area, x, z), 0., reach)
    result[near] = np.minimum(reach, sh.distance(sh.points(x[near], z[near]), area))
    return result


def pull(points, weight, stops):
    """The weight beside a climb, where every stretch of it pulls the hills towards its own share, the nearest ones the most."""
    away, which = cKDTree(stops[:, :2]).query(points, k=min(len(stops), 256), distance_upper_bound=CLIMB_REACH)
    force = np.maximum(1/np.maximum(away, 1) - 1/CLIMB_REACH, 0)**4
    total = force.sum(axis=1)
    beside = total > 0
    share = (force*np.append(stops[:, 2], 0)[which]).sum(axis=1)[beside]/total[beside]
    weight = weight.copy()
    weight[beside] += (share - weight[beside])*feather((CLIMB_REACH-away[beside, 0])/500)
    return weight


def rise(area, points):
    """How far the land may rise above this water: a low strip along the shore, then a steep slope."""
    away, _ = cKDTree(sh.get_coordinates(area.boundary.segmentize(8))).query(points, distance_upper_bound=SHORE[0][-1])
    return np.where(np.isfinite(away), np.interp(away, *SHORE), np.inf)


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
    edge = away_from(city_ground(), x[west], z[west], 260)
    flat_edge = feather((-1300-x[west])/600)
    weight[west] += (feather(edge/260) - weight[west])*flat_edge

    climbs = [LineString(c) for c in CLIMBS]
    stops = np.vstack([sh.get_coordinates(sh.line_interpolate_point(line, np.arange(0, line.length+20, 20)), include_z=True) for line in climbs])
    beside = sh.dwithin(points, sh.union_all(climbs), CLIMB_REACH-1)
    weight[beside] = pull(np.column_stack((x, z))[beside], weight[beside], stops)

    weight[near] *= feather((street-15)/90)
    weight[west] *= 1 - flat_edge*(1-feather(edge/120))
    weight[(x < -250) & (z > -4992)] = 0  # West Kowloon and the harbour
    # Kwun Tong Road leaves the retained city for Lam Tin ahead of the hills. Its dry surroundings stay flat.
    flat = (x > 5670) & (x <= 5888) & (z > -2752) & (z <= -416)
    weight[flat] = np.maximum(weight[flat], 1e-6)
    weight[(x < NOTCH[0]) & (z > NOTCH[1])] = 0
    return weight


def west_ceiling(x, z, street):
    """The share of the surveyed relief that the flat ground nearby leaves to the land, whatever climbs past it."""
    share = feather((street-15)/90)
    # The retained harbour keeps its low shore, and Kwai Chung its flat ground.
    harbour = polygons(west()["water"]).difference(west_extension())
    kwai_chung = city_ground().intersection(sh.box(-7000, -10000, *NOTCH[:1], -3200)).difference(
        Polygon(pinned("tsuen-wan-district-source", WEST_SOURCES)["districts"]["TW"]))
    for area, start, run in ((harbour, 48, 150), (kwai_chung, 0, 150)):
        share *= feather((away_from(area, x, z, start+run)-start)/run)
    return share


def west_climbs(present):
    """Stops along the new roads of the west, each with the share of the surveyed relief that a road can have climbed by then.

    Every road starts as low as the flat streets, the shore and the finished hills beside it, given by their present share.
    """
    lines = [(LineString(r[5]), r[4], STEEP_CLIMB if r[1] in STEEP else CLIMB)
             for r in pinned("tsuen-wan-district-source", WEST_SOURCES)["roads"]]
    steps = [np.linspace(0, line.length, max(2, math.ceil(line.length/40)+1)) for line, *_ in lines]
    points = np.vstack([sh.get_coordinates(sh.line_interpolate_point(line, step)) for (line, *_), step in zip(lines, steps)])
    level, rate = (np.concatenate([np.full(len(step), row[k]) for row, step in zip(lines, steps)]) for k in (1, 2))
    after = np.delete(np.arange(len(points)), np.cumsum([len(step) for step in steps])-1)
    # Sections meet where their ends coincide.
    _, node = np.unique(np.round(points, 1), axis=0, return_inverse=True)
    target = np.maximum((height_at(points, survey())-8)*.8, 1)
    _, street = west_streets().query_nearest(sh.points(points), return_distance=True, all_matches=False)
    fresh = height_at(points, reshaped())
    limit = target*(height_at(points, present)*(1-fresh) + west_ceiling(*points.T, street)*fresh)
    limit = np.minimum(limit, rise(sea(), points))
    lowest = np.full(node.max()+1, np.inf)
    np.minimum.at(lowest, node[level == 0], limit[level == 0])
    near, street = sh.STRtree(retained_streets()).query(sh.points(points), predicate="dwithin", distance=3)
    lowest[node[near]] = [line.interpolate(line.project(sh.Point(points[i]))).z for i, line in zip(near, np.array(retained_streets())[street])]
    ground = np.flatnonzero(np.isfinite(lowest))
    # Roads side by side climb together.
    open_air = np.flatnonzero(level >= 0)
    beside = open_air[cKDTree(points[open_air]).query_pairs(40, output_type="ndarray")]
    links = np.vstack((np.column_stack((after, after+1)), beside))
    slope = np.concatenate((rate[after], np.full(len(beside), BESIDE)))
    pairs, which = np.unique(np.sort(node[links], axis=1), axis=0, return_inverse=True)
    cost = np.full(len(pairs), np.inf)
    np.minimum.at(cost, which, np.hypot(*(points[links[:, 1]]-points[links[:, 0]]).T)*slope)
    graph = coo_matrix((np.maximum(np.concatenate((cost, lowest[ground])), 1e-3),
                        np.hstack((pairs.T, (ground, np.full(len(ground), len(lowest)))))), (len(lowest)+1,)*2)
    climbed = dijkstra(graph.tocsr(), directed=False, indices=len(lowest))[node]
    used = (level >= 0) & (target > 1)
    return np.column_stack((points, np.clip(climbed/target, 0, 1)))[used]


def west_weight(x, z, present):
    """The same for Tsuen Wan District, where the hills rise behind the streets on the flat ground."""
    _, street = west_streets().query_nearest(sh.points(x, z), return_distance=True, all_matches=False)
    weight = np.maximum.reduce((height_at(np.column_stack((x, z)), present), feather((street-25)/420),
                                feather(away_from(city_ground(), x, z, 260)/260)))
    weight = pull(np.column_stack((x, z)), weight, west_climbs(present))
    return np.minimum(weight, west_ceiling(x, z, street))


@cache
def reshaped():
    """Where the first terrain ran out towards its notch, the west lets the hills rise. The roads and the reservoir there stay."""
    x, z = lattice()
    share = np.zeros_like(x)
    near = np.flatnonzero((x.ravel() < -2850) & (z.ravel() > -17000) & ((z.ravel() < -3200) | sh.intersects_xy(west_frame(), x, z).ravel()))
    points = np.column_stack((x.ravel(), z.ravel()))[near]
    corner = sh.box(-9000, -17000, -2000, -3200)
    roads = [line for name in ("sha-tin-district-source", "tai-po-source")
             for line in (LineString(r[5]) for r in pinned(name, WEST_SOURCES)["roads"]) if line.intersects(corner)]
    lake = next(Polygon(rings[0], rings[1:]) for ident, rings in mainland()["reservoirs"] if ident == SHING_MUN)
    kept = [*roads, lake, sh.box(NOTCH[0], -9300, -2400, -3200)]
    _, away = sh.STRtree(kept).query_nearest(sh.points(points), return_distance=True, all_matches=False)
    share.ravel()[near] = feather((np.minimum(away, -2700-points[:, 0])-150)/450)
    return share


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
    fresh = reshaped() > 0
    weight[fresh] += (west_weight(x[fresh], z[fresh], weight) - weight[fresh])*reshaped()[fresh]
    new = sh.contains_xy(west_extension(), x, z)
    weight[new] = np.maximum(1e-6, weight[new])
    # No street of the flat city reaches the north-west, which keeps its hills as surveyed.
    weight[sh.contains_xy(sh.union(west_frame(), north_west_frame()), x, z) & sh.intersects_xy(north_west_frame(), x, z)] = 1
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
    share = feather(np.minimum.reduce((x-west, east-x, z-north, south-z, notch))/RIM)
    share[sh.intersects_xy(island_extension(), x, z)] = 1
    # In the west and the north-west they run out at the edge of both surveys, as if the city there were part of them.
    left, top, _, bottom = west_frame().bounds
    whole = sh.union_all([sh.box(west, north, east, bottom), sh.box(left, top, east, bottom), north_west_frame()])
    edge = np.zeros_like(x)
    inside = reshaped() > 0
    edge[inside] = sh.distance(sh.points(x[inside], z[inside]), whole.boundary)*sh.intersects_xy(whole, x[inside], z[inside])
    share += (feather(edge/RIM) - share)*reshaped()
    beyond = sh.intersects_xy(north_west_frame(), x, z)
    share[beyond] = feather(sh.distance(sh.points(x[beyond], z[beyond]), whole.boundary)/RIM)
    # The hills start just below the city, and elsewhere at the level of the coast.
    city = sh.dwithin(city_ground(), sh.points(x, z), 2*STEP)
    base = np.where(city | (weights() == 0), UNDER_CITY, .04)
    return base + (np.maximum(.04, (survey()-8)*.8*share) - base)*weights()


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
    """The highest land beside this water."""
    return (surface + .04 + rise(area, np.column_stack([v.ravel() for v in lattice()]))).reshape(relief().shape)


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
    # Beside the quays of Kwai Chung it stays hidden below the ground of the city.
    quay = np.flatnonzero(sh.contains_xy(channel(), x, z))
    height.ravel()[quay[sh.dwithin(city_ground(), sh.points(x.ravel()[quay], z.ravel()[quay]), 2*STEP)]] = UNDER_CITY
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
    level = np.full(len(x), np.nan)
    for area, surface in (*tides().values(), *reservoirs().values()):
        level[sh.contains_xy(area, x, z)] = surface
    return level
