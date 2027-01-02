"""How wide the game draws each surveyed road, from the widths that the government's map gives along it.

A road does not change its width by a little from one junction to the next, as the paving around bays and
corners would have it, and it leaves the carriageway beside it room.
"""
from collections import defaultdict

import numpy as np
from scipy.cluster.hierarchy import DisjointSet
from scipy.spatial import cKDTree
from shapely import force_2d
from shapely.geometry import LineString

from district_network import carriageway, endpoint_labels, section_samples

NARROWEST = 6  # metres, for a bus
USUAL = 2  # metres. A stretch that differs by no more from the whole road has the road's usual width
OVERLAP = .9  # metres that two carriageways may share, so that the lines along their edges touch
MERGED = .7  # share of its width that a road keeps at least. Closer carriageways are one surface, at a fork
LOOSE = .1  # share of a stretch that may be closer to another carriageway, as at its junctions


def road_widths(survey, measured, around, skip=()):
    """The width of each surface road of a survey that was measured, or that goes on from one that was. The roads around it keep theirs."""
    roads = {r[0]: r for r in survey["roads"] if r[4] >= 0 and r[0] not in skip}
    lines = [(r[0], r[5]) for r in survey["roads"]] + [(f"around {i}", [p[:2] for p in road.line.coords]) for i, road in around.items()]
    arms = defaultdict(list)
    for end, node in endpoint_labels([(i, k) for i, _ in lines for k in (0, -1)], [line[k] for _, line in lines for k in (0, -1)]).items():
        arms[node].append(end)
    # Sections that only go on from each other are one stretch of road.
    joined = DisjointSet(roads)
    for (a, at), (b, there) in (pair for pair in arms.values() if len(pair) == 2):
        if a in roads and b in roads and roads[a][3] == roads[b][3] and (roads[a][3] == 1 or at != there):
            joined.merge(a, b)
    stretches = [sorted(stretch) for stretch in joined.subsets()]

    def kind(i):
        return roads[i][1], roads[i][3]

    found = {i: [w for w in measured.get(i, ()) if w] for i in roads}
    whole = defaultdict(list)
    for i in roads:
        whole[kind(i)] += found[i]
    widths = {}
    for stretch in stretches:
        values = [w for i in stretch for w in found[i]]
        # Not on a forecourt, most of which is wider than any road.
        if values and 2*len(values) >= sum(len(measured.get(i, ())) for i in stretch):
            width, name = np.median(values), kind(max(stretch, key=lambda i: len(found[i])))
            usual = np.median(whole[name]) if name[0] else width
            widths |= dict.fromkeys(stretch, usual if abs(usual-width) <= USUAL else width)
    # What is too short to measure is as wide as the road at its ends.
    short = [stretch for stretch in stretches if stretch[0] not in widths]
    while beside := {i: max(near) for stretch in short if stretch[0] not in widths and (
            near := [widths[b] for a in stretch for end in arms.values() if any(i == a for i, _ in end) for b, _ in end
                     if b in widths and roads[a][1] and kind(a) == kind(b)]) for i in stretch}:
        widths |= beside
    room = shares_of_room(roads, widths, stretches, around)
    return {i: round(float(max(NARROWEST, width*room[i])), 1) for i, width in widths.items()}


def shares_of_room(roads, widths, stretches, around):
    """The share of its width that each stretch can have beside the other carriageways on its level."""
    rows = [(i, LineString(r[5]), widths.get(i, carriageway(r[3])), r[4]) for i, r in roads.items()]
    rows += [(None, force_2d(road.line), road.width, road.level) for road in around.values()]
    samples = [section_samples(line) for _, line, _, _ in rows]
    own = np.repeat(np.arange(len(rows)), [len(p) for p in samples])
    xy, ahead = np.concatenate(samples), np.concatenate([np.gradient(p, axis=0) for p in samples])
    ahead /= np.linalg.norm(ahead, axis=1)[:, None]
    half, level = np.array([width/2 for _, _, width, _ in rows])[own], np.array([level for *_, level in rows])[own]
    fixed = np.array([i is None for i, *_ in rows])[own]
    pairs = cKDTree(xy).query_pairs(2*half.max(), output_type="ndarray")
    tight = np.ones(len(xy))
    for u, v in (pairs.T, pairs.T[::-1]):
        gap = xy[v]-xy[u]
        along = np.maximum(abs((gap*ahead[u]).sum(axis=1)), abs((gap*ahead[v]).sum(axis=1)))
        beside = (own[u] != own[v]) & (level[u] == level[v]) & (along < 2.2) & (abs((ahead[u]*ahead[v]).sum(axis=1)) > .94) & ~fixed[u]
        u, v = u[beside], v[beside]
        apart = np.sqrt(np.maximum(0, (gap[beside]**2).sum(axis=1)-along[beside]**2)) + OVERLAP
        # Both make room, or a new road beside one that the game has already.
        share = np.where(fixed[v], (apart-half[v])/half[u], apart/(half[u]+half[v]))
        np.minimum.at(tight, u, np.where(share < MERGED, 1, share))
    vertices = {i: np.flatnonzero(own == k) for k, (i, *_) in enumerate(rows) if i is not None}
    return {i: share for stretch in stretches
            for share in [np.quantile(tight[np.concatenate([vertices[i] for i in stretch])], LOOSE)] for i in stretch}
