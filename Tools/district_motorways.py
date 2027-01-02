"""Surveyed heights for the motorways and flyovers of the districts on hilly ground."""
from collections import defaultdict

import numpy as np
from scipy.sparse import csr_matrix, diags
from scipy.sparse.csgraph import dijkstra
from scipy.sparse.linalg import splu
from scipy.spatial import cKDTree
import shapely as sh

import district_ground as ground

EVEN = 300  # metres over which the motorways even out the ground
KNOWN = 300  # metres along them from a surveyed spot, beyond which they follow the ground


def surveyed_spots(surveys, key):
    """The spots of every survey that a district lies in and that has such spots, each an extract and the hashes it is pinned with."""
    spots, height = zip(*(ground.controls_for(*survey, key)[:2] for survey in surveys if key in ground.pinned(*survey)))
    return np.vstack(spots), np.hstack(height)


def raise_flyovers(net, surveys):
    """Raise the flyovers to the surveyed height of their decks."""
    spots, height = surveyed_spots(surveys, "decks")
    above = .8*(height - np.maximum(8, ground.height_at(spots, ground.survey())))
    tree = cKDTree(spots)
    for i, path in net.paths.items():
        if net.level[i] < 1:
            continue
        near = np.unique(np.concatenate([np.array(k, dtype=int) for k in tree.query_ball_point(net.xy[path], 7)]))
        if len(near):
            along = sh.line_locate_point(net.lines[i], sh.points(spots[near]))
            order = np.argsort(along)
            net.desired[path] = np.maximum(net.desired[path], net.ground[path] + np.interp(net.station[i], along[order], above[near][order]))


def spot_heights(net, ids, surveys):
    """Surveyed heights on these roads by vertex, in metres of the game. A spot where another road passes may belong to that one."""
    lines = net.lines | {i: sh.force_2d(road.line) for group in (net.area.kept, net.area.beyond) for i, road in group.items()}
    names, index, found = list(lines), sh.STRtree(list(lines.values())), defaultdict(list)
    for key, raised in (("controls", False), ("decks", True)):
        spots, height = surveyed_spots(surveys, key)
        around = defaultdict(list)
        for k, line in index.query(sh.points(spots), predicate="dwithin", distance=9).T:
            around[k].append(names[line])
        for k, near in around.items():
            own = min((i for i in near if i in ids and (raised or net.level[i] == 0)), default=None,
                      key=lambda i: net.lines[i].distance(sh.Point(spots[k])))
            if own is None or net.lines[own].distance(sh.Point(spots[k])) > 4.5:
                continue
            ends = set(net.paths[own][[0, -1]])
            if all(i == own or i in net.paths and ends & set(net.paths[i][[0, -1]]) for i in near):
                found[net.at(own, *spots[k])].append(.8*(height[k]-8))
    return {v: np.median(heights) for v, heights in found.items()}


def even_out(net, motorways, surveys):
    """Let the motorways climb as evenly as the survey has them, no more than 7 m below the lowered hills and 25 m above."""
    ids = [i for i in net.paths if net.names[i] in motorways and net.level[i] >= 0]
    u, v, run = np.hstack([(net.paths[i][:-1], net.paths[i][1:], np.diff(net.station[i])) for i in ids])
    nodes, edge = np.unique(np.r_[u, v].astype(int), return_inverse=True)
    (u, v), count = np.split(edge, 2), len(nodes)
    spots = spot_heights(net, set(ids), surveys)
    known = np.searchsorted(nodes, list(spots))
    stiff = csr_matrix((np.r_[1/run, 1/run], (np.r_[u, v], np.r_[v, u])), shape=(count, count))
    bends = diags(np.ravel(stiff.sum(axis=0))) - stiff
    # Between the spots the survey runs straight. Far from any, the road follows the ground.
    fixed = np.zeros(count)
    fixed[known] = 1e4
    surveyed = np.zeros(count)
    surveyed[known] = list(spots.values())
    surveyed = splu((bends + diags(fixed+1e-9)).tocsc()).solve(fixed*surveyed)
    away = dijkstra(csr_matrix((np.r_[run, run], (np.r_[u, v], np.r_[v, u])), shape=(count, count)), indices=known, min_only=True)
    xy, floor = net.xy[nodes], net.ground[nodes]
    lowered = np.maximum(0, .8*np.maximum(0, ground.height_at(xy, ground.survey())-8) - floor)
    goal = np.maximum(net.desired[nodes], floor)
    goal += ground.feather((KNOWN-away)/150)*(np.maximum(surveyed-lowered, floor-7) - goal)
    low, high = goal-7, goal+25
    # The bridges keep the survey over the water, and each end its height where another street begins.
    bridged = np.isfinite(net.water[nodes]) & (away < KNOWN)
    goal[bridged] = surveyed[bridged]
    for k, n in enumerate(nodes):
        goal[k] = net.anchors.get(n, goal[k])
    joined = [n in net.anchors or any(net.names[i] not in motorways for i in net.junctions.get(n, ())) for n in nodes]
    firm = bridged | joined & (np.bincount(np.r_[u, v], minlength=count) == 1)
    low[firm] = high[firm] = goal[firm]
    pull = np.bincount(np.r_[u, v], np.r_[run, run]/2, count)/EVEN**2
    solve, excess, h = splu((bends + diags(pull+.02)).tocsc()).solve, 0, goal
    for _ in range(600):
        kept = np.clip(h+excess, low, high)
        excess = excess + h - kept
        h = solve(pull*goal + .02*(kept-excess))
    net.desired[nodes] = np.clip(h, low, high)
