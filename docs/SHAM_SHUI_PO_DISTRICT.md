# Sham Shui Po District

This pass adds eight surveyed recreation sites covering 99,077.61 m² between Cheung Sha Wan and Lei Cheng Uk. The modeled inventory rises from 16 to 24 sites with most of their area inside the district. The new parks join the existing road network through authored pedestrian paths and entrances, with 22 additional path and access probes and 125 fixtures. CEDD's iB1000 Site and BuiltStructurePolygon features supply the boundaries and sports outlines. Leisure and Cultural Services Department venue data identifies the public facilities and hard-surface football pitches. [CEDD Basemap](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer) · [LCSD outdoor soccer pitches](https://www.lcsd.gov.hk/clpss/en/webApp/Facility/Details.do?did=9&fcid=8&ftid=3)

| Site | CEDD ID | Surveyed sports outlines |
| --- | --- | --- |
| Sham Shui Po Sports Ground | `1503005043` | Running track, hard-surface mini football pitch, netball court and two basketball courts |
| Cheung Sha Wan Playground | `1503005065` | Two hard-surface football pitches and two basketball courts |
| Po On Road Playground | `1503005082` | Hard-surface football pitch and two basketball courts |
| Lei Cheng Uk Playground | `1502005558` | Hard-surface football pitch |
| Shun Ning Road Recreation Ground | `1503005114` | Basketball court |
| Sheung Li Uk Garden | `1503005140` | Two basketball courts |
| Wing Hong Street Rest Garden | `1503005034` | |
| Han Garden | `1502005649` | |

The 16 sports outlines yield 12 fitted courts and pitches. The Sham Shui Po District Council plan and LCSD venue listing identify the hard mini pitch and netball court next to the track. The netball court uses its surveyed hard surface. Existing building clearance clips the track edge and one court each at Po On Road and Shun Ning Road. Both clipped courts retain their usable hard surface. [Sports Ground plan](https://www.districtcouncils.gov.hk/ssp/doc/2016_2019/sc/committee_meetings_doc/DFC/16249/SSP_DFC_2019_05_TC.pdf) · [LCSD Sports Ground](https://www.lcsd.gov.hk/clpss/en/webApp/Facility/Details.do?did=9&ftid=38)

The same in-game cameras show the new track, courts, paving and planting in the existing street blocks. [Sports Ground before](../evidence/sham-shui-po-2026-11-25/before-sham-shui-po-sports-ground.png) · [Sports Ground after](../evidence/sham-shui-po-2026-11-25/sham-shui-po-sports-ground.png) · [Cheung Sha Wan](../evidence/sham-shui-po-2026-11-25/cheung-sha-wan-recreation.png) · [Lei Cheng Uk](../evidence/sham-shui-po-2026-11-25/lei-cheng-uk-recreation.png)

## District coverage before the waterfront extension

The Home Affairs Department boundary covers 10.854 km² including water. The modeled ground overlaps 8.039 km² of that boundary. The CEDD 1:100,000 mainland polygon covers 9.401 km² inside it, with 1.366 km² beyond the game's ground. Most of the mainland gap is one connected area southwest of the existing map edge, around Stonecutters Island and the container port. [Official district boundary](https://data.gov.hk/en-data/dataset/hk-had-json1-hong-kong-administrative-boundaries) · [CEDD coastline dataset](https://portal.csdi.gov.hk/csdi-webpage/dataset/cedd_rcd_1636520962284_7237) · [District coverage map](../evidence/sham-shui-po-2026-11-25/district-coverage.png)

The bundled road source has 1,295 Transport Department sections and 114.283 km of its pinned centrelines within the district. A comparison with the reviewed November WGS84 archive identifies 228 unmodeled relative-level-zero sections covering 19.045 km. The larger named gaps include Hing Wah Street West, Ching Cheung Road, Lung Cheung Road, Lai Po Road, Lung Kui Road and Ngong Shung Road. [Transport Department road network](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2)

## Waterfront and Stonecutters Island

The waterfront extension adds 1.381 km² south of the former Lai Chi Kok map cut. Four active Lands Department iB1000 sea polygons published through the CEDD Basemap define the detailed dry-land outline. The extension fills 1.366 km² within the Home Affairs Department district boundary and adds 14,505 m² of surveyed dry land around the public roads outside the boundary. That area includes 4,659 m² of dry ground inside the roundabout and between the approaches. CEDD's independent high-water and seawall lines corroborate the marine edge. [iB1000 sea polygons](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/411) · [High-water and seawall lines](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/390)

Press **Z** from route select or while stopped for the 2.395 km Stonecutters Island return loop. Its 31 directed Transport Department sections include 27 new road records. The drive starts on Lai Po Road, follows Hing Wah Street West through the first Stonecutters roundabout and rejoins the modeled network on Lin Cheung Road. The government diversion routes establish public connections along this corridor. Road widths, junction transitions, road heights and seawall heights are authored. [Transport Department bus diversion table](https://www.td.gov.hk/filemanager/en/content_13/Marathon2025BusDiversioneng2.pdf) · [Government traffic arrangements](https://www.info.gov.hk/gia/general/202610/06/P2026100600563.htm)

The map now overlaps 9.405 km² of the district boundary and contains 1,311 road sections with centrelines inside the district. The source check verifies 9.046 km of surveyed shoreline, the 683 m join to the previous ground and the preserved 7,606 road records and 17 earlier drives. It also checks the exact waterfront roads, itinerary, collision walls and water geometry. The audit identifies another 212 unmodeled relative-level-zero sections covering 17.773 km. [Official data verification](../evidence/sham-shui-po-waterfront-rebuild-review-2026-11-27/official-archive-audit.log)

The Godot check drove the complete Stonecutters loop without contacts and verified 62 lane-support probes. Ground and collision checks cover both dry pockets, two crossings of the former map edge and a charted seawall. The check also verifies that the imported water mesh covers all three sea probes and that the water remains collision-free. The expanded map fits its shortcuts across two lines with either Noto Sans or the DejaVu Sans fallback. [Drive, ground and water checks](../evidence/sham-shui-po-waterfront-rebuild-review-2026-11-27/engine-waterfront.log) · [Route select](../evidence/sham-shui-po-waterfront-review-2026-11-27/menu-noto.png) · [Map with DejaVu Sans](../evidence/sham-shui-po-waterfront-review-2026-11-27/map-dejavu.png)

Matched in-game cameras show the survey coastline and the restored ground at the public roundabout and the approaches. [Waterfront before the extension](../evidence/sham-shui-po-waterfront-2026-11-26/before-stonecutters-overview.png) · [Waterfront after](../evidence/sham-shui-po-waterfront-review-2026-11-27/stonecutters-overview.png) · [Hing Wah Street West](../evidence/sham-shui-po-waterfront-review-2026-11-27/hing-wah-west-seam.png) · [Roundabout before correction](../evidence/sham-shui-po-waterfront-2026-11-26/stonecutters-roundabout.png) · [Roundabout after correction](../evidence/sham-shui-po-waterfront-review-2026-11-27/stonecutters-roundabout.png)

## Rebuild and verify

Run the following from the repository root with the geodata dependencies installed. The waterfront mode verifies the official district boundary, the bundled shoreline and the full Transport Department source records for the new roads. The compiler and district audit check the official CEDD comparison URL alongside the archived response and feature digests. The importer stages all three road files together and restores the earlier files if a replacement fails. Retrying the same command can finish an interrupted upgrade from the pre-waterfront map or from the original reviewed waterfront revision to the corrected one. The relief compiler refreshes its recorded clearance inputs after the ground and road changes. [Reviewed WGS84 archives](DIAMOND_HILL_EXPANSION.md) · [Rollback check](../evidence/sham-shui-po-waterfront-rebuild-review-2026-11-27/official-publication-rollback.log) · [Revision retry checks](../evidence/sham-shui-po-waterfront-publication-review-2026-11-28/reviewed-revision-replay.log) · [CEDD importer replay](../evidence/sham-shui-po-waterfront-publication-review-2026-11-28/full-replay-proof.log)

The recreation importer and bundled check recognize the approved release from the installed survey and clearance inputs. Fetching the same survey again updates the recorded dates and file digests while preserving all 4,752 fixtures and the approved layout. If the approved layout is missing, or if a rebuilt layout differs with the same inputs, restore the approved recreation file before refreshing. The importer uses the same road clearance geometry as a full rebuild when checking sharp corners. [Recreation cache checks](../evidence/sham-shui-po-waterfront-rebuild-review-2026-11-27/recreation-cache-regression.log) · [Survey refresh replay](../evidence/sham-shui-po-waterfront-publication-review-2026-11-28/recreation-review-main-retrieval.log)

Use these commands with the original waterfront edition. The combined map with the later Diamond Hill and Choi Hung connections uses its own rebuild workflow. [Combined map rebuild](WONG_TAI_SIN_DISTRICT.md#rebuild-the-combined-map)

```sh
.venv-geodata/bin/python Tools/import_tunnel.py /path/to/CENTERLINE.kmz --sham-shui-po-waterfront
.venv-geodata/bin/python Tools/import_east_open_spaces.py
.venv-geodata/bin/python Tools/import_wong_tai_sin_relief.py
.venv-geodata/bin/python Tools/check_east_open_spaces.py --bundled
.venv-geodata/bin/python Tools/check_sham_shui_po_district.py --centerline-archive /path/to/CENTERLINE.kmz --turn-archive /path/to/TURN.kmz
```

Run the harbour block in a fresh Blender MCP session to update the ground, water and collision models. Use the East Kowloon recreation block when rebuilding the shared recreation model from source. Then bake and check the Godot masks. [Blender MCP commands](WONG_TAI_SIN_DISTRICT.md#rebuild-and-verify)

```sh
./run.command --headless -- --bake-terrain
./run.command --headless --disable-render-loop --fixed-fps 60 -- --terrain-mask-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --sham-shui-po-waterfront-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --east-open-spaces-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --northwest-check
```

Pass a checkout of the preceding 88-site edition after `--bundled` to compare the recreation layouts, source records and fixtures across the waterfront change. The check matched 88 sites, 204 sports outlines, 4,752 fixtures and 151,011 paving triangles. Pass its `Data` directory to the district checker with `--baseline-data` to compare the earlier ground, road records and drives. [Recreation preservation](../evidence/sham-shui-po-waterfront-rebuild-review-2026-11-27/recreation-bundled-current.log) · [Earlier district audit](../evidence/sham-shui-po-2026-11-25/final-district-coverage-audit.log)

Godot verified 308 connected path and access samples, 4,752 clear fixtures and 149 sports colliders in the combined layout. All three terrain masks match their regenerated pixels and mip levels. [In-game recreation check](../evidence/sham-shui-po-waterfront-review-2026-11-27/engine-recreation.log) · [Terrain mask check](../evidence/sham-shui-po-waterfront-rebuild-review-2026-11-27/engine-terrain-masks.log)

The focused N check verified the shortcut, 321 lane-support probes and a 2,905 m drive through Cheung Sha Wan to Lai Chi Kok with zero contacts. The standard northwest command also runs a whole-map road clearance sweep. [Focused drive](../evidence/sham-shui-po-2026-11-25/engine-northwest-focused.log)

Data © HKSAR Government / Home Affairs Department / Transport Department / Civil Engineering and Development Department / Leisure and Cultural Services Department. [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions) · [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC)
