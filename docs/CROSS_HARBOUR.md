# Cross-Harbour Tunnel extension

The [December direction check](MAP_REVIEW_FIXES.md#free-drive-directions) assigns the southbound free drive to the bore containing `ID_06075` and the northbound return to the bore containing `ID_010882`. **T** still launches from Hung Hom. **M** shows the selected crossing. H3 crosses in the southbound bore, the same legal direction as the free drive; see [bus routes](ROUTES.md).

The 8 October 2026 [government-map corrections](GOVERNMENT_MAP_FIXES.md) supersede the earlier island boundary, flattened elevated-road geometry and exact-metre-scale wording below. Earlier verification records apply to their original snapshots.

The [Gloucester Road correction](MAP_REVIEW_FIXES.md#gloucester-road) fits the descending ramp beside the lower carriageway and adds a three-lane driving regression.

The playable crossing follows the two Transport Department tunnel centrelines at the project's metre scale, from Hung Hom to the Hong Kong Island portal. Following the Wan Chai / Causeway Bay expansion, the full map overview covers **3.14 km east–west × 3.55 km north–south**. Nathan Road's H1 service and its original district data stay intact.

Press **T while stopped** for a cab-view free drive from the Chatham Road approach. Follow the tunnel signs south, use the selected Wan Chai return roads, then take the northbound tube back to Kowloon. **R** restarts the selected service. The same roads can also be reached through the existing street network. There are no passenger stops on the crossing yet.

## Government reference and scale

- Road data: © HKSAR Government / Transport Department, [Road Network (2nd Generation)](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2), [CENTERLINE.kmz](https://static.data.gov.hk/td/road-network-v2/CENTERLINE.kmz).
- [Transport Department tunnel details](https://www.td.gov.hk/en/transport_in_hong_kong/tunnels_and_bridges_n/location_map/index_t.html) describe the Cross-Harbour Tunnel as a dual two-lane connection between Hung Hom and Causeway Bay, approximately 1.9 km long.
- [The current data dictionary](https://static.data.gov.hk/td/road-network-v2/dataspec/rdnet_dataspec.zip), `rdnet_dataspec_kml.pdf`, defines `ELEVATION` as a relative road level: negative values mean underground, positive values mean flyovers. It is **not a height or depth in metres**. `TRAVEL_DIRECTION=3` follows the digitised direction; `1` allows both directions.
- Reuse: [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). Government ownership is acknowledged in this document, the README, data metadata and the HUD; no endorsement is implied.

`Data/cross-harbour-source.geojson` preserves 478 selected original WGS84 features and their source attributes, including the original 49 crossing sections. `Data/cross-harbour.json` contains sampled 3D paths, ground triangles, map bounds and provenance. The original KML altitudes are all zero; they are retained in the source file.

The derived southbound underground alignment is **1,856.8 m** in plan; the northbound alignment is **1,857.5 m**. The original Nathan Road coordinate origin remains `(114.17232° E, 22.2950° N)`, with +X east, −Z north and one unit per metre using the existing local geographic approximation. The crossing is neither compressed nor fitted to an arbitrary game-map size. Four-metre samples interpolate the original polylines; original source IDs remain available for review.

The enclosure also includes the existing 132.3 m southbound approach section and 208.3 m northbound exit section as authored ramps. This lets Salisbury Road remain at ground level above the crossing without steepening the tunnel. Total modeled enclosure lengths, including these ramps, are 1,989.1 m southbound and 2,065.8 m northbound; the government-coded underground alignments retain the 1,856.8 / 1,857.5 m lengths above.

The selected road chains are approximately 2.95 km southbound including the Kowloon approach, 1.44 km around the island return loop, and 3.73 km northbound including the Kowloon exit connection. Shared source sections are rendered only once.

## Authored parts and limits

The tunnel has an authored sinusoidal depth profile reaching **32 m below the district ground plane**, at most a 5.1% grade, and a **5.6 m interior height**. Each tube has a 7.3 m marked carriageway inside a 9.1 m shell; surface approaches are 12 m wide. These dimensions provide playable bus clearance and are not surveyed tunnel cross-sections. The bus follows the floor grade without a suspension or drivetrain simulation.

The island land apron, shoreline, background building blocks, portal frames, lights and signs are simplified scenery. This is a tunnel corridor extension, not a complete reconstruction of Wan Chai or the Hung Hom interchange. Selected surface-road levels are simplified; source travel directions are retained, but intersection turn restrictions have not been imported. No toll transaction, HKeToll equipment or additional traffic service is simulated.

The existing detailed Kowloon terrain mask stays at its original resolution. Only the portal openings are cut out of its ground mesh; deep tunnel sections pass below intact ground. Continuous buffered portal cuts prevent thin ground slivers across the roadway. Flat approach roads share the land collision surface; only the sloped tubes add road collision. The flat asphalt footprint is joined before triangulation to avoid overlapping road strips. Each tube is modeled continuously and resampled uniformly across source-section joins. Floor-triangle normals are asserted to catch folds caused by very short final source segments. Original city boundaries open only where the approach crosses them. Water is clipped around the land so it cannot draw through the shallow entrances. The building importer applies its existing 3.5 m road-clearance margin to the new surface approaches; this removes approximately 246 m² from the former massing, leaving 1,764 visible parts, 131 chunks and 723,737 m² of coverage. Original government building features remain unchanged.

Physics uses Godot 4.6's built-in Jolt engine and its enhanced internal-edge removal for movement queries. The default Godot solver reported false wall contacts at internal triangles of the flat ground on the Hung Hom exit bend; Jolt's native edge filtering resolves that reproducible case. See [Godot's Jolt documentation](https://docs.godotengine.org/en/4.6/tutorials/physics/using_jolt_physics.html). The retained exit-bend drive checks this alongside the tunnel ramps.

## Models and texture

Blender MCP executed `Tools/model_tunnel.py` in its own `Antila_CrossHarbour` scene, restoring the previously active scene afterward. It exports only that scene's selected objects to `Assets/Models/cross-harbour.glb`; the editable source is `Art/cross-harbour.blend`. Asphalt is reused from the existing game. Ceramic walls, raised service ledges, lane lines, lamps, reflectors and portal frames are original models.

Godot's `cross-harbour.glb.import` skips the `RoadSurface` node: the runtime already hides it and excludes it from collision, while the terrain mask supplies the visible approach roads. `Tools/remap_shared_glb_textures.gd` replaces only the albedo texture references for the shared asphalt and pavement materials with the existing `Assets/Textures/` resources; the source GLB and Blender scene remain intact. The same import hook is used by the banyan, street-tree, planter and tactile-paver models. Their embedded image bytes match the canonical PNGs exactly, and their texture import parameters match. The hook leaves imported material parameters unchanged. `--building-check` asserts that RoadSurface is absent and the affected runtime materials share the canonical texture resources.

The built-in imagegen tool generated `Assets/Textures/tunnel-tiles.png`. Exact prompt:

> Use case: photorealistic-natural. Asset type: seamless square albedo texture for a Hong Kong road tunnel wall in a 3D bus driving simulator. Flat orthographic close-up of aged off-white glazed rectangular ceramic tiles, each tile twice as wide as tall, laid in a perfectly regular straight grid. Thin warm gray grout, fine scratches, subtle diffuse road dust and tiny realistic chips, restrained dirt, clean enough to reflect tunnel lighting. Entire image is tile surface, identical even neutral illumination over the image, no directional shadows, no perspective, no edge frame, no signs, no text, no markings, no objects. Seamless repeat on all four edges. Approximately 4 tiles across and 8 rows. High detail photographic material scan, 1024 square.

## Regeneration and verification

The current map uses the reviewed November WGS84 centreline and turn archives. The Kwun Tong town centre importer accepts the Lai Yip Street edition and the installed town centre edition. Rebuild the recreation clearance data, relief, visual backdrops, harbour model and terrain masks before running the engine checks below. [Current regeneration workflow](KWUN_TONG_EXPANSION.md#rebuild-the-town-centre-edition)

```sh
.venv-geodata/bin/python Tools/import_kwun_tong_town.py /path/to/CENTERLINE.kmz --turn-archive /path/to/TURN.kmz
```

```sh
./run.command --headless -- --harbour-check
./run.command --headless --fixed-fps 60 --single-threaded-scene -- --self-test
./run.command --disable-vsync -- --harbour-review
./run.command -- --harbour
```

The original tunnel importer checked source IDs, travel directions, route continuity, tunnel plan lengths, portal clearance, ground beneath the original streets and ground triangulation area. The in-engine check repeats all 3,110 original-road clearance probes, exercises the T and I shortcuts and their map/pause guards, tests chase-camera clearance below both tunnel roofs and runs 8,358 full-bus clearance envelopes across lane centres and road centrelines. It drives the portal ramp, the Kowloon exit bend, both crossing directions, the island loop and the expanded scenic route through the same steering and collision system used by the player. It rejects contacts and departures from the road. The full self-test includes the crossing and the original city and service checks.

Verified on 13 September 2026 with Godot 4.6.2 .NET and a C# build of **0 warnings / 0 errors**:

- `evidence/harbour/check.log`: exit 0; 3,110 original-road probes and 1,887 crossing bus envelopes; map/pause guards and cab shortcut; both tunnel chase cameras; 218 m portal-ramp and 621 m exit-bend drives; 2,933 m southbound, 1,442 m island loop and 3,721 m northbound driven without contacts. Both crossings reach −32 m.
- `evidence/harbour/self-test.log`: exit 0; the same crossing checks plus road paint, 54 building-roof probes, pavement access, audio, map/camera/traffic regressions, 14 signal junctions, physical reverse and the deliberate boundary-impact check. Haiphong Road (366 m), Granville Road (790 m) and the full H1 service (1.08 km, three stops, 26 passengers) all complete without unintended contacts.
- `evidence/harbour/restart.log`: Godot input-event smoke check confirms that `--harbour` starts free drive and the restart action reloads H1.
- `evidence/harbour/review.log`: native OpenGL render completed and saved six views: Hung Hom portal, tunnel interior, island exit, harbour overview, driving cab and full map. These are actual game renders. Native keyboard input was not rechecked because desktop automation reported the Mac locked; shortcut checks used the engine input path.
- The regenerated Blender GLB contains 70 objects and two continuous tube floors, 7.44 MiB. The importer also checks that all original street corridors retain continuous ground after the portal cuts.

The focused/restart runs printed Godot's ObjectDB/resource-in-use shutdown diagnostics while exiting 0. The final full self-test and native render exited 0 without those diagnostics. `evidence/harbour/play.log` records the game left open at the approach. No performance benchmark is claimed.

## Lighting and scenery correction — 20 September 2026

Both complete tube interiors use render layer 2; the directional sun affects layer 1 only, while tube lamps affect layer 2. The ceiling also casts double-sided shadows. This removes direct sunlight inside the tunnel at distances beyond the 170 m shadow range without increasing that range or darkening the outdoor world. The bus and cab change render layers according to their position inside the tube envelope, restoring outdoor lighting on exit. These are render layers, independent of the existing collision layers. The native mechanism is documented in [Godot Light3D.light_cull_mask](https://docs.godotengine.org/en/4.6/classes/class_light3d.html#class-light3d-property-light-cull-mask).

The authored island blocks now reuse the four-style facade atlas at a fixed 6 m × 6.4 m scale, with roof caps. Street lamps and planters follow the return loop, excluding nearby road branches. The island remains simplified authored scenery; this pass does not import additional government features or alter tunnel/road geometry. The cab now displays live speed, gear and door state. See [asset review follow-up](ASSET_DETAIL_REVIEW.md) for current validation and captures.

## Surrounding-area polish — 20 September 2026

The later area pass replaces that placeholder row with 766 derived island building parts from 731 Lands Department records, using the existing CSDI import/model pipeline and facade atlases. [Source, query, hash and regeneration](GOVERNMENT_BUILDINGS.md#island-corridor--20-september-2026). The selected road paths, ramp depths and island land apron are unchanged.

Flat approach asphalt now shares the terrain surface with the original district roads. The original 3 px/m mask remains intact; a second 2 px/m mask supplies the extension asphalt, three-metre paving margins, building pads and north-side promenade. The terrain shader combines coverage before applying the common materials and kerb edging. Original district markings take precedence over overlapping extension centre lines. The old flat GLB asphalt mesh is hidden; sloped tube floors retain their collision.

Blender MCP added concrete exterior walls and roof caps around the four portal approaches, outside the established tube envelope, and frames at all four ends. Exterior materials receive daylight and use triplanar stone mapping. Internal tiles, lighting layers and road-floor geometry remain unchanged. Existing benches, planters and trees dress the corridor; a textured seawall and coping finish the authored rectangular shoreline. Procedural water ripples are attenuated at subpixel scale. These are visual approximations, not a surveyed interchange, seawall or water simulation.

Cladding is omitted where its footprint could intersect the adjacent tube at the converging island portals; the original tiled walls and ceiling remain continuous there. This also keeps the exterior roof caps out of the neighbouring interior.

`CheckHarbour` additionally samples asphalt and both pavement margins at 112 positions along the surface routes and casts 230 interior wall rays near the portals to reject intrusive exterior cladding. The existing clearance, ramp, tube and return-loop driving checks remain active. Before/after evidence and final verification are recorded in [the area follow-up](AREA_REVIEW.md#implementation-follow-up).


## Wan Chai / Causeway Bay streets — 20 September 2026

The island apron is now 2.35 km wide. There are 429 additional government-derived road sections and a fourth, 9.208 km scenic trip. The original 49 road sections, three trips and both tubes keep their existing coordinates. Press I while stopped for island free drive. [Source, regeneration, approximations and verification](ISLAND_EXPANSION.md).

The 13 October Mei Foo / Kwai Chung expansion adds 1,191 connected government road sections and a tenth exploration itinerary, retaining all earlier routes and both tunnel profiles. The expansion increased the loaded bounds to 8.71 × 10.73 km. **B while stopped** enters the current 5.573 km route from the prior Lai Chi Kok endpoint. [Kwai Chung expansion](KWAI_CHUNG_EXPANSION.md)


## Runtime data export — 7 November 2026

Normal play reads `Data/cross-harbour-runtime.json`. It retains every field and provenance value from canonical `Data/cross-harbour.json` except `surface_triangles`, `ground_triangles` and `water_triangles`. Those arrays are used by offline modelling and geodata checks; the game constructs collision from the existing GLB and reads baked terrain masks. The canonical file and the original source attribution remain intact. No additional Python or network dependency is introduced at runtime.

The runtime JSON preserves coordinates and road and route ordering from the canonical object. The Kwun Tong town centre edition uses **6,406,019 bytes** for the runtime file and **45,213,570 bytes** for the authoring file.

```sh
python3 Tools/export_runtime_harbour.py          # regenerate the derivative only
python3 Tools/export_runtime_harbour.py --check  # verify all retained values and exact output
./run.command --headless -- --harbour-data-check
```

`Tools/import_tunnel.py` stages both JSON files alongside its source GeoJSON during normal geodata regeneration. It shares a POSIX publication lock with the standalone exporter and its `--check` mode, so each command reads a single canonical revision. Modelling and existing source checks keep using the canonical file. `--harbour-data-check` compares every retained root value in the engine and rejects missing, changed or extra fields before constructing the world. The full `--self-test` includes this comparison. Ordinary play loads the derivative directly and has no fallback to the full authoring file. After changing canonical harbour data, regenerate the derivative and run these checks alongside the existing geometry/model/terrain regeneration gates. [Concurrent publication check](../evidence/sham-shui-po-waterfront-publication-review-2026-11-28/shared-publication-concurrency.log)

Native loading measurements and final verification are recorded in the [startup-performance follow-up](STARTUP_PERFORMANCE.md#runtime-harbour-data--7-november-2026).
