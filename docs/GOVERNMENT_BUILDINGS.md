# Government building layout — 13 September 2026

The [Wong Tai Sin and Diamond Hill expansion](DIAMOND_HILL_EXPANSION.md) brings the layout to **41,477 derived parts in 3,363 render/collision chunk pairs**, including 9,843 parts in the eastern layout. New massing follows surveyed building footprints around Chi Lin Nunnery, Nan Lian Garden and the estates farther east. The Diamond Hill source GLB adds 129 chunk pairs on the existing 128 m grid.

The later district pass applies the updated Lands Department footprint for the Ma Chai Hang Ventilation Building. The same surveyed roof and ground heights give a 10 m rise over the enlarged 897.44 m² outline. [District building audit](WONG_TAI_SIN_DISTRICT.md#hillside-and-surveyed-buildings) · [Bundled source feature](../Data/ma-chai-hang-building-source.geojson)

The [24 November district expansion and review](KOWLOON_CITY_DISTRICT_REVIEW.md) brought the layout to **40,576 derived parts in 3,232 render/collision chunk pairs**. The eastern layout contained 8,942 parts, including the Cruise Terminal. The Kai Tak source GLB has its own spatial chunk group. The North layout retains the surveyed SPCA footprint beside Chi Man Street.

The [24 October Wong Tai Sin extension](WONG_TAI_SIN_EXPANSION.md) brought the total at that date to **39,946 derived parts in 3,135 render/collision chunk pairs**, including 8,528 eastern parts. Its northern asset contains 1,666 parts in 202 chunk pairs. Earlier counts below apply to their recorded snapshots.

The four-district refresh restores the Kowloon Park Sports Centre (336429) and Administration Building (336430), moves the park path clear of the Sports Centre, and reclips the northern footprints beside the sourced Wylie Road and King’s Park Rise carriageways.

The Tsim Sha Tsui waterfront adds 18 parts from 13 height-backed iB1000 building records, covering the Hong Kong Cultural Centre, Museum of Art, Space Museum and Former Kowloon–Canton Railway Clock Tower. The Kowloon Tong expansion adds 167 rendered parts from 144 previously absent source records, with one small Cornwall Street Park record removed by the required road clearance. That snapshot contains **40,168 parts in 3,170 render/collision chunk pairs**.

The [30 October building-streaming change](BUILDING_STREAMING.md) packages those pairs independently and loads detailed geometry/collision near the bus. Collision-derived skyline proxies remain visible at a distance. Loaded chunks share three texture families, release hidden render meshes after collision construction and dispose owned resources on eviction. The original source GLBs, government data and detailed geometry are retained; roof and clearance checks load their probe regions before testing.

The three shared facade/shopfront images now use desktop BC1 imports with their original logical dimensions and full mip chains. The packer and checker preserve these settings on regeneration. Their reported texture budget falls from **17.99 to 3.01 MiB**; source PNGs and model data remain unchanged. See the [17 November comparison and limits](STARTUP_PERFORMANCE.md#building-atlas-compression--17-november-2026).

The [21 October eastern Kowloon expansion](EAST_KOWLOON_EXPANSION.md) adds the eighth Kowloon source extract and three district GLBs. That snapshot: **38,259 derived parts in 2,932 render/collision chunk pairs**, including 6,840 new eastern parts. Earlier counts below apply to their recorded snapshots.
The [15 October coastal expansion](WEST_COAST_EXPANSION.md) adds a seventh Kowloon source extract and a Ting Kau / Sham Tseng building GLB. The 18 October Mong Kok correction recorded 31,404 parts and 2,456 render/collision chunk pairs at that snapshot. Earlier counts below describe their recorded snapshots.

The 8 October 2026 [government-map corrections](GOVERNMENT_MAP_FIXES.md) supersede the earlier island boundary, flattened elevated-road geometry and exact-metre-scale wording below. Earlier verification records apply to their original snapshots.

For the latest northern Kowloon extract, two additional building assets and verification, see [Yau Ma Tei / Mong Kok expansion](KOWLOON_EXPANSION.md).

The current island extract and Central/Admiralty extension are documented in [Central expansion](CENTRAL_EXPANSION.md). `Tools/model_government_buildings.py` exports the island geometry as `island-buildings.glb` and `central-buildings.glb`, splitting at a spatial chunk boundary; their shared editable source is the compressed `Art/island-buildings.blend`. The figures below describe the original Kowloon import.

The repeated rectangular building grid has been replaced by derived Lands Department building footprints. The scene now has continuous street frontages, irregular block shapes, courtyards, podiums and towers, with four facade styles, subtle material tints, selected cafe shopfronts and rooftop plant rooms.

## Source and attribution

Building data © Hong Kong SAR Government / Lands Department, obtained through the [CSDI Portal](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC). Government ownership is acknowledged; no government endorsement is implied. See the [official Building dataset metadata](https://portal.csdi.gov.hk/csdi-webpage/metadata/landsd_rcd_1637211194312_35158/html) and [reuse terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC).

The source is a monthly updated polygon dataset with building names, types, base/top height datums and storeys. The extract was downloaded on 13 September 2026 UTC; its count query returned **1,718**, matching the downloaded feature count. No API key is needed for the bundled offline data. `Data/buildings.geojson` and `Data/building-layer-metadata.json` retain the original API responses; `Data/building-layout.json` contains the processed geometry, source IDs, names, provenance and SHA-256.

The query was made against `https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0/query` with:

```text
where=1=1
geometry=114.1625,22.29455,114.1825,22.3057
geometryType=esriGeometryEnvelope
inSR=4326
spatialRel=esriSpatialRelIntersects
outFields=*
outSR=4326
f=geojson
resultRecordCount=3000
```

Google imagery, tiles and 3D models are not bundled. [Google Maps Platform terms](https://cloud.google.com/maps-platform/terms) restrict tracing building outlines and creating models from its content, so the openly reusable government source suits the game pipeline.

## Result and deliberate approximations

| Measure | Imported scene |
| --- | ---: |
| Source building parts | 1,718 |
| Source records retained after clipping/occlusion | 1,578 |
| Visible derived parts, including split polygons | 1,762 |
| Ground footprint coverage | 723,983 m² |
| Main building heights | 1.5–259.1 m |
| Parts above 75 m | 87 |
| Spatial render/collision chunks | 131 each |

These are building **parts**, not a count of individual addresses. Podiums and towers are separate source records. Heights are survey datums: the importer subtracts the lowest base in each connected group, preserving stepped podium/tower silhouettes on the game's flat ground. It takes the upper envelope of overlapping parts and retains courtyard holes in the rendered roofs and collision geometry. Decorative parapets and plant rooms extend slightly above the main roof datum.

The existing authored road widths receive 3.5 m of pavement clearance. The Nathan/Granville junction adds 2 m of setback within a 32 m radius to clear the bus nose during the right turn; this removes only 98 m² of coverage from the first imported layout. Map boundaries and the authored Kowloon Park are clipped out; 1,124 source parts are affected by those exclusions. The 64 source parts without a usable top height fall back to storeys × 3.2 m, or 9.6 m when storeys are missing. Boundary simplification is limited to 8 cm and clipped back inside the original visible footprint. This is geographically informed game massing, not a surveyed 3D reconstruction; generated facades do not reproduce the actual appearance or entrances of specific buildings. The government names remain in the data, rather than claiming visual identity for generic facades.

## Rebuild and checks

```sh
python3 -m venv .venv-geodata
.venv-geodata/bin/pip install -r Tools/requirements-geodata.txt
.venv-geodata/bin/python Tools/import_buildings.py
```

Run `Tools/model_government_buildings.py` through Blender MCP. It builds only the `CSDI_Kowloon` scene, exports `Assets/Models/kowloon-buildings.glb`, and writes the editable `Art/kowloon-buildings.blend`. The game has no Python or Shapely runtime dependency. Static collision meshes use unsplit walls and triangulated roofs, while visible walls repeat the atlas at approximately 6 m × 6.4 m per two-floor tile. Concave footprints and courtyard holes are preserved.

The importer asserts valid geometry, road/park clearance, absence of overlapping ground pieces, complete roof triangulation and landmark/density/height retention. The Godot checks verify material textures, chunk/collision parity and 53 physical roof probes, including the tallest parts:

```sh
./run.command --headless -- --building-check
./run.command --headless --fixed-fps 60 --single-threaded-scene -- --self-test
./run.command --disable-vsync -- --building-review
./run.command --disable-vsync -- --road-review
```

Before images are retained in `evidence/before-government-buildings/`; updated images are in `evidence/building-review/`. Nathan Road and Haiphong street viewpoints are unchanged for comparison. Chatham/Granville viewpoints were moved out of the newly populated footprints, the block views were raised above the taller skyline, and a seventh district view was added. The earlier report `docs/BUILDING_REVIEW.md` describes the superseded rectangular grid.

## Verified result

The final C# build completed with **0 warnings and 0 errors**. `evidence/government-building-self-test.log` records an exit-0 full run: 53 roof probes, all building/material/chunk checks, pavement and park access, 14 junctions / 48 signal approaches, 3,110 bus-sized road clearance queries, camera and audio regressions, 366 m on Haiphong Road and 790 m on Granville Road, then the full 1.08 km service with three stops and 26 passengers. Both side-street drives and the service had no contacts. The deliberate outer-boundary impact remains part of the test.

Review fixes included a 40 cm building-edge margin for signal poles and the small Granville turning setback. The test logger now identifies any contact's position and collider. Seven building views and eight road views are captured with Godot's actual renderer. Godot still sometimes prints ObjectDB/resource-in-use diagnostics on shutdown (the final full test reported one resource); functional checks pass and the process returns 0. The launcher also emitted an editor-only Android SDK setting diagnostic during import. Verbose capture identifies the shutdown resources as the existing looping engine/road/city/music audio streams, not building meshes. These are recorded separately from the successful C# build and game checks.

## Generated facade atlas

`Assets/Textures/building-facades.png` was generated with the built-in imagegen tool. Output is 1,254 × 1,254 pixels; each quadrant is used directly by Blender UVs. The existing generated cafe texture supplies selected street-facing ground floors. Exact new prompt:

> Generate a photorealistic game building facade texture atlas, square 2048 by 2048, for a Hong Kong bus driving simulator. Asset, not a scene illustration. The image must be exactly four equal square panels in a 2 by 2 grid, filling the canvas with no margins, labels, gaps or dividers. Every panel is a perfectly orthographic straight-on facade surface, flat diffuse overcast lighting, no perspective, no sky, no roofs, no ground. Each panel represents 6 metres wide by 6.4 metres tall, with exactly two floors and two evenly spaced window bays per floor. TOP LEFT: older Kowloon off-white small ceramic tile residential facade, dark aluminium windows, slight grime and a few compact window air conditioners. TOP RIGHT: modern dark blue teal glass curtain wall office facade, subtle cloudy reflections, fine metal mullions. BOTTOM LEFT: warm buff stone hotel facade, four neatly recessed dark windows with pale stone sills and understated elegant stone joints. BOTTOM RIGHT: muted sage and dusty rose painted Hong Kong apartment facade, four windows, shallow balcony rails and subtle laundry-free lived-in wear. Each panel should tile cleanly left-to-right and top-to-bottom on its own, with building structure and repeated floor spacing meeting its panel boundaries. High resolution crisp material texture, believable scale, understated colours, no intense highlights or directional shadows. No writing, no logos, no signage, no people, no watermark.


## Follow-up visual polish — 13 September 2026

- Facades now use 6 m × 6.4 m tiles at a consistent world scale. Partial wall and roof-height panels crop the atlas instead of compressing several windows into narrow faces. The same correction applies to 10 m shopfront panels.
- Stone kerbs follow roads and park paths. The data importer fills 223 enclosed pavement gaps of at most 40 m² between padded building polygons, while retaining the park and larger open spaces. This removes both the unpaved patches and their false decorative borders.
- Reduced haze density and brightness restore contrast across the district while retaining atmospheric distance cues.

Rebuilt through Blender MCP and verified in Godot: C# build **0 warnings / 0 errors**, 232,443 sampled facade edges at consistent texture scale, 53 roof collision probes, 223 filled-gap pixel checks, road-marking checks and pavement/park-access checks. `./run.command --headless -- --building-check` runs these checks. `evidence/urban-polish-check.log` records the exit-0 run.

The building geometry and all 131 collision meshes match the pre-polish version exactly; the layout file only gains pavement-patch metadata. Fingerprints are in `evidence/before-urban-polish/collision-fingerprints.json` and `evidence/urban-polish-collision-parity.json`. This pass did not rerun the complete driving service; the earlier full-route result above belongs to the same collision geometry.

Before renders are in `evidence/before-urban-polish/`; the seven building, eight road and seven footpath views are refreshed in their usual review folders. Source backups are in `Art/before-urban-polish/`. The new facade-scale assertion in `Main.BuildingReview.cs` checks imported mesh geometry and UVs, so future Blender edits cannot silently stretch the windows again.


## Cross-Harbour approach clearance

The tunnel extension adds the selected surface approach roads to the existing building exclusion buffers. Original government features and height datums remain intact; approximately 246 m² of derived massing is removed around the new roads, including the previously obstructed Hong Chong Road exit bend. The current layout contains 1,764 visible parts from 1,577 source records, 131 chunks, 723,737 m² of footprint coverage and 228 small pavement patches. See [Cross-Harbour extension](CROSS_HARBOUR.md) for regeneration order and current runtime evidence.

## Street-front detail — 20 September 2026

The street-facing ground floors now alternate five storefront types: the existing cafe plus a new generated bakery/pharmacy/shutter/grocery atlas. Storefronts sit 18 cm inside the original footprint with modeled side reveals, sills and lintels. Upper-floor UV scale and the government layout data remain unchanged. `Tools/model_government_buildings.py` and `Art/kowloon-buildings.blend` contain the updated generation/source; [surface asset notes](REALISM_ASSETS.md) preserve the exact image prompt. This does not add surveyed shop identities or modeled upper-floor window interiors. [Review follow-up and evidence](ASSET_DETAIL_REVIEW.md).

## Island corridor — 20 September 2026

The same Lands Department layer now supplies the island return-loop surroundings. The query envelope is `114.17552394472202,22.27802191879267,114.18542704659008,22.2851185770751` in WGS84, using the parameters above with `orderByFields=OBJECTID` and pagination. A separate count query returned 731; the downloaded records match that count and have unique source IDs. Download time: `2026-09-20T23:41:34.518802+00:00`. Raw response plus query metadata: `Data/island-buildings.geojson`; SHA-256: `7d0aa077cab8befc7a6a7d5a02c5abb7730255d391bad2172604d6b0f4170a51`.

`Data/island-building-layout.json` retains 721 source IDs as 766 visible parts, 209,077 m² of coverage, heights up to 205.5 m, and 80 small pavement-gap patches. Forty-seven source parts need the existing height fallback. The pipeline uses the same upper-envelope and road-clearance rules as Kowloon, clipped to the existing authored island apron. It does not import additional street connections or surveyed coastline. Facades remain generated artwork.

```sh
.venv-geodata/bin/python Tools/import_buildings.py --island --download
# Offline regeneration after the initial download:
.venv-geodata/bin/python Tools/import_buildings.py --island
```

Through Blender MCP, execute the existing model script with `ISLAND=True` in its globals. This selects the isolated `CSDI_Island` scene, `Data/island-building-layout.json`, `Assets/Models/island-buildings.glb` and `Art/island-buildings.blend`. The previous Blender scene is restored in `finally`. Island geometry occupies 48 render/collision chunks. Kowloon files are unchanged by this import. Combined runtime totals are 2,530 parts, 179 chunks, 308 pavement patches and 72 sampled roof collision probes. [Area review and current evidence](AREA_REVIEW.md#implementation-follow-up).


## Expanded island district — 20 September 2026

The later Wan Chai / Causeway Bay pass expands the island query to 2,048 source records and derives 2,180 island parts. The combined scene has 3,944 parts, 279 chunks and 107 roof probes. Source bounds, hash, height fallbacks and the interior-point correction are recorded in [the expansion notes](ISLAND_EXPANSION.md).


## West Kowloon / Sham Shui Po — 7 October 2026

The latest extension adds 6,084 derived building parts from an 11,816-record LandsD extract, clipped to the sourced western land boundary and excluding both earlier Kowloon regions. Original and northern layouts are regenerated only for clearance beside newly connected streets; island massing is retained. Current totals: **17,372 parts, 1,051 visual/collision chunk pairs, 4,895,549 m² of footprint coverage and 2,041 small paving patches**. Four new GLBs reuse the established imagegen facade/shop textures. Exact source hashes, height fallbacks, Blender splits and evidence are in [West Kowloon expansion](WEST_KOWLOON_EXPANSION.md).


## Regional height correction — 11 October 2026

Connected-part base datums now use the combined original, northern and western Kowloon extracts before regional clipping. Duplicate `BuildingCSUID` records join the same group; each region still uses its own footprint and `OBJECTID`. The three source hashes are recorded in every Kowloon layout. Government extracts, flattened terrain and the existing height fallback remain unchanged.

A follow-up fixes regeneration after refreshing just one extract: every region now uses the newest `retrieved_utc` record's `TopHeight` and fallback `Storeys` for each `BuildingCSUID`. The original undated extract uses its recorded 13 September 2026 snapshot date; equal timestamps prefer western, then northern, then original records. The shared connected-part minimum base still includes all three extracts. Rebuild all three layouts after a source refresh, then regenerate any changed building meshes through Blender MCP.

`Tools/check_buildings.py` tests a newer northern snapshot with a revised tower height and a separate missing-height/storeys fallback. It rebuilds all three layouts in an isolated temporary directory and asserts agreement across region boundaries; the shipped government extracts are never edited. Run it with `.venv-geodata/bin/python Tools/check_buildings.py`.

This removes height discrepancies for 26 of the 109 building identities rendered across region boundaries. Ping An Tower's two roof halves now both use 141.5 m; One IGC's use 111.7 m, removing their artificial 2.4 m steps. Heights change for 24 original and 28 northern visible parts. Western massing is geometrically unchanged. All 18,035 world parts, source footprints, road clearances and paving patches are retained. Two small Kowloon Union Church parts have reordered polygon vertices/roof triangles with exactly equal footprints.

Regenerate all three Kowloon layouts together after changing any contributing extract:

```sh
.venv-geodata/bin/python Tools/import_buildings.py
.venv-geodata/bin/python Tools/import_buildings.py --north
.venv-geodata/bin/python Tools/import_buildings.py --west
# Through Blender MCP: Tools/model_government_buildings.py
# Repeat with NORTH=True and WEST=True in the script globals.
```

[Correction evidence and regression checks](GOVERNMENT_MAP_FIXES.md#regional-seams-and-hong-chong-ground--11-october). This remains government-derived massing on flat game terrain, not surveyed absolute roof elevation.

## Building download cache safety — 13 October 2026

The shared downloader now rejects empty/invalid counts, incomplete or duplicate pages, missing persistent identities, malformed polygon coordinates and invalid height/storey inputs before replacing an extract. It accepts repairable source polygons using the builder's existing `make_valid` step. A validated UTF-8 GeoJSON is staged beside the destination and atomically replaced; a failed download, validation, write or replacement preserves the previous cache bytes and removes its temporary file. This applies to island, northern, western, Lai Chi Kok and Kwai Chung refreshes.

`Tools/check_buildings.py` now also exercises successful paginated downloads in all five modes, 17 rejected responses and two interrupted file operations in temporary directories. Its existing regional height checks remain. All six bundled extracts (32,434 features) were replayed through the downloader without changing source data. Fix evidence and commands are in [the cache-safety report](../evidence/building-download-fix-2026-10-13/REPORT.md). No live source refresh or asset regeneration was needed; source geometry, layouts and runtime models are retained.

## Mei Foo / Lai King / Kwai Chung — 13 October 2026

The fifth Kowloon source extract contains 4,690 CSDI building records; the new layout has 3,422 parts, excluding all preceding region rectangles. All five source hashes participate in shared BuildingCSUID base/roof-height reconciliation. Lai Chi Kok becomes 2,795 parts after new road clearance and shared datums; original, north, west and island building/paving arrays remain unchanged. The combined scene has 24,250 parts, 1,842 render/collision chunk pairs and 2,676 paving patches. Three new GLBs split at y=6656 and x=-4864 in Blender coordinates; every file remains below 100 MB. See [source queries, regeneration, model audit and limits](KWAI_CHUNG_EXPANSION.md). The geography uses flat terrain even along real hillside roads.

## Kwai Chung / Tsuen Wan — 14 October 2026

The sixth Kowloon extract contains 7,313 CSDI records and produces 4,996 parts outside prior region rectangles. Shared heights are reconciled across all six extracts; the Kwai Chung seam is regenerated. Other earlier building/paving arrays remain unchanged. Three new isolated Blender exports preserve matching render/collision chunks and reuse the existing facade atlases. The download safety regression now covers Tsuen Wan as its sixth regional mode. See [sources, regeneration, checks and limits](TSUEN_WAN_EXPANSION.md).

## Ting Kau / Sham Tseng — 15 October 2026

The seventh Kowloon extract contains 3,811 CSDI records and produces 2,134 parts outside earlier regional rectangles. Shared heights are reconciled across all seven extracts. Every earlier building array is unchanged; the Tsuen Wan paving geometry is also unchanged despite serialization differences. Blender MCP exports 195 matching render/collision chunks using the existing generated facade/shopfront atlases. The download regression covers seven modes. See [source provenance, regeneration and verification](WEST_COAST_EXPANSION.md).

## Mong Kok clipped components — 18 October 2026

The final simplify/intersect step could return a GeometryCollection containing a valid polygon plus a point, or a MultiPolygon containing a valid polygon and a tiny fragment. Previously the importer discarded the entire result. It now visits every polygon component through the existing helper, retaining the existing 4 m² minimum and original clipping boundary.

Regenerated northern and western layouts preserve every previously shipped building part byte-for-byte and recover **24 parts / 13,129.28 m²** of footprint coverage. Northern Kowloon now has 5,112 parts (+10); western Kowloon has 6,096 (+14). The four reported IDs include Man Kee Mansion's podium (228041), King's Court (263953), Kimberd Court (226983) and MTR Mong Kok Station (82955). All six regional GLBs and both editable Blender sources were rebuilt through Blender MCP. The 231 northern and 413 western spatial chunks remain unchanged. Raw government building caches, road geometry, heights of existing parts and map boundaries are unchanged. Other regions were not regenerated in this scoped repair; the shared fix applies to future regeneration.

`Tools/check_buildings.py` reproduces the missing component before the fix and passes after it. The in-engine check also probes five roof locations across the four reported IDs. Before/after assets and evidence are retained locally in `Art/before-mong-kok-fix-2026-10-18/` and `evidence/mong-kok-fix-2026-10-18/`. [Mong Kok open-space work and final verification](MONG_KOK_OPEN_SPACES.md) describes the companion scenery changes.

## Cullinan West and V Walk podium support — 17 November 2026

The seven Cullinan West tower footprints use source OBJECTIDs 54076, 149593, 203401, 228383, 260821, 268148 and 268379. Their CSDI base datum is 26.9 mPD. The adjoining V Walk podium is source OBJECTID 262652, with a 3.9 mPD base and 28.2 mPD roof. In the local layout datum this places the tower bases and the podium roof at 24.3 m, so the towers rest on the source podium rather than floating above the original ground-level road outlines.

The V Walk upper podium is retained only inside its source footprint and the road-clearance region. Its street-crossing underside is at local y=6.0 m: a 4.2 m low-bus envelope plus 1.8 m clearance. The original Transport Department roads TD_107160 and TD_107055 remain below it without changing their centerlines or geometry. Open-top support pads carry the tower bases; the runtime roof inventory skips these pads because their underside is not an exposed roof.

The related northwest building import preserves the legacy boundary and supplements only the former-water rectangle x=0..550 m, z=-6000..-4800 m. It retains source fragments for Festival Walk, True Light and CityU, while leaving the adjoining x=550..650 m East-Kowloon ownership unchanged. The resulting nine new northwest building chunks are added to the existing manifest inventory; no existing cells outside the audited West/NW boundary cells need rebuilding.

Regenerate the building layouts with the existing government-data importer, then run Tools/model_government_buildings.py with WEST=True and NORTHWEST=True separately in Blender. Rebuild the 3,170-pair package with Tools/split_building_chunks.py. Importer assertions check source datums, tower-to-podium contact, source-footprint coverage, low-bus clearance and road-buffer exclusion. Native roof rays for the seven tower tops and a close-up of the podium connection remain part of the combined scene verification.

The facades and massing remain derived game geometry on flat terrain, not survey-grade 3D reconstructions.
