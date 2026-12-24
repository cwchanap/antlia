"""Bake the terrain, water and country parks around the finished district roads, offline. Bake the roads first."""
from itertools import product
import math

import numpy as np
import shapely as sh

import district_ground as ground

NETWORKS = ("sha-tin-district", "tseung-kwan-o")
BLOCK = 40*ground.STEP  # largest piece of water, in whole cells
VERGE = 5  # metres beside a road that the game keeps below its surface
BEDDING = .14
WALL = 6  # tallest retaining wall below an embankment
CUTTING, BANK = 1.1, .65  # steepest slopes above and below a road


def road_limits():
    """The highest and the lowest ground that the roads allow at each vertex."""
    x0, z0, *_ = ground.landscape()["metadata"]["bounds_m"]
    high, low = (np.full(ground.natural().shape, side*np.inf) for side in (1, -1))
    # Retained streets only cap the hills beside them. Like a deck, they raise no embankment.
    retained = (dict(r, deck=True) for name in ("cross-harbour-runtime", "kowloon-area-roads") for r in ground.read(name)["roads"])
    baked = (r for name in NETWORKS for r in ground.read(name)["roads"])
    for road in (*baked, *retained):
        if road["tunnel"] and "covered" not in road:
            continue
        reach = road["width"]/2 + VERGE
        for x, y, z in (p for part in ground.open_parts(road) for p in part):
            beside = tuple(slice(*np.maximum(0, (math.floor((v-start-reach)/ground.STEP), math.ceil((v-start+reach)/ground.STEP)+1)))
                           for v, start in ((z, z0), (x, x0)))
            high[beside] = np.minimum(high[beside], y-BEDDING)
            if not road["deck"]:
                low[beside] = np.maximum(low[beside], y-WALL)
    # Let the slopes run out from the road, one cell at a time.
    padded = np.s_[1:-1, 1:-1]
    for _ in range(6):
        above, below = np.pad(high, 1, constant_values=np.inf), np.pad(low, 1, constant_values=-np.inf)
        for dz, dx in product((-1, 0, 1), repeat=2):
            run = ground.STEP*np.hypot(dx, dz)
            high = np.minimum(high, np.roll(above, (dz, dx), (0, 1))[padded] + CUTTING*run)
            low = np.maximum(low, np.roll(below, (dz, dx), (0, 1))[padded] - BANK*run)
    return high, low


def shape_ground():
    """Natural ground with cuttings and embankments, and the reservoirs among it.

    The flat city and the water stay as they are.
    """
    x, z = ground.lattice()
    natural = ground.natural()
    high, low = road_limits()
    fixed = (ground.weights() == 0) | sh.contains_xy(ground.sea(), x, z)
    height = np.where(fixed, natural, np.minimum(np.maximum(natural, low), high))
    reservoirs = {}
    for ident, (area, surface) in ground.reservoirs().items():
        # Where a road passes below the water, a dam along the terrain cells keeps the two apart.
        shore = surface + .04
        dry = high < shore
        cells = dry[:-1, :-1] | dry[:-1, 1:] | dry[1:, :-1] | dry[1:, 1:]
        west, north = x[:-1, :-1][cells], z[:-1, :-1][cells]
        area = area.difference(sh.union_all(sh.box(west, north, west+ground.STEP, north+ground.STEP)))
        height[sh.contains_xy(area, x, z)] = shore
        rim = sh.dwithin(area, sh.points(x, z), 1.5*ground.STEP) & ~dry
        height[rim] = np.maximum(height[rim], shore)
        reservoirs[ident] = area, surface
    return height, reservoirs


def water_pieces(area):
    """Cut water along the terrain cells into simple polygons, so that each cell only touches one of them."""
    x0, z0, *_ = ground.landscape()["metadata"]["bounds_m"]
    sh.prepare(area)
    pieces = []

    def split(x, z, width, height):
        parts = [p for p in sh.get_parts(area.intersection(sh.box(x, z, x+width, z+height), grid_size=.01)) if p.area > .5]
        if max(width, height) > ground.STEP and any(sh.get_num_interior_rings(p) for p in parts):
            # Cut through an island until it lies on the edge of both pieces.
            if width >= height:
                half = width//ground.STEP//2*ground.STEP
                split(x, z, half, height)
                split(x+half, z, width-half, height)
            else:
                half = height//ground.STEP//2*ground.STEP
                split(x, z, width, half)
                split(x, z+half, width, height-half)
            return
        pieces.extend([list(q) for q in p.exterior.coords[:-1]] for p in parts)

    west, north, east, south = area.bounds
    for x in np.arange(x0 + (west-x0)//BLOCK*BLOCK, east, BLOCK):
        for z in np.arange(z0 + (north-z0)//BLOCK*BLOCK, south, BLOCK):
            split(x, z, BLOCK, BLOCK)
    return pieces


def coast_lines():
    """Shorelines for the map, without the edges where the survey stops."""
    x0, z0, x1, z1 = ground.landscape()["metadata"]["bounds_m"]
    # No sea was surveyed where the retained harbour is (fetch_district_survey.landscape_extract).
    frame = sh.box(x0, z0, x1, z1).difference(sh.box(x0, -5000, 5760, z1)).exterior
    # Close the hairline slits in the survey, which would draw as coast across open water.
    sea = ground.sea().buffer(.1, join_style="mitre").buffer(-.1, join_style="mitre")
    lines = sh.get_parts(sh.line_merge(sea.boundary.difference(frame.buffer(.2))))
    return [np.round(sh.get_coordinates(line.simplify(2)), 1).tolist() for line in lines]


def main():
    check = ground.checking(__doc__)
    survey = ground.landscape()
    x0, z0, *_ = survey["metadata"]["bounds_m"]
    height, reservoirs = shape_ground()
    # Just outside the city the hills are still level with it. Keep that ground a step above the cells left out.
    grid = np.maximum(np.round(height*100).astype(int), np.where(ground.weights() > 0, -15, -16))
    metadata = dict(version=1, inputs_sha256=ground.SOURCES)
    water = [dict(name="TidalWater", reservoir=False, surface=ground.WATERLINE, pieces=water_pieces(ground.sea()))]
    water += [dict(name=f"Reservoir{ident}", reservoir=True, surface=surface, pieces=water_pieces(area))
              for ident, (area, surface) in reservoirs.items()]
    terrain = dict(metadata=metadata, origin=[x0, z0], step=ground.STEP, columns=grid.shape[1], rows=grid.shape[0],
                   heights=grid.ravel().tolist())
    landscape = dict(metadata=metadata, water=water, coast=coast_lines(), parks=[rings for _, rings in survey["parks"]],
                     footbridges=survey["footbridges"])
    ground.publish({"district-terrain": terrain, "district-landscape": landscape}, check)
    print(f"ANTILA_DISTRICT_TERRAIN_OK: {grid.shape[1]}x{grid.shape[0]} heights up to {grid.max()/100:.1f} m, "
          f"{sum(len(w['pieces']) for w in water)} pieces of water, {sum(len(c)-1 for c in landscape['coast'])} shoreline edges, "
          f"{len(landscape['parks'])} country park parts")


if __name__ == "__main__":
    main()
