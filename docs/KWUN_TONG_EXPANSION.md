# Kwun Tong through Kowloon Bay, Ngau Tau Kok and the town centre

For a fresh checkout of the current map, use the [town centre rebuild](#rebuild-the-town-centre-edition).

Press **6** from the Free drive screen or while stopped to start the **Choi Hung → Kowloon Bay → Ngau Tau Kok** free drive. The 3.21 km outbound itinerary starts on Prince Edward Road East and follows Kwun Tong Road to Lai Yip Street, near Ngau Tau Kok. The 2.65 km return turns from Kwun Tong Road onto Lai Yip Street, rejoins Kwun Tong Road and follows Prince Edward Road East back into Choi Hung. The map adds 41 Transport Department sections with signed, ground-level connections. [Transport Department Road Network](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2) · [Published bus corridor](https://www.td.gov.hk/en/traffic_notices/index_id_86546.html)

The routes use the existing playable ground and retain all 7,651 earlier road sections and 20 earlier itineraries. The Home Affairs Department boundary defines the district coverage audit. It contains 14.03 km² including water. The Lai Yip Street edition has 3.33 km² of playable ground within that boundary and 5.43 km of Transport Department centreline, out of 208.70 km in the source. The road archive supplies centrelines, relative levels and directions. The game authors carriageway widths and lane fitting. [Official district boundary](https://data.gov.hk/en-data/dataset/hk-had-json1-hong-kong-administrative-boundaries) · [Bundled boundary](../Data/kwun-tong-district-boundary.geojson)

## Buildings and public space

The corridor includes 316 rendered building parts from 283 active Lands Department records, including footprints around Telford Plaza, Kowloon Bay and Ngau Tau Kok MTR stations, and the East Kowloon Cultural Centre. The compiler clips the surveyed footprints to land and road clearances and keeps the earlier building chunks. Roof heights use source values where available. Facades reuse the game's existing materials. [Lands Department Building dataset](https://data.gov.hk/en-data/dataset/hk-landsd-openmap-landsd-building) · [Bundled building extract](../Data/kwun-tong-buildings-source.geojson)

The Kwun Tong Road Sitting-out Area occupies 1,172.51 m² of surveyed ground beside the return itinerary. Its modeled paving connects to Kwun Tong Road. The game adds one bench and two planters and preserves all 91 earlier public spaces, all sports outlines and their fittings. [CEDD basemap](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer) · [Bundled site survey](../Data/kwun-tong-open-spaces-source.geojson)

## Rebuild and verify the Lai Yip Street edition

Run the commands from the repository root with Python 3.11 or newer and the geodata dependencies. Use the reviewed 19 November 2026 Transport Department archives for both editions. The download URLs serve the current official releases. Match the hashes below when selecting the archives for a replay. [Geodata setup](GOVERNMENT_BUILDINGS.md#rebuild-and-checks)

| Official archive | Reviewed SHA-256 |
| --- | --- |
| [CENTERLINE.kmz](https://static.data.gov.hk/td/road-network-v2/CENTERLINE.kmz) | `ebdc7052bbd07fbc3f6f068012ba8354e62c9f3c21c080d6cd43f334b1169adf` |
| [TURN.kmz](https://static.data.gov.hk/td/road-network-v2/TURN.kmz) | `b6911192e9cfc9c719ec317d3a5c2a7e6db01fc27d751af952546203ac7a9bc4` |

Use a separate workspace for the Lai Yip Street edition. Start with the harbour source, canonical map, runtime map and eastern recreation layout from the combined Wong Tai Sin and Sham Shui Po release at commit `314c73b`, or use a complete reviewed Lai Yip Street snapshot. Use the current tools and the bundled starter survey extracts. The recreation rebuild reads every building layout present, so use the layouts for the selected edition. The road importer checks the retained map, the signed paths and the official turn archive before publishing.

```sh
.venv-geodata/bin/python Tools/import_kwun_tong.py /path/to/CENTERLINE.kmz --turn-archive /path/to/TURN.kmz
.venv-geodata/bin/python Tools/import_buildings.py --kwun-tong-corridor
.venv-geodata/bin/python Tools/import_east_open_spaces.py
.venv-geodata/bin/python Tools/import_wong_tai_sin_relief.py
.venv-geodata/bin/python Tools/check_kwun_tong.py --turn-archive /path/to/TURN.kmz
.venv-geodata/bin/python Tools/check_east_open_spaces.py --bundled
python3 Tools/export_runtime_harbour.py --check
```

Run the harbour and building exporters through Blender MCP in a fresh Blender session. The sports and play-marking model uses the same geometry as the preceding edition. The new plaza uses procedural paving and fixtures from the recreation layout. [Existing model workflow](WONG_TAI_SIN_DISTRICT.md#rebuild-and-verify)

```python
from pathlib import Path

root = Path('/path/to/antlia').resolve()
harbour = root / 'Tools/model_tunnel.py'
exec(compile(harbour.read_text(), str(harbour), 'exec'), {
    '__name__': '__main__', 'ANTILA_ROOT': str(root),
})

buildings = root / 'Tools/model_government_buildings.py'
exec(compile(buildings.read_text(), str(buildings), 'exec'), {
    '__name__': '__main__', 'ANTILA_ROOT': str(root), 'KWUN_TONG': True,
})
```

Pack the building chunks, import the assets in Godot and bake the terrain masks. Run the import again after baking to refresh the PNG textures before checking the packaged masks.

```sh
python3 Tools/split_building_chunks.py
./run.command --headless --editor --import --quit
./run.command --headless -- --bake-terrain
./run.command --headless --editor --import --quit
./run.command --headless --disable-render-loop --fixed-fps 60 -- --terrain-mask-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --kwun-tong-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --east-open-spaces-check
```

The release checked all 11,085 official turn records and replayed the road outputs byte for byte. Godot checked 82 outward and 68 return lane-support samples, then completed both paths without contacts using the packaged building collisions. All three terrain masks matched the regenerated pixels and mip levels. [Corridor source verifier](../Tools/check_kwun_tong.py)

The rebuilt recreation geometry and site records match the Lai Yip Street edition. The metadata records the map revision used for the rebuild. Godot verified 316 connected path and access samples, 4,765 clear fixtures and 149 court colliders across the expanded layout. [Recreation verifier](../Tools/check_east_open_spaces.py)

## Town centre loop

Press **7** from the Free drive screen or while stopped to start the **Kwun Tong Town Centre loop**. It follows Kwun Tong Road past the MTR station, turns at Hoi Yuen Road roundabout and returns to the Ngau Tau Kok road network. The Urban Renewal Authority closed the Yue Man Square and Tung Yan Street carriageways on 28 June 2026 for town centre works. The loop uses the open arterial and return. The Transport Department documents Citybus 78C running from Lai Yip Street via Kwun Tong Road and Hoi Yuen Road. [Urban Renewal Authority traffic changes](https://www.ura.org.hk/en/news-centre/press-releases/20260530) · [Transport Department Citybus 78C routeing](https://www.td.gov.hk/filemanager/en/content_13/Traffic%20Advice_2025.11.14%201622%20Eng.pdf#page=2)

During either the **6** or **7** drive, press **M** for the local map and **Enter** for the full itinerary. A solid line shows the outward carriageway and a dashed line shows the return. Arrows show travel direction, and numbered markers identify the main turns and endpoints.

The added inland ground covers 404,250 m². The build preserves the surveyed coastline and all earlier ground triangles, opens 525 m of the former artificial boundary to join the two areas, and moves the boundary to the new perimeter. CEDD mainland, seawall and water surveys locate the extension on dry land. Six nearby iB1000 ground measurements register 4.6–5.2 m in Hong Kong Principal Datum. The game uses a flat driving surface through the town centre. [Official CEDD basemap](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer) · [Bundled ground survey manifest](../Data/kwun-tong-town-ground-source.manifest.json)

The harbour model uses CEDD mainland, sea-fill and southeastern seawall records to render a visual-only backdrop beyond the playable boundary. The compiler writes `Data/kwun-tong-town-backdrop.json`. [Town centre backdrop compiler](../Tools/import_kwun_tong_town_backdrop.py)

The 2.00 km loop uses 30 signed sections, including 26 new official road records. Its last section rejoins the earlier Kwun Tong Road carriageway. The tool checked the 11,085 official turn restrictions and preserved all 7,692 earlier road records and 21 drive paths. [Town centre source verifier](../Tools/check_kwun_tong_town.py)

The town centre adds 215 building parts from 194 Lands Department records, including Kwun Tong Station, apm and the Grand Central towers. The station keeps its surveyed upper footprint where it spans the carriageway. The game authors a 5.8 m clear underside and fits the supports away from the bus path. The 92 earlier public spaces remain in place. [Lands Department Building dataset](https://data.gov.hk/en-data/dataset/hk-landsd-openmap-landsd-building)

## Rebuild the town centre edition

The town centre importer replays against the Lai Yip Street edition or the installed town centre edition. Use the same reviewed Transport Department centreline and turn archives. After importing the town buildings and refreshing recreation clearance, rebuild the Wong Tai Sin relief and both visual backdrops before running the Blender harbour exporter.

```sh
.venv-geodata/bin/python Tools/import_kwun_tong_town.py /path/to/CENTERLINE.kmz --turn-archive /path/to/TURN.kmz
.venv-geodata/bin/python Tools/import_buildings.py --kwun-tong-town
.venv-geodata/bin/python Tools/import_east_open_spaces.py
.venv-geodata/bin/python Tools/import_wong_tai_sin_relief.py
.venv-geodata/bin/python Tools/import_wong_tai_sin_backdrop.py
.venv-geodata/bin/python Tools/import_kwun_tong_town_backdrop.py
.venv-geodata/bin/python Tools/import_kwun_tong_town_backdrop.py --check
.venv-geodata/bin/python Tools/check_kwun_tong_town.py --turn-archive /path/to/TURN.kmz
.venv-geodata/bin/python Tools/check_east_open_spaces.py --bundled
python3 Tools/export_runtime_harbour.py --check
```

In Blender, run the harbour exporter from the Lai Yip Street workflow above. Use `'KWUN_TONG_TOWN': True` in the building exporter's arguments to generate the town centre asset group. Pack building chunks, import the assets and bake the terrain masks with the same commands. Run the focused loop, mask and recreation tests against the final Godot assets.

```sh
./run.command --headless --disable-render-loop --fixed-fps 60 -- --kwun-tong-town-centre-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --kwun-tong-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --terrain-mask-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --east-open-spaces-check
```

The final Godot run checked 52 lane-support probes, verified the former wall crossing and the station clearance, and drove the loop into retained road TD_101192 without contacts. Both legs of the Lai Yip Street drive completed without contacts on the expanded map. All three terrain masks matched their generated pixels and mip levels.

The recreation regression verified 316 connected path and access samples, 4,765 clear fixtures and 149 court colliders. The 92-site layout geometry matches the Lai Yip Street edition.

The review follow-up corrected the inland view visible beyond the playable wall and added 15 lamps with street-name signs on the new ground. The same chase-camera view also shows the passenger count resetting when switching from service to free drive. Godot verified four dry inland points, two surveyed sea points and a lower station support.

Both road importers recovered from each interrupted publication state and rejected invalid numeric road flags. The recreation importer authenticated the retained sites, rebuilt a corrected Kwun Tong footprint in isolation and kept the source revision in sync during a revision-only refresh.

The second review checked the revised backdrop along the surveyed southeastern seawall with seven inland and four sea probes in Godot. The **6** and **7** checks opened each local guide, switched to the tunnel and back, and finished the signed routes with zero contacts. The road tools reject duplicate JSON fields and invalid flags, and the game’s parity check accepts formatting-only differences. Recreation rebuilds also verify the surveyed approach road IDs and reproduce the published layout when the original survey is restored. [Harbour runtime exporter](../Tools/export_runtime_harbour.py) · [Recreation verifier](../Tools/check_east_open_spaces.py)

## Local release evidence

The release runs stored native captures and logs locally. The route-select views, district maps and cab views are in `evidence/kwun-tong-first-corridor-2026-12-01/` and `evidence/kwun-tong-town-centre-2026-12-01/`. The matched inland views are `kwun-tong-dry-inland-before.png` and `kwun-tong-dry-inland-after.png` in `evidence/kwun-tong-self-review-fixes-2026-12-01/`. The two local maps and the latest seawall view are `kwun-tong-starter-guide.png`, `kwun-tong-town-centre-guide.png` and `kwun-tong-dry-inland-seawall.png` in `evidence/kwun-tong-second-review-2026-12-01/`. The rebuild steps above run the source and engine checks on your checkout.

Data © HKSAR Government / Home Affairs Department / Transport Department / Lands Department / Civil Engineering and Development Department / Leisure and Cultural Services Department. [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions) · [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC)
