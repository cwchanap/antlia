"""Refresh the pinned government extracts for the districts and the terrain around them.

Needs the network. The importers rebuild the game data offline from the extracts it writes, and
from the widths that measure_road_widths.py measures after it. Pass the folder with the six TD
route archives, and a cache folder to keep the raw responses and resume an interrupted download.
"""
import argparse
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from hashlib import file_digest, sha256
import json
import math
from pathlib import Path
import re
import time
from urllib.parse import urlencode
from urllib.request import Request, urlopen
import zipfile

import numpy as np
from pyproj import Transformer
import shapely as sh
from shapely.geometry import LineString, Polygon

from district_ground import NOTCH, city_ground, island_frame, surveyed
from import_map import ROOT, local

DATA = ROOT / "Data"
CSDI = "https://portal.csdi.gov.hk/server/rest/services/common/"
DISTRICTS = CSDI + "had_rcd_1634523272907_75218/MapServer/0/query"
CENTRELINES = CSDI + "td_rcd_1638949160594_2844/FeatureServer/10/query"
BUILDINGS = CSDI + "landsd_rcd_1637211194312_35158/MapServer/0/query"
BASEMAP = "https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/{}/query"
ARCHIVES = "https://static.data.gov.hk/td/road-network-v2/{}.kmz"
TERMS = dict(terms="https://portal.csdi.gov.hk/csdi-webpage/doc/TNC", source_crs="EPSG:2326", origin_wgs84=[114.17232, 22.295])

ROAD_WINDOW = (828500, 814000, 858000, 840700)
GROUND_WINDOW = (827400, 813100, 857500, 842900)
GRID = (-8000, -25344, 21504, 4096)  # the terrain grid in game metres
ISLAND_WINDOW = (828600, 804000, 846500, 818000)
ISLAND = "hong-kong-island"
# Continue the two undersea routes to the first usable junction in each direction.
HARBOUR_LANDINGS = {
    "Lam Tin": {261326, 261327, 100446, 100525, 277112, 277106},
    "West Kowloon": {285423, 105994, 105595, 163857, 106932, 106925, 107168, 106821, 265785, 106816,
                      106550, 106551, 106815, 106817, 107165, 105477,
                      106934, 106933, 106921, 285410, 261298, 267663, 105596, 105993, 285414},
}

# Sections outside a district that join it to the retained city, in reviewed groups.
# Shatin Pass Road crosses the boundary, but its only ways out are on the Sai Kung side.
SHATIN_PASS = {163844, 163851}
LINKS = {
    "sha-tin-district": {
        "Tsing Sha Highway": {112024, 260699, 164203, 112026, 112068, 8635, 8341, 7387},
        "Tate's Cairn Tunnel": {103498, 103711, 103499, 103947, 103496, 103709, 102960},
        "Shing Mun Tunnels": {59659, 56944, 261307, 57636, 58271, 58648, 58152, 58741, 58272, 296288, 261303,
                              56775, 57382, 57250, 56847, 57797, 57825, 59477},
        # just inside Tai Po District, between ends that have to keep to one height
        "Tai Po Kau": {61918, 278747},
        "Cheung Tai Road": {165077, 165078, 165080},
    },
    "sai-kung": {
        "Sau Mau Ping Road and Po Lam Road": {
            100105, 100165, 100237, 100238, 100239, 100240, 100248, 100250, 100251, 100257, 100258, 100259, 100260, 100261,
            100262, 100264, 100346, 100347, 100350, 100351, 100356, 100357, 100358, 100359, 100360, 100361, 100363, 100364,
            101356, 101357, 101358, 101359, 101360, 101369, 101370, 102026, 260392, 260393, 260394, 260395, 260396, 260397,
            273428, 273429, 277203, 277204, 285079, 285080, 285084, 285085},
        "Clear Water Bay Road": {101308, 101306, 273205, 101307, 164771, 164774, 164773, 101303, 103425, 102094, 104090,
                                 103253, 102166, 273204, 101301, 100210, 102027, 100181, 101310, 101312, 100182, 101309,
                                 101311, 100183, 260138, 260140, 260399, 260490, 102165, 104131, 101316, 164911, 164912,
                                 100200, 260491, 260489, 260141, 260139, 260134},
        "Lam Tin Interchange": {276993, 276995, 276999, 277002, 276943, 276944, 276945, 276946, 276947, 276941, 276942,
                                277131, 277142, 277144, 277145, 277105, 277045, 100439},
        "Shatin Pass Road and Jat's Incline": SHATIN_PASS | {165208, 101304, 101305},
        "Tseung Kwan O Road": {274645, 274644, 101958, 101361, 111675, 101367, 101924, 101814, 101822, 101823, 101815, 101920,
                               101345, 109497, 101640, 101751, 274624, 274623, 109481, 101464, 101465, 109500, 164019,
                               101829, 101474, 101473, 101661, 163765, 163764, 101752},
        "Anderson Road": {285083},
        "Pak Tam Road to Wong Shek Pier": {60687, 61863, 61572, 60486},
        "Sai Sha Road": {275994, 275995, 275999, 276002, 276035, 61490, 62523, 276063, 281264, 276168, 295988, 295984, 276183,
                         282449, 282486, 295907, 282437, 276171, 295976, 282566, 282569, 282568, 295969, 295970, 276195,
                         276196, 276194, 62175, 297216, 62206, 62205, 62532, 60817, 276045, 276048, 62050, 281263, 61007,
                         295989, 62516, 282447, 295992, 282446, 295908, 282435, 282434, 61125, 282567, 295967, 60938,
                         62876, 60475, 295950, 60466, 62850, 296030, 60454, 60464, 61461, 60801, 62849, 62493, 61836,
                         # between its two carriageways, so that these keep to one height
                         61500, 62174, 62729, 275996, 276001, 276032, 276036, 276044, 276049, 276065, 276170, 282436, 282438, 282448,
                         282450, 295965, 295966, 295971, 295990},
    },
    # Where Fanling Highway turns round, just over the boundary with North District.
    "tai-po": {
        "Wo Hop Shek Interchange": {296077, 57120, 58391, 58946, 58923, 59375, 59237, 59692, 273723, 273705, 57914, 59870, 263442,
                                    296041},
    },
}
AREAS = {"sha-tin-district": "ST", "sai-kung": "SK", "tai-po": "TP"}
# The two bores of Lung Shan Tunnel start in Tai Po District and lie almost wholly in North District, which has no survey yet.
BEYOND = {263002, 263009}
# Nine mall footbridges over Po Yap Road and in Hang Hau.
FOOTBRIDGES = {2132, 2563, 3928, 3929, 3933, 3934, 3937, 3941, 3984}
SHING_MUN_CHANNEL = 41875
SITES = {"PAR", "PLA", "SRE", "SOA", "SGR", "SPO", "RCO", "BBA"}
SPORTS = {"BAC", "TEC", "SWP", "FOF", "SKR", "RAT"}
BACKDROP = (841700, 815500, 843500, 820550)  # Lam Tin and Yau Tong, seen from the tunnels to Tseung Kwan O
LINK_SCENERY = 450  # metres either side of a connecting road outside the district
UNNAMED = {None, "", "-99", "–９９", "－９９", "-９９", "–99", "<Null>"}


def fetch(url, cache):
    """One response and its receipt, from the cache when there is one."""
    key = cache and cache / sha256(url.encode()).hexdigest()[:24]
    if key and key.with_suffix(".json").exists() and key.with_suffix(".meta").exists():
        return json.loads(key.with_suffix(".json").read_bytes()), json.loads(key.with_suffix(".meta").read_text())
    for attempt in range(16):  # the basemap server refuses about every second query
        try:
            # CEDD occasionally rejects an otherwise valid page. Request just the XY geometry explicitly on retry.
            request = url + "&returnM=false" if attempt % 2 and "returnZ=false" in url else url
            with urlopen(Request(request, headers={"User-Agent": "map-survey-client"}), timeout=120) as response:
                body = response.read()
            data = json.loads(body)
            if "error" in data:
                raise ValueError(str(data["error"])[:300])
            break
        except (OSError, ValueError):
            if attempt == 15:
                raise
            time.sleep(min(2 * (attempt+1), 10))
    receipt = dict(retrieved_utc=datetime.now(timezone.utc).isoformat(), sha256=sha256(body).hexdigest())
    if request != url:
        receipt["returnM"] = "false"
    if key:
        key.with_suffix(".json").write_bytes(body)
        key.with_suffix(".meta").write_text(json.dumps(receipt))
    return data, receipt


def layer(endpoint, fields, cache, *, window=None, where="1=1", page=1000, **options):
    """Every feature of one ArcGIS layer in the window, in OBJECTID order."""
    query = dict(where=where)
    if window:
        query.update(geometry=",".join(map(str, window)), geometryType="esriGeometryEnvelope", inSR=2326,
                     spatialRel="esriSpatialRelIntersects")
    count = fetch(endpoint + "?" + urlencode(query | dict(returnCountOnly="true", f="json")), cache)[0]["count"]
    query.update(outFields=",".join(["OBJECTID", *fields]), orderByFields="OBJECTID", outSR=2326, returnZ="false",
                 resultRecordCount=page, **options)
    urls = [endpoint + "?" + urlencode(query | dict(resultOffset=at, f="json")) for at in range(0, count, page)]
    with ThreadPoolExecutor(3) as pool:
        pages = list(pool.map(lambda url: fetch(url, cache), urls))
    features = [f for data, _ in pages for f in data["features"]]
    if len(features) != count:
        raise ValueError(f"{endpoint} returned {len(features)} of {count} features")
    print(f"{endpoint.split('/')[-4 if 'csdi' in endpoint else -2]}: {count} features", flush=True)
    xy = [n for n, (_, receipt) in enumerate(pages) if "returnM" in receipt]
    return features, dict(endpoint=endpoint, query=query, retrieved_utc=pages[0][1]["retrieved_utc"], features=count,
                          pages=[receipt["sha256"] for _, receipt in pages], **({"returnM_false_pages": xy} if xy else {}))


PROJECT = Transformer.from_crs(2326, 4326, always_xy=True).transform


def game_xz(points):
    """HK1980 grid coordinates to game metres."""
    e, n = np.asarray(points, dtype=float)[:, :2].T
    return np.column_stack(local(PROJECT(e, n)))


def polygon(geometry):
    """Build shells and holes by the even-odd rule. The services do not order their rings."""
    area = Polygon()
    for ring in sorted((sh.make_valid(Polygon(r)) for r in geometry["rings"] if len(r) > 3), key=lambda p: -p.area):
        area = area.symmetric_difference(ring)
    return area


def polygon_rings(area):
    """Open rings of each part, shell first."""
    return [[np.round(np.asarray(r.coords)[:-1], 2).tolist() for r in (p.exterior, *p.interiors)]
            for p in sh.get_parts(area) if p.geom_type == "Polygon" and not p.is_empty]


def archive_rows(directory, table):
    with zipfile.ZipFile(directory / (table + ".kmz")) as archive:
        for row in archive.read("doc.kml").decode().split("<Placemark ")[1:]:
            yield dict(re.findall(r"<td>(\w+)</td>\s*<td>(.*?)</td>", row)), row


def access_record(row):
    """Omit audit fields, null limits and the standard all-day defaults."""
    defaults = {"PART_TIME_PROHIBITION": "N", "EFF_ALL_DAYS": "Y", "OTHER_REST_TYPE_GV": "NA"}
    return {k: v for k, v in row.items() if k not in ("REMARKS", "CRE_DATE", "LAST_UPD_DATE_V")
            and v != defaults.get(k) and not (k.startswith("MAX_") and v == "&lt;Null&gt;")}


def retained_ids():
    """TD sections the game already has outside the two district packages."""
    ids = set()
    for name in ("cross-harbour-runtime", "kowloon-area-roads", "sha-tin-roads"):
        rows = json.loads((DATA / (name+".json")).read_bytes())["roads"]
        ids |= {int(r["id"].rpartition("_")[2]) for r in rows if "TD_" in r["id"]}
    estate = json.loads((DATA / "sun-tin-wai-road-source.geojson").read_bytes())
    return ids | {int(f["properties"]["ROUTE_ID"]) for f in estate["features"]}


def retained_buildings():
    """Footprints of the city layouts, and the ids of the estate parts that share podiums with the district."""
    shapes = [Polygon(b["rings"][0]) for path in sorted(DATA.glob("*layout.json"))
              for b in json.loads(path.read_bytes())["buildings"]]
    estate = json.loads((DATA / "sun-tin-wai-building-source.geojson").read_bytes())
    return sh.STRtree(sh.make_valid(shapes)), {f["properties"]["BuildingID"] for f in estate["features"]}


def road_extracts(td, cache, island=False):
    """Collect TD sections for each road package with their turn, access and speed records."""
    found, boundary_receipt = layer(DISTRICTS, ["AREA_CODE"], cache)
    districts = {f["attributes"]["AREA_CODE"]: polygon(f["geometry"]) for f in found}
    areas, links_for = AREAS, LINKS
    if island:
        # The four HAD boundaries include Ap Lei Chau and the island ends of the harbour crossings.
        districts["HK"] = sh.union_all([districts[code] for code in ("CW", "WC", "EST", "STH")])
        areas, links_for = {ISLAND: "HK"}, {ISLAND: HARBOUR_LANDINGS}
    fields = ["ROUTE_ID", "STREET_ENAME", "STREET_CNAME", "ELEVATION", "TRAVEL_DIRECTION"]
    found, road_receipt = layer(CENTRELINES, fields, cache, window=ISLAND_WINDOW if island else ROAD_WINDOW)
    if island:
        ids = sorted(set().union(*HARBOUR_LANDINGS.values()))
        extra, road_receipt["landings"] = layer(CENTRELINES, fields, cache, where="ROUTE_ID IN ("+",".join(map(str, ids))+")")
        found.extend(extra)
    if any(len(f["geometry"]["paths"]) != 1 for f in found):
        raise ValueError("Review the multipart sections")
    sections = {f["attributes"]["ROUTE_ID"]: (f["attributes"], LineString(f["geometry"]["paths"][0])) for f in found}
    archives = {}
    for table in ("CENTERLINE", "TURN", "PERMIT", "PROHIBITION", "VEHICLE_RESTRICTION", "SPEED_LIMIT"):
        with (td / (table+".kmz")).open("rb") as stream:
            archives[table] = dict(url=ARCHIVES.format(table), sha256=file_digest(stream, "sha256").hexdigest())

    links = {area: set().union(*links_for[area].values()) for area in areas}
    retained, chosen, existing = retained_ids(), {}, {}
    if island:
        retained |= {277105, 100439}  # the two Sai Kung network joins at Lam Tin
        # The first island streets still have KML placemark keys in the game.
        retained |= {int(f["properties"]["ROUTE_ID"]) for f in
                     json.loads((DATA / "cross-harbour-source.geojson").read_bytes())["features"]}
    taken = retained.union(*links.values())
    for area, code in areas.items():
        inside = {i for i, (_, line) in sections.items() if line.intersects(districts[code])} - BEYOND
        existing[area] = inside & retained
        chosen[area] = (inside - taken) | links[area]
        taken |= chosen[area]
    movements = [[int(a["TURN_ID"]), *(int(a[f"Edge{i}FID"]) for i in range(1, 9) if a[f"Edge{i}FID"].isdigit())]
                 for a, _ in archive_rows(td, "TURN") if a["NO_TURN"] == "-1"]
    access = {table: [a for a, _ in archive_rows(td, table)] for table in ("PERMIT", "PROHIBITION", "VEHICLE_RESTRICTION")}
    postings = defaultdict(list)
    for a, row in archive_rows(td, "SPEED_LIMIT"):
        lines = [[[float(v) for v in p.split(",")[:2]] for p in body.split()]
                 for body in re.findall(r"<coordinates>(.*?)</coordinates>", row, re.S)]
        postings[int(a["ROAD_ROUTE_ID"])].append(dict(
            properties={k: a[k] for k in ("SPEED_LIMIT", "ROAD_ROUTE_ID", "BOUND", "SPEED_LIMIT_ID")},
            geometry=dict(coordinates=lines)))
    # Guided circuits also use the roads that the game already had, so their turn and access records come along.
    surveys, known = {}, retained
    for area, code in areas.items():
        new, rows = chosen[area], []
        known = known | new
        for i in sorted(new):
            a, line = sections[i]
            points = np.round(sh.get_coordinates(LineString(game_xz(line.coords)).simplify(.08)), 3)
            names = ("" if a[k] in UNNAMED else a[k] for k in ("STREET_ENAME", "STREET_CNAME"))
            rows.append([i, *names, a["TRAVEL_DIRECTION"], a["ELEVATION"], points.tolist()])
        shell = max(sh.get_parts(districts[code]), key=lambda p: p.area).exterior
        surveys[area] = dict(
            metadata=dict(version=1, provider="HKSAR Government • TD street centrelines, directions, turns, vehicle restrictions "
                          "and speed limits. Home Affairs Department district boundary.", **TERMS,
                          td_terms="https://data.gov.hk/en/terms-and-conditions",
                          method="Every TD section in the district that the game does not already have, plus reviewed connecting "
                          "sections. CSDI native order, local XZ metres, simplified to 0.08 m before rounding to millimetres. "
                          "Turn and access records also cover the sections that the game already had.",
                          boundary=boundary_receipt, roads=road_receipt, archive=archives),
            boundary=np.round(sh.get_coordinates(LineString(game_xz(shell.coords)).simplify(.3)), 2).tolist(),
            links={name: sorted(ids) for name, ids in links_for[area].items()},
            fields=["route_id", "street_ename", "street_cname", "travel_direction", "elevation", "points_xz"], roads=rows,
            access={table: [access_record(a) for a in records if int(a["ROAD_ROUTE_ID"]) in known]
                    for table, records in access.items()},
            prohibited_turns=sorted(m for m in movements if known.issuperset(m[1:])),
            postings={str(i): postings[i] for i in sorted(new & postings.keys())})
        if island:
            # Keep the district denominator reproducible without copying the old waterfront geometry.
            surveys[area]["retained"] = sorted(existing[area])
    return surveys, districts, sections


def building_extracts(districts, sections, cache, island=False):
    """Active Tower and Podium parts that no retained layout already covers."""
    areas, links_for = ({ISLAND: "HK"}, {ISLAND: {}}) if island else (AREAS, LINKS)
    found, receipt = layer(BUILDINGS, ["BuildingID", "BuildingNameEN", "BaseHeight", "TopHeight"], cache,
                           window=ISLAND_WINDOW if island else ROAD_WINDOW,
                           where="Status='Active' AND BuildingBlockType IN ('Tower','Podium') AND Shape_Area>=42", page=900)
    found = [f for f in found if (f["attributes"]["TopHeight"] or 0) - (f["attributes"]["BaseHeight"] or 0) >= 2]
    kept, estate = retained_buildings()
    centres = sh.centroid(sh.make_valid([Polygon(f["geometry"]["rings"][0]) for f in found]))
    taken, result = np.zeros(len(found), dtype=bool), {}
    for code in areas.values():
        sh.prepare(districts[code])
    home = {area: sh.contains(districts[code], centres) for area, code in areas.items()}
    for area in areas:
        links = sh.union_all([sections[i][1] for ids in links_for[area].values() for i in ids])
        beside = sh.dwithin(centres, links, LINK_SCENERY)
        if not island:
            beside &= ~home["sha-tin-district"] & ~home["sai-kung"]
        if area == "sai-kung":
            beside |= sh.contains(sh.box(*BACKDROP), centres)
        rows = []
        for index in np.flatnonzero((home[area] | beside) & ~taken):
            taken[index] = True
            a, outlines = found[index]["attributes"], [game_xz(r) for r in found[index]["geometry"]["rings"]]
            if a["BuildingID"] in estate:
                continue
            footprint = sh.make_valid(Polygon(outlines[0]))
            overlap = kept.geometries.take(kept.query(footprint, predicate="intersects"))
            if sh.area(sh.intersection(overlap, footprint)).sum() > .2 * footprint.area:
                continue
            rings = [np.round(sh.get_coordinates(LineString(r).simplify(.43)), 2).tolist() for r in outlines]
            rows.append([a["BuildingID"], a["BuildingNameEN"] or "", a["BaseHeight"], a["TopHeight"], rings])
        extent = "in the four Hong Kong Island districts" if island else (
            f"in the district, in the Lam Tin backdrop and within {LINK_SCENERY} m of the connecting roads")
        result[area] = dict(
            metadata=dict(version=1, provider="Lands Department, HKSAR Government", **TERMS, source=receipt,
                          method=f"Active Tower and Podium parts of at least 42 m² and 2 m in height {extent}, less those in the retained layouts. "
                          "Local XZ metres, simplified at 0.43 m before rounding."),
            fields=["building_id", "name", "base_mpd", "top_mpd", "rings_xz"], buildings=sorted(rows))
    return result


def elevation_extract(cache, island=False):
    """The contour vertex nearest to each 32 m grid point, then every ground spot height."""
    window = ISLAND_WINDOW if island else GROUND_WINDOW
    contours, contour_receipt = layer(BASEMAP.format(393), ["CONTOURHEIGHT"], cache, window=window,
                                      where="FEATURETYPE IN ('CNS','CIS')", page=700, maxAllowableOffset=2.5)
    spots, spot_receipt = layer(BASEMAP.format(382), ["HEIGHTVALUE"], cache, window=window,
                                where="FEATURETYPE='SHG' AND SPOTHEIGHTSTATUS='E'")
    vertices = np.array([(e, n, f["attributes"]["CONTOURHEIGHT"]) for f in contours for path in f["geometry"]["paths"] for e, n in path])
    grid = (game_xz(vertices) - GRID[:2])/32
    column, row = np.round(grid).T
    order = np.lexsort((np.hypot(grid[:, 0]-column, grid[:, 1]-row), row, column))
    _, first = np.unique(np.column_stack((column, row))[order], axis=0, return_index=True)
    ground = np.array([(f["geometry"]["x"], f["geometry"]["y"], f["attributes"]["HEIGHTVALUE"]) for f in spots
                       if f["attributes"]["HEIGHTVALUE"]])  # a few unmeasured spots read zero
    controls = np.vstack((vertices[order[first]], ground))
    x, z = game_xz(controls).T
    controls = controls[sh.contains_xy(island_frame(), x, z) if island else ((x > 5600) | (z < -4000)) & ((x > NOTCH[0]) | (z < NOTCH[1]))]  # The retained city is flat.
    controls = np.unique(np.round((controls - (830000, 810000, 0))*10).astype(int), axis=0)
    return dict(metadata=dict(version=1, provider="Lands Department via CEDD Basemap, HKSAR Government", **TERMS,
                              contour=contour_receipt, ground=spot_receipt,
                              method="The contour vertex nearest to each point of the 32 m game grid, and every ground spot "
                              "height. Controls are decimetre offsets from E830000 N810000 and decimetres HKPD."),
                controls=controls.tolist())


def landscape_extract(districts, sections, cache, island=False):
    receipts = {}
    window = ISLAND_WINDOW if island else GROUND_WINDOW

    def features(number, fields, where, offset, page=500):
        found, receipts[str(number)] = layer(BASEMAP.format(number), fields, cache, window=window, where=where, page=page,
                                             maxAllowableOffset=offset)
        return [(f["attributes"], sh.transform(sh.make_valid(polygon(f["geometry"])), game_xz)) for f in found]

    grid = surveyed(GRID)
    hydro = features(408, ["HYDROPOLYGONID", "HYDROPOLYGONTYPE"], "SHAPE_Area>10000", .25)
    if island:
        grid = island_frame()
        channel = Polygon()
    else:
        channel = next(area for a, area in hydro if a["OBJECTID"] == SHING_MUN_CHANNEL)
    sea = sh.union_all([channel, *(area for _, area in features(411, ["SHAPE_Area"], "1=1", .25))]).intersection(grid)
    if island:
        # Use the retained ferry piers and tunnel apron at the Central and Wan Chai waterfronts.
        sea = sea.difference(city_ground())
    sea = [[shell, *(hole for hole in holes if Polygon(hole).area >= 400)] for shell, *holes in polygon_rings(sea)
           if Polygon(shell).area >= 10000]
    # The parks layer repeats the village enclaves as one feature. Take them out of the parks around them.
    parks = {a["OBJECTID"]: (a["CODE"], area) for a, area in features(517, ["NAME", "CODE"], "1=1", 1.5, 250)}
    enclaves = sh.union_all([area for code, area in parks.values() if code == "EXC"])
    # Include the public spaces on each playable side of the harbour.
    if island:
        playable = sh.transform(districts["HK"].simplify(1), game_xz).intersection(grid).difference(city_ground())
    else:
        sai_sha = sh.union_all([sections[i][1] for i in LINKS["sai-kung"]["Sai Sha Road"]]).buffer(LINK_SCENERY)
        playable = sh.transform(sh.union_all([sai_sha, *(districts[code] for code in AREAS.values())]).simplify(1), game_xz)
        playable = playable.union(sh.box(5760, -5000, 8000, 610).difference(city_ground()))
    sh.prepare(playable)

    def grounds(found, codes):
        return [[a["OBJECTID"], a["CODE"], rings] for a, area in found if a["CODE"] in codes and playable.intersects(area)
                for rings in polygon_rings(area)]

    sites = features(409, ["SITECODE", "SITESTYPE", "SHAPE_Area"], "STATUS='E' AND SHAPE_Area>800", .8)
    sports = features(397, ["USAGETYPE", "SHAPE_Area"], "STATUS='E' AND SHAPE_Area>20", .1, 700)
    bridges = []
    for a, area in () if island else features(402, ["FEATURE_ID"], "FEATURECODE='FBR' AND DATASTATUS='E'", .1, 700):
        if a["OBJECTID"] in FOOTBRIDGES:
            p = sh.get_coordinates(sh.minimum_rotated_rectangle(area))
            if math.dist(p[0], p[1]) > math.dist(p[1], p[2]):
                p = p[1:]
            ends = sorted(np.round([(p[0]+p[1])/2, (p[2]+p[3])/2], 2).tolist())
            bridges.append(dict(id=a["OBJECTID"], start=ends[0], end=ends[1], width=round(math.dist(p[0], p[1]), 2)))
    method = ("Island water and country parks in local XZ metres, retaining the Central and Wan Chai waterfronts. "
              "Islets under 400 m² and country park enclaves omitted." if island else
              "Local XZ metres, clipped to the terrain grid. Sea fill joined to the Shing Mun "
              "River Channel, without islands under 400 m². Country parks exclude their enclaves. Nine mall footbridges "
              "use the long axis and width of their minimum bounding rectangle.")
    return dict(
        metadata=dict(version=1, provider="Lands Department via CEDD Basemap, HKSAR Government", **TERMS, layers=receipts,
                      bounds_m=list(grid.bounds) if island else list(GRID), method=method),
        water=sea,
        reservoirs=[[a["HYDROPOLYGONID"], rings] for a, area in hydro if a["HYDROPOLYGONTYPE"] == "RES"
                    for rings in polygon_rings(area.intersection(grid))],
        parks=[[code, rings] for code, area in parks.values() if code != "EXC" and playable.intersects(area)
               for rings in polygon_rings(area.intersection(grid).difference(enclaves))],
        sites=grounds([(dict(a, CODE=a["SITECODE"]), area) for a, area in sites], SITES | {"BEA"} if island else SITES),
        sports=grounds([(dict(a, CODE=a["USAGETYPE"]), area) for a, area in sports], SPORTS), footbridges=bridges)


def write(name, data):
    body = (json.dumps(data, ensure_ascii=False, separators=(",", ":"), allow_nan=False) + "\n").encode()
    (DATA / (name+".json")).write_bytes(body)
    print(f"{name}: {len(body)/1e6:.2f} MB, sha256 {sha256(body).hexdigest()}", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--td-dir", type=Path, required=True, help="Folder with the six TD KMZ route archives")
    parser.add_argument("--cache", type=Path, help="Existing folder for raw responses")
    parser.add_argument("--only", choices=("roads", "buildings", "elevation", "landscape"))
    parser.add_argument("--island", action="store_true", help="Refresh the four Hong Kong Island districts only")
    args = parser.parse_args()
    region = ISLAND if args.island else "district"
    surveys, districts, sections = road_extracts(args.td_dir, args.cache, args.island)
    if args.only in (None, "roads"):
        for area, survey in surveys.items():
            write(area+"-source", survey)
    if args.only in (None, "buildings"):
        for area, survey in building_extracts(districts, sections, args.cache, args.island).items():
            write(area+"-building-source", survey)
    if args.only in (None, "elevation"):
        write(region+"-elevation-source", elevation_extract(args.cache, args.island))
    if args.only in (None, "landscape"):
        write(region+"-landscape-source", landscape_extract(districts, sections, args.cache, args.island))


if __name__ == "__main__":
    main()
