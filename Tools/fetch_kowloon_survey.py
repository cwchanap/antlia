"""Refresh the pinned government extracts that complete Yau Tsim Mong, Kowloon City and Sham Shui Po.

The only tool for these districts that needs the network. Each extract holds what the game
does not already have: road sections, building parts and recreation grounds. Pass the folder
with the six TD route archives, and a cache folder to resume an interrupted download.
fetch_tsuen_wan_survey.py does the same for Tsuen Wan with these functions.
"""
import argparse
from collections import defaultdict
from dataclasses import dataclass
from hashlib import file_digest
import json
from pathlib import Path
import re

import numpy as np
import shapely as sh
from shapely.geometry import LineString, Polygon, shape

from fetch_district_survey import (ARCHIVES, BASEMAP, BUILDINGS, CENTRELINES, DATA, DISTRICTS, PROJECT, SITES, SPORTS, TERMS,
                                   UNNAMED, access_record, archive_rows, game_xz, layer, polygon, polygon_rings, write)
from import_map import local

NATHAN_WIDE = {"CANTON ROAD", "CHATHAM ROAD SOUTH", "KOWLOON PARK DRIVE", "AUSTIN ROAD", "AUSTIN ROAD WEST",
               "JORDAN ROAD", "SALISBURY ROAD", "SCIENCE MUSEUM ROAD", "MODY ROAD"}  # widths as in RoadMap
COVERED = .85  # share of a section that must lie beside a game road of its level to count as present
BESIDE = 6  # metres


@dataclass(frozen=True)
class Region:
    """Whole districts to complete, and what joins them to the rest of the game."""
    codes: frozenset  # district codes of the Home Affairs Department. Kowloon City is KLC; KC is Kwai Tsing
    title: str
    links: dict  # reviewed sections outside the districts that lead on
    omitted: frozenset  # reviewed sections to leave out
    packages: tuple  # baked districts that the game already has
    margin: int = 500  # metres around the districts to search for roads
    scenery: int = 0  # metres beside the links whose buildings come along


KOWLOON = Region(
    frozenset({"YTM", "KLC", "SSP"}), "the three districts",
    {"Western Harbour Crossing to Connaught Road Central": {2485, 2192, 2152, 321, 176, 4232, 813, 5483, 3091,
                                                            3345, 2932, 5111, 5240, 595},
     "Kwai Chung Road and Castle Peak Road": {8468, 8723, 7760, 8648},
     "Prince Edward Road East and Chuk Yuen Road": {103660, 107904}},
    # Trunk Road T2 and the Shing Fung Road underpass end nowhere in TD's data.
    frozenset({295751, 295752, 266643, 266644}), ("sha-tin-district", "sai-kung"))


def read(name):
    return json.loads((DATA / name).read_bytes())


def number(ident):
    return int(str(ident).rpartition("_")[2])


def game_roads(packages):
    """(route id or None, level, width, [x, y, z] points) of every road the game has."""
    source = {f["properties"]["source_id"]: int(f["properties"]["ROUTE_ID"]) for f in read("cross-harbour-source.geojson")["features"]}
    harbour, area = read("cross-harbour-runtime.json")["roads"], read("kowloon-area-roads.json")
    rows = {r["id"]: r for r in (*harbour, *area["roads"], *area["reprofiled_roads"])}
    for r in rows.values():
        ident = number(r["id"]) if r["id"].startswith("TD_") else source.get(r["id"])
        yield ident, -1 if r["tunnel"] else r["source_level"], r["width"], r["points"]
    for r in read("sha-tin-road-profiles.json")["roads"]:
        yield r["id"], r["level"], r["width"], r["points"]
    for name in packages:
        extract = "tsuen-wan-district" if name == "tsuen-wan-town" else name  # two packages from one extract
        levels = {r[0]: r[4] for r in read(extract+"-source.json")["roads"]}
        for r in read(name+".json")["roads"]:
            if r["id"] in levels:  # not a corner that TD does not have
                yield r["id"], levels[r["id"]], r["width"], r["points"]
    nathan = read("nathan-road.json")
    yield None, 0, 20, [[x, 0, z] for x, z in nathan["road_points"]]
    for road in nathan["side_roads"]:
        yield None, 0, 18 if road["name"] in NATHAN_WIDE else 12, [[x, 0, z] for x, z in road["points"]]


def present(sections, levels, roads):
    """The sections that run along a game road of the same level nearly from end to end."""
    spans, level = [], []
    for _, at, _, points in roads:
        for a, b in zip(points, points[1:]):
            spans.append(LineString([(a[0], a[2]), (b[0], b[2])]))
            level.append(at)
    index, level = sh.STRtree(spans), np.array(level)
    result = set()
    for i, line in sections.items():
        count = max(2, int(line.length/5)+1)
        samples = sh.line_interpolate_point(line, np.linspace(0, line.length, count))
        at, k = index.query(samples, predicate="dwithin", distance=BESIDE)
        if len(np.unique(at[level[k] == levels[i]])) >= COVERED*count:
            result.add(i)
    return result


def road_extract(region, td, cache):
    found, boundary_receipt = layer(DISTRICTS, ["AREA_CODE"], cache)
    districts = {f["attributes"]["AREA_CODE"]: polygon(f["geometry"]) for f in found if f["attributes"]["AREA_CODE"] in region.codes}
    if districts.keys() != region.codes:
        raise ValueError(f"Review the district codes: {sorted(f['attributes']['AREA_CODE'] for f in found)}")
    home = sh.union_all(list(districts.values()))
    window = tuple(np.round(home.bounds).astype(int) + np.array((-1, -1, 1, 1))*region.margin)
    found, road_receipt = layer(CENTRELINES, ["ROUTE_ID", "STREET_ENAME", "STREET_CNAME", "ELEVATION", "TRAVEL_DIRECTION"],
                                cache, window=window)
    if any(len(f["geometry"]["paths"]) != 1 for f in found):
        raise ValueError("Review the multipart sections")
    rows = {f["attributes"]["ROUTE_ID"]: (f["attributes"], LineString(game_xz(f["geometry"]["paths"][0]))) for f in found}
    archives = {}
    for table in ("CENTERLINE", "TURN", "PERMIT", "PROHIBITION", "VEHICLE_RESTRICTION", "SPEED_LIMIT"):
        with (td / (table+".kmz")).open("rb") as stream:
            archives[table] = dict(url=ARCHIVES.format(table), sha256=file_digest(stream, "sha256").hexdigest())

    roads = list(game_roads(region.packages))
    held = {ident for ident, *_ in roads if ident is not None}
    local_home = sh.transform(home, game_xz)
    sh.prepare(local_home)
    links = set().union(*region.links.values())
    if not links <= rows.keys():
        raise ValueError(f"Linking sections outside the window: {sorted(links - rows.keys())}")
    wanted = {i: line for i, (_, line) in rows.items()
              if i not in held | region.omitted and (i in links or line.intersection(local_home).length > 1)}
    chosen = sorted(wanted.keys() - present(wanted, {i: rows[i][0]["ELEVATION"] for i in wanted}, roads))
    picked = set(chosen)

    out = []
    for i in chosen:
        a, line = rows[i]
        points = np.round(sh.get_coordinates(line.simplify(.08)), 3)
        names = ("" if a[k] in UNNAMED else a[k] for k in ("STREET_ENAME", "STREET_CNAME"))
        out.append([i, *names, a["TRAVEL_DIRECTION"], a["ELEVATION"], points.tolist()])
    # Where a new section meets one that the game has, the drive can carry on into the city.
    ends = np.array([p for r in out for p in (r[5][0], r[5][-1])])
    index = sh.STRtree(sh.points(ends))
    rest = [np.round(sh.get_coordinates(line)[[0, -1]], 3).tolist() for i, (_, line) in rows.items() if i not in picked]
    beyond = [pair for pair in rest if index.query(sh.points(pair), predicate="dwithin", distance=.05).size]

    known = picked | held
    movements = [[int(a["TURN_ID"]), *(int(a[f"Edge{i}FID"]) for i in range(1, 9) if a[f"Edge{i}FID"].isdigit())]
                 for a, _ in archive_rows(td, "TURN") if a["NO_TURN"] == "-1"]
    access = {table: [access_record(a) for a, _ in archive_rows(td, table) if int(a["ROAD_ROUTE_ID"]) in known]
              for table in ("PERMIT", "PROHIBITION", "VEHICLE_RESTRICTION")}
    postings = defaultdict(list)
    for a, row in archive_rows(td, "SPEED_LIMIT"):
        if int(a["ROAD_ROUTE_ID"]) not in picked:
            continue
        lines = [[[round(float(v), 8) for v in p.split(",")[:2]] for p in body.split()]
                 for body in re.findall(r"<coordinates>(.*?)</coordinates>", row, re.S)]
        postings[int(a["ROAD_ROUTE_ID"])].append(dict(
            properties={k: a[k] for k in ("SPEED_LIMIT", "ROAD_ROUTE_ID", "BOUND", "SPEED_LIMIT_ID")},
            geometry=dict(coordinates=lines)))

    survey = dict(
        metadata=dict(version=1, provider="HKSAR Government • TD street centrelines, directions, turns, vehicle restrictions "
                      "and speed limits. Home Affairs Department district boundary.", **TERMS,
                      td_terms="https://data.gov.hk/en/terms-and-conditions",
                      method=f"Every TD section of {region.title} that the game does not already have: neither its route id "
                      f"nor {COVERED:.0%} of its length within {BESIDE} m of a game road of its level. Local XZ metres, "
                      "simplified to 0.08 m before rounding to millimetres. `beyond` holds the ends of other sections that "
                      "share a junction with these.",
                      boundary=boundary_receipt, roads=road_receipt, archive=archives),
        links={name: sorted(ids) for name, ids in region.links.items()},
        districts={code: np.round(sh.get_coordinates(max(sh.get_parts(sh.transform(area, game_xz)), key=lambda p: p.area)
                                                     .exterior.simplify(.3)), 2).tolist() for code, area in districts.items()},
        beyond=beyond,
        fields=["route_id", "street_ename", "street_cname", "travel_direction", "elevation", "points_xz"], roads=out,
        access=access, prohibited_turns=sorted(m for m in movements if known.issuperset(m[1:])),
        postings={str(i): postings[i] for i in sorted(postings)})
    return survey, districts, window


def retained_footprints(packages):
    """Every building the game already has, in game metres."""
    shapes = [Polygon(b["rings"][0]) for path in sorted(DATA.glob("*layout.json")) for b in read(path.name)["buildings"]]
    shapes += [Polygon(b["rings"][0]) for b in read("sun-tin-wai.json")["buildings"]]
    for name in packages:
        shapes += [Polygon(b["rings"][0]) for cell in read(name+"-scenery.json")["cells"] for b in cell["buildings"]]
    # Hand-made landmarks of the southwest.
    for name in ("southwest-landmarks-source.geojson", "southwest-building-ground-source.geojson"):
        for f in read(name)["features"]:
            g = shape(f["geometry"])
            shapes += [Polygon(np.column_stack(local(np.asarray(p.exterior.coords)[:, :2].T))) for p in sh.get_parts(g)
                       if p.geom_type == "Polygon"]
    return sh.STRtree(sh.make_valid(shapes))


def building_extract(region, survey, districts, window, cache):
    found, receipt = layer(BUILDINGS, ["BuildingID", "BuildingNameEN", "BaseHeight", "TopHeight"], cache, window=window,
                           where="Status='Active' AND BuildingBlockType IN ('Tower','Podium') AND Shape_Area>=42", page=900)
    found = [f for f in found if (f["attributes"]["TopHeight"] or 0) - (f["attributes"]["BaseHeight"] or 0) >= 2]
    home = sh.transform(sh.union_all(list(districts.values())), game_xz)
    if region.scenery:
        links = set().union(*region.links.values())
        home = home.union(sh.union_all([LineString(r[5]) for r in survey["roads"] if r[0] in links]).buffer(region.scenery))
    sh.prepare(home)
    shapes = [[game_xz(r) for r in f["geometry"]["rings"]] for f in found]
    kept, rows = retained_footprints(region.packages), []
    for index in np.flatnonzero(sh.contains(home, sh.centroid(sh.make_valid([Polygon(rings[0]) for rings in shapes])))):
        a, outlines = found[index]["attributes"], shapes[index]
        footprint = sh.make_valid(Polygon(outlines[0]))
        overlap = kept.geometries.take(kept.query(footprint, predicate="intersects"))
        if sh.union_all(sh.intersection(overlap, footprint)).area > .2 * footprint.area:
            continue
        rings = [np.round(sh.get_coordinates(LineString(r).simplify(.43)), 2).tolist() for r in outlines]
        rows.append([a["BuildingID"], a["BuildingNameEN"] or "", a["BaseHeight"], a["TopHeight"], rings])
    return dict(
        metadata=dict(version=1, provider="Lands Department, HKSAR Government", **TERMS, source=receipt,
                      method=f"Active Tower and Podium parts of at least 42 m² and 2 m in height in {region.title}"
                      + (f" and within {region.scenery} m of the linking roads" if region.scenery else "") + ", less "
                      "those that the game already has. Local XZ metres, simplified at 0.43 m before rounding."),
        fields=["building_id", "name", "base_mpd", "top_mpd", "rings_xz"], buildings=sorted(rows))


def modeled_grounds():
    """Recreation grounds that the game already draws."""
    shapes = []
    for name in ("mong-kok-open-spaces", "east-kowloon-open-spaces"):
        data = read(name+".json")
        for row in (row for key in ("surfaces", "gardens", "play_areas") for row in data.get(key, ())):
            rings = row["rings"]
            shapes += [Polygon(rings[0])] if isinstance(rings[0][0][0], (int, float)) else [Polygon(r[0]) for r in rings]
    for park in read("kowloon-area-public-spaces.json")["parks"]:
        rings = park["rings"]
        shapes += [Polygon(rings[0])] if isinstance(rings[0][0][0], (int, float)) else [Polygon(r[0]) for r in rings]
    # Kowloon Park beside Nathan Road is modelled by hand in Main.cs.
    shapes.append(Polygon([(-26, -368), (-193, -361), (-378, -570), (-415, -903), (-63, -920)]))
    for f in read("southwest-public-spaces-source.geojson")["features"]:
        shapes += [Polygon(np.column_stack(local(np.asarray(p.exterior.coords)[:, :2].T)))
                   for p in sh.get_parts(shape(f["geometry"])) if p.geom_type == "Polygon"]
    return sh.union_all(sh.make_valid(shapes))


def landscape_extract(districts, window, cache):
    receipts = {}

    def features(number, fields, where, offset, page=500):
        found, receipts[str(number)] = layer(BASEMAP.format(number), fields, cache, window=window, where=where, page=page,
                                             maxAllowableOffset=offset)
        return [(f["attributes"], sh.transform(sh.make_valid(polygon(f["geometry"])), game_xz)) for f in found]

    home = sh.transform(sh.union_all(list(districts.values())), game_xz)
    sh.prepare(home)
    drawn = modeled_grounds()

    def grounds(found, code, codes):
        return [[a["OBJECTID"], a[code], rings] for a, area in found
                if a[code] in codes and home.contains(area.representative_point()) and area.intersection(drawn).area < .15*area.area
                for rings in polygon_rings(area)]

    sites = features(409, ["SITECODE", "SHAPE_Area"], "STATUS='E' AND SHAPE_Area>800", .8)
    sports = features(397, ["USAGETYPE", "SHAPE_Area"], "STATUS='E' AND SHAPE_Area>20", .1, 700)
    return dict(
        metadata=dict(version=1, provider="Lands Department via CEDD Basemap, HKSAR Government", **TERMS, layers=receipts,
                      method="Recreation sites and courts of the three districts that the game does not already draw. Local XZ metres."),
        sites=grounds(sites, "SITECODE", SITES), sports=grounds(sports, "USAGETYPE", SPORTS))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--td-dir", type=Path, required=True, help="Folder with the six TD KMZ route archives")
    parser.add_argument("--cache", type=Path, help="Existing folder for raw responses")
    args = parser.parse_args()
    survey, districts, window = road_extract(KOWLOON, args.td_dir, args.cache)
    print(f"{len(survey['roads'])} new sections")
    write("kowloon-districts-source", survey)
    buildings = building_extract(KOWLOON, survey, districts, window, args.cache)
    print(f"{len(buildings['buildings'])} new building parts")
    write("kowloon-districts-building-source", buildings)
    landscape = landscape_extract(districts, window, args.cache)
    print(f"{len(landscape['sites'])} recreation sites, {len(landscape['sports'])} courts")
    write("kowloon-districts-landscape-source", landscape)


if __name__ == "__main__":
    main()
