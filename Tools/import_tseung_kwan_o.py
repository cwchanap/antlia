"""Bake the Tseung Kwan O and Hang Hau network from its offline government extracts."""
import argparse
from hashlib import sha256
import json
from pathlib import Path

import numpy as np
from pyproj import Transformer
from scipy.interpolate import LinearNDInterpolator
from scipy.spatial import cKDTree
import shapely as sh
from shapely.geometry import LineString

from import_map import local
import import_sha_tin_district as district

DATA = district.DATA
PREFIX = "tseung-kwan-o"
APPROACHES = ("SAU MAU PING ROAD", "PO LAM ROAD")
SOURCES = {
    "source": "9469e6a1612f168e3b8f165b7669b045a68766fd75561f489f1b3763c60cb732",
    "landscape": "b3e895e611d522a2c95cfd4eb4e4a23385a4d1dbb401aa5602de96d0378148bd",
    "elevation-source": "a7c117a8ad913834b69eee475cb17c582f99596e21e4455384a1c80f6c1f4a48",
    "building-source": "882add077740a139c82e2bffb459aa6bff0f4eefbc9397cb9301e82d7a7a88d0",
}


def source(kind):
    body = (DATA / f"{PREFIX}-{kind}.json").read_bytes()
    if sha256(body).hexdigest() != SOURCES[kind]:
        raise ValueError(f"Review changes to the {kind} extract before rebaking Tseung Kwan O")
    return json.loads(body)


def connections():
    # The new road meets the retained network at one junction. The clockwise
    # return uses existing Shun Lee and Shun On roads in their native direction.
    link = {100164, 100158, 100160, 99998, 99996, 99997, 99992, 100321, 100177, 100178,
            100161, 269426, 100175, 100176, 100162, 100173, 100174, 100163, 100166}
    old = {}
    directions = json.loads((DATA / "drive-directions.json").read_bytes())["directions"]
    for row in json.loads((DATA / "kowloon-area-roads.json").read_bytes())["roads"]:
        i = int(row["id"][3:])
        if i in link:
            if directions[row["id"]] not in (-1, 0) or any(y for _, y, _ in row["points"]):
                raise ValueError("Review retained Sau Mau Ping approaches")
            old[i] = LineString([(x, z) for x, y, z in row["points"]])
    if link != old.keys():
        raise ValueError("Missing Shun On Road connection")
    two_way = {i for i in link if directions[f"TD_{i}"] == 0}
    # Merge both shoulders at the Ying Yip, Pung Loi and estate-road forks.
    shoulders = ((100943, 100944), (101038, 101039), (100704, 109461), (296806, 296808))
    return district.Connections(old, two_way, link, {}, 100158, 1, shared_shoulders=shoulders)


def terrain(land):
    samples = np.asarray(source("elevation-source")["controls"])
    e, n, h = samples[:, :3].T / 100
    x, z = local(Transformer.from_crs(2326, 4326, always_xy=True).transform(e+830000, n+820000))
    west, north, east, south = land["metadata"]["bounds_m"]
    zz, xx = np.mgrid[north:south+1:district.STEP, west:east+1:district.STEP]
    controls = np.column_stack((x, z))
    grid = LinearNDInterpolator(controls, h)(xx, zz)
    missing = ~np.isfinite(grid)
    if missing.any():
        _, nearest = cKDTree(controls).query(np.column_stack((xx[missing], zz[missing])))
        grid[missing] = h[nearest]
    # The Kowloon approach begins at the retained flat city. Ease its relief
    # over the hillside instead of meeting the old streets with a cliff.
    blend = np.clip((xx-5910)/1430, 0, 1)
    grid = 8 + (grid - 8) * blend**2 * (3 - 2*blend)
    return np.round(grid, 2)


def fit_levels(paths, xy, heights, anchors):
    # The level-zero centreline of the Cross Bay Link is above open water.
    # Fit both carriageways to one crown, descending to the Wan O Road junction.
    for i in (278114, 278115, 278128, 278103, 278088):
        p = paths[i]
        x = xy[p, 0]
        heights[p] = np.maximum(heights[p], np.interp(x, [8500, 8870, 9220, 9460, 9960], [6, 12, 20, 20, .35]))
    # Keep the split covered sections below Tong Yin Street. Leave the portals
    # at local street level and enough distance to crest the western approach.
    for i in (278084, 278107, 278109):
        p = paths[i]
        heights[p] = np.interp(xy[p, 1], [-855, -810, -620, -472], [-5.6, -6.4, -6.4, .35])
    # Northbound Wan Po Road and its slip lane share pavement for the
    # last part of the climb. Fit both ribbons to a single inclined plane
    # through the merge so the edge of the slip lane cannot catch a wheel.
    for i in (149357, 149363):
        path = paths[i]
        distance = (xy[path] - xy[path[-1]]) @ np.array([.36, .93295])
        for node, d in zip(path, distance):
            if 50 < d < 88:
                anchors[node] = 3.35 + (79 - d)*.076
    anchors[paths[100165][-1]] = 0


def hillside_trees(grid, bounds):
    west, north, east, south = bounds
    points = np.mgrid[west+190:east-12:27, north+15:south-12:27].reshape(2, -1).T.astype(float)
    points += np.random.default_rng(101838).uniform(-11, 11, points.shape)
    x, z = points.T
    heights = district.sampled_ground(points, grid, bounds[:2])
    return points[(heights > 9) & (np.cos(x/63)+np.sin(z/54) > -.18)]


def clear_footbridges(scenery, bridges):
    # Keep the tree crowns off the elevated walkways between shopping centres.
    clearance = sh.union_all([LineString([b["start"], b["end"]]).buffer(b["width"]/2 + 3)
                              for b in bridges])
    trees = np.asarray(scenery["trees"])
    scenery["trees"] = trees[~sh.contains_xy(clearance, *trees.T)].tolist()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--td-dir", type=Path, help="Replay the TD access, turn and speed archives")
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()
    survey, land, old = source("source"), source("landscape"), connections()
    if args.td_dir:
        district.verify_td(args.td_dir, survey, retained=old.roads)
    grid = terrain(land)
    roads, crossings = district.compile_roads(survey, land, grid, connections=old,
        approach_names=APPROACHES, fit_levels=fit_levels)
    drives = [[[-i if abs(i) in old.reversed else i for i in arm] for arm in pair] for pair in survey["drives"]]
    network = dict(metadata=dict(version=1, inputs_sha256=SOURCES), roads=roads, crossings=crossings, drives=drives)
    bounds = land["metadata"]["bounds_m"]
    scenery = district.compile_scenery(roads, land, survey["boundary"][0], grid,
        retained_roads=old.roads, buildings_source=source("building-source")["buildings"],
        waterfront=sh.box(8150, -1640, 10200, 610), planting=hillside_trees(grid, bounds))
    clear_footbridges(scenery, land["footbridges"])
    # The tied arch carries the 200 m main span. Its end supports and
    # hangers replace the regular approach columns in the navigation channel.
    scenery["piers"] = [p for p in scenery["piers"] if not (9210 < p[0] < 9420 and p[2] > 0)]
    scenery.update(origin=bounds[:2], step=district.STEP, columns=grid.shape[1], rows=grid.shape[0],
                   heights=grid.ravel().tolist())
    outputs = []
    for name, data in ((PREFIX, network), (PREFIX+"-scenery", scenery)):
        body = (json.dumps(data, ensure_ascii=False, separators=(",", ":"), allow_nan=False) + "\n").encode()
        target = DATA / (name + ".json")
        if args.check:
            if target.read_bytes() != body:
                raise ValueError(f"Stale Tseung Kwan O output: {target}")
        else:
            outputs.append((target, body))
    if not args.check:
        district.publish(*outputs)
    buildings = sum(len(cell["buildings"]) for cell in scenery["cells"])
    length = sum(LineString([(x, z) for x, y, z in r["points"]]).length for r in roads)
    print(f"ANTILA_TSEUNG_KWAN_O_OK: {len(roads)} roads, {length/1000:.3f} km, {len(crossings)} crossings, "
          f"{buildings} building parts, {scenery['parks']} park parts, {len(scenery['trees'])} trees, {len(scenery['piers'])} piers")


if __name__ == "__main__":
    main()
