# Sha Tin District

Select the Free drive card and press **Shift+9** or **F9** to take the double-decker from Tai Wai to Wu Kai Sha and back. The circuit crosses the Shing Mun River, passes Sha Tin town centre, follows the racecourse side of the valley to University Station and crosses to Ma On Shan. Return through Shek Mun along Tai Chung Kiu Road. **M** opens the local GPS, **Enter** shows the itinerary and **Shift+M** opens the regional map.

On a Mac, use **Shift+5** through **Shift+9** on the number row to avoid the system controls on the function keys.

| Key | Start | Turnaround | Out and back |
| --- | --- | --- | ---: |
| Shift+5 or F5 | Sha Tin Centre | Tai Wai via Tsuen Nam Road | 5.53 km |
| Shift+6 or F6 | Fo Tan | Sha Tin Wai via Fo Tan Road | 5.59 km |
| Shift+7 or F7 | University Station | Science Park | 3.72 km |
| Shift+8 or F8 | Ma On Shan | Shek Mun via Wu Kai Sha | 11.54 km |
| Shift+9 or F9 | Tai Wai | Wu Kai Sha via University Station | 23.27 km |

Distances follow the horizontal centreline. The bus takes the left lane and rounds corners, so its odometer will differ. The first four starts also appear on the **Free drive** card. Select a place and press **Enter** to roam without a guide. **=** and **comma** still start the [Lion Rock Tunnel and Sun Tin Wai drives](SHA_TIN_COUNTRYSIDE.md). The three scheduled services are unchanged.

## Extent

The new network covers both banks of the river, Tai Wai, Sha Tin Centre, Sha Tin Wai, Siu Lek Yuen, Shek Mun, Fo Tan, the racecourse, the university, Science Park, Ma On Shan and Wu Kai Sha. It adds 2,191 street sections and 215.173 km to the existing 73 sections in the valley and tunnel approaches. There are 28 joins to the previous roads, 173 deck sections, 161 grade-separated crossings (eight under existing flyovers) and a covered section of the Ma On Shan Bypass.

The selection uses the Home Affairs Department district boundary, bus access records and a continuous round trip from the Che Kung Miu Road roundabout. It includes 1,630 one-way sections and 561 two-way sections. Every addition can be reached and left by a permitted sequence of turns without an immediate U-turn. This excludes disconnected roads, dead ends that require reversing, restricted roads and long tunnel connections into other districts. The map is a driving prototype. It omits many local driveways, minor islands, private roads and outlying links. Widths, grades, signs, lane markings, bridges, paths, trees and façade details are authored. The game does not enforce every traffic restriction.

## Sources and fitting

Map data © HKSAR Government. The district extracts were prepared on 19 December 2026 UTC under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). Their metadata stores request URLs, retrieval times and SHA-256 receipts. Earlier work retains its own dates and licensing notes.

- The [street extract](../Data/sha-tin-district-source.json) contains the [HAD boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0) and [TD road centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10). The paths use native travel order and local metres after 8 cm simplification. TD speed events, prohibitions, permits, vehicle restrictions and 873 prohibited turns are pinned to the same six archive editions used for Sun Tin Wai. The five itineraries are authored sequences of signed road IDs. The bake checks the turns, directions, shared endpoints and reachability in both directions. Routing and road profiles group connected endpoints within 2 cm. For bridge parapets over retained roads, the bake estimates road height from the terrain and uses fitted levels at known joins.
- The [elevation extract](../Data/sha-tin-district-elevation-source.json) uses 80,007 controls from Lands Department contours and ground spot heights served by the [CEDD basemap](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer) in layers 393 and 382. The extended terrain shares the original 32 m grid and local origin. The bake fits roads to the ground and TD relative levels, keeps common intersections level and reserves clearance for the bus. Road profiles use a maximum 8.5% grade. The Hong Kong place names and street geometry are geographic references. Slopes and clearances describe the game.
- The [building extract](../Data/sha-tin-district-building-source.json) uses 7,767 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0). Trimming footprints around roads and water produces 7,786 parts in 436 local groups. The importer groups 448 upper sections with their supporting podiums. Another 22 sections sit on the retained Tai Wai Depot and Riverpark podiums. The earlier Tai Wai and Sun Tin Wai buildings and planting also allow room for the new roads.
- The [landscape](../Data/sha-tin-district-landscape.json) joins the existing Shing Mun channel to the estuary and Tolo Harbour using layers 408 and 411. Layers 517, 409 and 397 supply country parks, 81 recreation parcels and 421 sports outlines, including the Sha Tin Racecourse tracks. A parcel can split into several visible pieces or be hidden by a building. The ground surfaces follow the terrain triangle edges. The new district adds 8,975 street and park trees plus 14,591 hillside trees outside the existing country park woodland.

## In the game

The selector loads the street network and map outline. The first drive loads the larger terrain and scenery extract. The existing world streamer brings road collision shapes in around the bus and loads building groups, planting, lights and pavement details around the camera.

Switching from a stopped service to a guided circuit starts a fresh trip. The GPS draws nearby parts of the route and shoreline, including bends that cross the edge of the screen. The river mesh and map share a closed outline. The map omits the five straight edges where the survey ends.

The [façade shader](../Assets/Materials/sha_tin_facade.gdshader) draws the window rows, shopfronts and roof bands on a single wall face. The collision mesh follows the same footprint. The [street shader](../Assets/Materials/sha_tin_road.gdshader) draws lane markings on the road itself, leaving gaps at junctions. Both shaders use textures already included in the game.

## Rebuild and checks

Use the Python environment from [the geodata requirements](../Tools/requirements-geodata.txt). Run the district importer first. It reads the retained Lion Rock roads, Sun Tin Wai road survey and estate footprints directly. Then rebuild Sun Tin Wai to fit its scenery to the new streets and buildings. This works offline without a previous copy of any of the three outputs.

```sh
python Tools/import_sha_tin_district.py
python Tools/import_sun_tin_wai.py
python Tools/import_sha_tin_district.py --check
python Tools/import_sun_tin_wai.py --check
```

Run `python Tools/test_sha_tin_district.py` to rebuild both areas in a temporary directory with only the source inputs and compare all three files byte for byte. Adding `--td-dir /path/to/archives` to the district check verifies the six original KMZ files and replays the turn, access and speed inventories. Gameplay needs neither the archives nor a network connection.

Run the in-engine checks with Godot 4.6.2 .NET. For MCP use the Godot project launcher and pass the same user arguments after `--`.

| User argument | What to check |
| --- | --- |
| `--sha-tin-district-check` | The Wai’s 42 m upper podium, all 28 joins, grades, 384,517 support and headroom samples across the centreline, lane centres and both sides of the bus, all 161 crossings, cab names and speed postings, the six wheels at each launch, then five full circuits and the bypass with the real bus |
| `--sha-tin-district-drives --circuit=F9` | A single circuit, including the return. Use F5 through F9, or `--circuit=bypass` for the Ma On Shan Bypass and its approaches |
| `--sha-tin-check` | Retained terrain, both Lion Rock directions, station headroom and all six wheel positions on the Sun Tin Wai loop |
| `--map-guides-check` | All 16 starts, 39 guided drives and three services, map switching, restart and resume |
| `--route-check` | Switch from H2 to F9 after a missed stop, verify a fresh trip and drive each service to its terminus |
| `--loading-check` | Cold Po Lam launch, repeated input and a warm service switch |
| `--map-buffer-check` and `--gps-check` | Native map cache, rendering budget, resizing, positioning, labels and the Sha Tin Station ramp at maximum zoom |
| `--sha-tin-district-review` | Native selector, cab, GPS, guides, overview, street and aerial captures in `evidence/sha-tin-district/` |

Run `./run.command --windowed --resolution 1440x900 -- --sha-tin-district-review` on a display that fits the window. The capture uses the current viewport. Compare the current 16-place layout with the [updated picker mockup](tseung-kwan-o-picker/picker.html). The [original 12-place mockup](sha-tin-picker/picker.html) and [screenshot](sha-tin-picker/picker.png) document the earlier layout. Check the bilingual signs, river and harbour edges, racecourse, guide endpoints and map labels in the native captures.
