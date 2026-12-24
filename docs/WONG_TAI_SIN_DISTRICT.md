# Wong Tai Sin District expansion

The Home Affairs Department boundary covers 9.351 km² and the complete district remains within the game’s ground. This extension maps 731 of the 1,053 Transport Department road sections that have a centreline in the district. Measured against the same Transport Department archive for both editions, the 35 added sections contribute 2.926 km of centreline inside the boundary, bringing the total to 57.920 km. The bundled version of those 731 sections measures 57.993 km and includes alignments retained from earlier surveys. The 7,571 previously modeled road records and 16 drives are preserved. [District boundary](https://data.gov.hk/en-data/dataset/hk-had-json1-hong-kong-administrative-boundaries) · [Transport Department road network](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2) · [Coverage comparison](../evidence/wong-tai-sin-district-2026-11-25/district-road-coverage.png)

## Choi Hung and Hammer Hill

Press **X** from the Free drive screen or while stopped to start the 1.600 km Choi Hung → Hammer Hill free drive. Its 22 directed sections connect the Choi Hung Road approach to the Hammer Hill and Fung Tak roundabout via Lung Cheung Road. An eastern return branch, two raised Hammer Hill carriageways, and the lower Lung Cheung Road approaches extend the surrounding network. The game authors roadway widths and ramp profiles using surveyed spacing and relative levels. A 7 m deck separates the raised carriageways from the lower crossing. Two surveyed surface links give the flyovers separate westbound and eastbound connections via Choi Hung. A single level deck joins the three raised ramps. [Road and turn verification](../evidence/wong-tai-sin-district-2026-11-25/final-road-source-check.log)

Three inner-loop links still require a hairpin tighter than the double-decker’s steering limit. The two separately recorded Fung Shing Street ends are about 224 m apart. The surveyed upland Jat’s Incline and Shatin Pass chain has a legal exit onto the current roads, with its incoming Clear Water Bay approach extending beyond the modeled ground. Fei Ngo Shan Road also has a 5.5 t restriction subject to permits. The coverage comparison shows the other unmodeled surfaces, raised roads and tunnels. [Transport Department network downloads](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2) · [Ngau Chi Wan traffic connections](https://www.td.gov.hk/en/traffic_notices/index_id_83298.html)

## Hillside and surveyed buildings

East Tsz Wan Shan has 1.058 km² of collidable relief derived from 3,095 Lands Department contours and 624 ground spot heights. The source uses Hong Kong Principal Datum. The game scales the terrain rise to 65% above a 135 m datum, reaches 131.6 m above the playable plane and tapers over 140 m toward the surrounding ground. Adjacent roads, building footprints and surveyed recreation sites retain their previous ground support. [Contour service](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/393) · [Ground spot heights](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/382) · [Survey and game relief](../evidence/wong-tai-sin-district-2026-11-25/tsz-wan-shan-height-footprint.png)

The full Lands Department query returned 2,568 active building identities intersecting the district, all present in the bundled source inventory. The Ma Chai Hang Ventilation Building uses its updated 897.44 m² surveyed outline and retains its 10 m roof rise. [Building dataset](https://data.gov.hk/en-data/dataset/hk-landsd-openmap-landsd-building) · [Footprint comparison](../evidence/wong-tai-sin-district-2026-11-25/ma-chai-hang-footprint.png)

## Parks and playgrounds

The recreation layout adds 12 surveyed sites, including Lok Fu Recreation Ground, Wong Tai Sin Cultural Garden and Square, three Tsz Wan Shan playgrounds, and Ngau Chi Wan Park. The additions bring the layout to 80 sites and add 22 sports surfaces. Authored paths connect the new sites to public paving. The Ngau Chi Wan western terraces retain the surveyed pond and pavilions while the east platform carries a fitted court. [Recreation sources, site list and access checks](EAST_KOWLOON_OPEN_SPACES.md#wong-tai-sin-district-recreation)

## Diamond Hill interchange and Choi Hung connections

Press **4** from the Free drive screen or while stopped to follow Lung Poon Street through the Diamond Hill Station Public Transport Interchange. Three Transport Department sections supply the alignment through Plaza Hollywood. The surveyed upper footprint and roof stay in place above an authored lower level with 5.8 m of clearance. The exit narrows to 11 m beside the adjoining building. The drive follows 426 m of centreline including the approach and departure. [Transport Department interchange notice](https://www.td.gov.hk/en/traffic_notices/index_id_84259.html) · [84M route notice](https://www.td.gov.hk/en/traffic_notices/index_id_82335.html)

Press **5** to take the westbound connection from Choi Hung Interchange to Prince Edward Road East. Nine Transport Department sections add 694 m of alignment, and the full drive spans 930 m including the existing approaches. Both drives retain the earlier 18 itineraries and the Stonecutters waterfront. [Transport Department Road Network](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2) · [District review](../evidence/wong-tai-sin-district-review-2026-11-28/review.md)

Two surveyed Sze Mei Street sections add 307 m of alignment. Section `TD_263422` uses an authored 6 m carriageway and a 0.5 m setback at the adjoining surveyed lot. Four more sections add 517 m through Tai Hom Road and its Lung Cheung approaches. The narrow Tai Hom section beside Diamond Hill Station uses an authored 7 m carriageway. The Nan Lian Garden entrance now connects to the new roadside paving while the surveyed boundary, ponds and internal paths remain intact. The 18 added sections bring district coverage to 749 of 1,053 surveyed sections and 59.824 of 90.113 km in the reviewed archive. [Sze Mei drive](../evidence/wong-tai-sin-follow-up-2026-11-30/engine-sze-mei-guided-preflight.log) · [Tai Hom drive](../evidence/wong-tai-sin-follow-up-2026-11-30/engine-tai-hom-guided-preflight.log)

The northern backdrop covers 4.50 km² of surveyed mainland outside the playable boundary. The existing terrain, walls and collisions continue to define the driving area. [Northern backdrop check](../evidence/diamond-hill-interchange-2026-12-01/wts-north-backdrop-asset.log)

Yan Oi Street Playground, King Fuk Street Sitting-out Area and Po Kong Village Road / Shung Wah Street Sitting-out Area use surveyed boundaries and paths linked to existing paved streets. The combined recreation layout retains all 4,752 earlier fixtures and adds ten. Kai Tak East Park awaits a verified as-built boundary. [LCSD venue inventory](https://www.lcsd.gov.hk/clpss/en/webApp/ContactAccessDetails.do?lsb=WTS&type=lsb&value=WTS) · [At-grade access checks](../evidence/wong-tai-sin-follow-up-2026-11-30/recreation-at-grade-access.log)

### Rebuild the combined map

Use the reviewed WGS84 Transport Department archives and the saved recreation layout. Rebuild the interchange clearance before exporting the Wong Tai Sin building asset. [Reviewed archives](DIAMOND_HILL_EXPANSION.md)

```sh
.venv-geodata/bin/python Tools/import_tunnel.py /path/to/CENTERLINE.kmz --wong-tai-sin-connections
.venv-geodata/bin/python Tools/import_diamond_hill_interchange.py
.venv-geodata/bin/python Tools/import_east_open_spaces.py
.venv-geodata/bin/python Tools/import_wong_tai_sin_relief.py
.venv-geodata/bin/python Tools/import_wong_tai_sin_backdrop.py
.venv-geodata/bin/python Tools/check_wong_tai_sin_district.py --turn-archive /path/to/TURN.kmz
.venv-geodata/bin/python Tools/check_east_open_spaces.py --bundled
```

Run the harbour and Wong Tai Sin building blocks below with the combined checkout. Regenerate the building chunks and bake the terrain masks. The existing recreation model contains the surveyed sports geometry. This park addition uses data-driven paving and fixtures.

Fresh and repeated road imports produced identical source, authoring and runtime files. Godot completed seven district drives without contacts and verified the two shortcuts, the interchange openings and the backdrop’s separation from the driving surface. The recreation rebuild reproduced the saved layout byte for byte from the pre-cut and current versions. [Road replay](../evidence/wong-tai-sin-follow-up-2026-11-30/release-road-replay.log) · [Godot district check](../evidence/wong-tai-sin-follow-up-2026-11-30/engine-district.log) · [Recreation audit](../evidence/wong-tai-sin-follow-up-2026-11-30/recreation-tai-hom-bundled.log)

## Rebuild and verify

These commands reproduce the Wong Tai Sin District snapshot from a checkout of that edition. Use the reviewed WGS84 Transport Department archives listed in the earlier district expansion. Update the geodata environment before compiling the relief. [Archive hashes and original terrain workflow](DIAMOND_HILL_EXPANSION.md) · [Current map workflow](SHAM_SHUI_PO_DISTRICT.md#rebuild-and-verify)

```sh
.venv-geodata/bin/pip install -r Tools/requirements-geodata.txt
.venv-geodata/bin/python Tools/import_tunnel.py /path/to/CENTERLINE.kmz --whole-wong-tai-sin-district
.venv-geodata/bin/python Tools/import_buildings.py --wong-tai-sin-district
.venv-geodata/bin/python Tools/import_east_open_spaces.py
.venv-geodata/bin/python Tools/import_wong_tai_sin_relief.py
.venv-geodata/bin/python Tools/check_wong_tai_sin_district.py --turn-archive /path/to/TURN.kmz
.venv-geodata/bin/python Tools/check_east_open_spaces.py --bundled
```

Run the following in a fresh Blender MCP session. Set `root` to your checkout. The harbour exporter incorporates the hillside into `HarbourGround` and the recreation export selects East Kowloon explicitly.

```python
from pathlib import Path

root = Path('/path/to/antlia').resolve()
harbour = root / 'Tools/model_tunnel.py'
exec(compile(harbour.read_text(), str(harbour), 'exec'), {
    '__name__': '__main__', 'ANTILA_ROOT': str(root),
})

recreation = root / 'Tools/model_open_spaces.py'
scope = {'__name__': 'district_recreation', 'ANTILA_ROOT': str(root)}
exec(compile(recreation.read_text(), str(recreation), 'exec'), scope)
scope['build']('east-kowloon')

buildings = root / 'Tools/model_government_buildings.py'
exec(compile(buildings.read_text(), str(buildings), 'exec'), {
    '__name__': '__main__', 'ANTILA_ROOT': str(root), 'EAST_KOWLOON': True,
    'BUILDING_ASSETS': ['wong-tai-sin-buildings'],
})
```

The harbour exporter requires compiled hillside relief for the full district. Rerun the relief importer after changes to the ground mesh, road clearance, district boundary, surveyed lots or recreation clearance. [Relief export regression checks](../evidence/wong-tai-sin-review-fixes-2026-11-25/relief-exporter-regression.log)

Rebuild the chunk pack and bake the terrain masks. [Terrain masks](STARTUP_PERFORMANCE.md#baked-terrain-masks)

```sh
python3 Tools/split_building_chunks.py
python3 Tools/split_building_chunks.py --check
./run.command --headless -- --bake-terrain
./run.command --headless --disable-render-loop --fixed-fps 60 -- --wong-tai-sin-district-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --east-open-spaces-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --terrain-mask-check
```

The final Godot build passed the Choi Hung drive, both flyover directions, the eastern return and the Lung Cheung underpass without contact. The district check also verified the X shortcut, separate bridge levels, hillside collision and support across the seam, and the expanded Ma Chai Hang roof collider. [District driving and collision checks](../evidence/wong-tai-sin-review-fixes-2026-11-25/engine-district.log) · [In-game district map](../evidence/wong-tai-sin-district-2026-11-25/choi-hung-map.png) · [Hillside in game](../evidence/wong-tai-sin-district-2026-11-25/tsz-wan-shan-overview.png)

H1, H2 and H3 reached all 15 stops without contact or red-light crossings. The recreation check verifies 286 connected access samples, both surveyed ponds, 4,627 fixtures and all 137 sport colliders. All three terrain masks match the regenerated pixels and mip levels. [Scheduled services](../evidence/wong-tai-sin-district-2026-11-25/engine-routes.log) · [In-game recreation checks](../evidence/wong-tai-sin-review-fixes-2026-11-25/engine-east-open-spaces.log) · [Terrain mask check](../evidence/wong-tai-sin-review-fixes-2026-11-25/engine-terrain-mask.log)

Data © HKSAR Government / Home Affairs Department / Transport Department / Lands Department / Civil Engineering and Development Department / Leisure and Cultural Services Department. [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions) · [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC)
