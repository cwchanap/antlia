# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Antila is a single-scene Godot 4.6 **.NET / C#** bus-driving prototype covering Kowloon, Hong Kong Island, Sha Tin, Sai Kung, Tai Po, Tsuen Wan and Tuen Mun. Hong Kong government open data supplies road alignments, terrain controls, building outlines, bus routes and stops. The game estimates grades and generates the scenery. See `README.md` for the player-facing description and `docs/PLAN.md` for scope.

## Build, run, verify

```sh
./run.command                  # dotnet build → Godot asset import → launch
./run.command --headless --fixed-fps 60 --single-threaded-scene -- --self-test    # full in-engine check suite; nonzero exit on failure
./run.command -- --capture                 # render evidence PNGs, then exit
```

Keep `--fixed-fps 60` on test runs; without it the physics drives run in real time. Add `--shard=core|harbour|shatin|tko|saikung|taipo|island|tsuenwan|tuenmun` to `--self-test` to run one part. CI runs all nine in parallel on pushes to `main`, and only `core` on pull requests.

`run.command` uses `GODOT_BIN`, defaulting to `/Applications/Godot_mono.app/Contents/MacOS/Godot`. **The plain `godot` on PATH is a non-Mono build and will not work.** Args after `--` are Godot *user* args, read via `OS.GetCmdlineUserArgs()`.

Godot user args (all defined in `Main._Ready`):

| Flag | Effect |
| --- | --- |
| `--loading-check` | Exercise cold map previews, first-drive loading, repeated input and warm service switching |
| `--surface-check` | Early terrain-image budget, world-space coverage and shared-box geometry checks, before constructing the world |
| `--sparse-recreation-bake` | Regenerate the compact recreation atlas, lookup, native-LOD helper and hashed metadata from bundled source data |
| `--sparse-recreation-check` | Exact source/page round-trip and native filtering checks, including seams, mip transitions and oblique views; requires the native renderer |
| `--harbour-rg8-bake` | Derive the lossless two-channel harbour texture and hashed metadata from the canonical RGB8 PNG; rejects nonzero blue data |
| `--harbour-rg8-check` | Compare the production RG8 resource with the imported RGB texture across mip transitions and oblique views; requires the native renderer |
| `--streaming-check` | Building residency, background approach, eviction, real collision and teleport/return checks |
| `--streaming-loader-check` | Isolated failed-load token cleanup and repaired-asset retry regression |
| `--map-buffer-check` | HUD map geometry, native render-buffer budget and 2× resize refresh; requires the native renderer, not headless |
| `--self-test` | Everything: terrain and HUD map checks, building streaming, markings, footpaths, audio, regressions, signals, harbour drives, the route checks, the vehicle checks, then a physically driven 1.08 km of the Nathan Road corridor. `--shard=harbour`, `shatin`, `tko`, `saikung`, `taipo`, `island`, `tsuenwan` or `tuenmun` runs only those drives and their checks; `--shard=core` runs the rest |
| `--route-data-check` | Check the road directions, lane arrows, lane lines and the speed limit in every lane, and assemble and dry-drive every bus route, from JSON alone (no binary assets), then quit |
| `--route-check` | Route data, every route's stops, menu/briefing/results flow, in-place restart, missed and abandoned trips, each vehicle over a low road edge, the bus's tilt where a raised road ends, then KMB 281 driven terminus to terminus; `--route=<number>` or `--route=all` drives others |
| `--vehicle-check` | Each drivable vehicle: speed/steering curves, picker keys and tiles, collision box, a short drive, chase and cab cameras, stop-line distance, a 180 km/h private car run over a crest on the Ma On Shan Bypass, and bus doors/seats/blinds after switching back; also part of `--self-test` |
| `--taxi-check` | The taxi fare table, tips and destinations, then a shift played in the engine; also part of `--self-test`. See `docs/TAXI.md` |
| `--vehicle-capture` | Save the vehicle picker and each vehicle's chase and cab views to `evidence/vehicles/`, then quit |
| `--ui-capture` | Save every screen and HUD state (main page to results, prompts, pause) to `evidence/ui/`, then quit. The menu screens are saved before the world is built, so they appear even without the binary assets; drive states are staged, not driven. Requires the native renderer |
| `--kowloon-districts-check` | The roads completing Yau Tsim Mong, Kowloon City and Sham Shui Po, streets over underpasses, tunnel bores and city ground openings; the full self-test runs the same in its `shatin` shard |
| `--sha-tin-profiles-bake` | Write the game heights of the retained Tai Wai roads to `Data/sha-tin-road-profiles.json`, which `import_sha_tin_district.py` reads; needed after a change to the Lion Rock or Sun Tin Wai roads |
| `--sha-tin-check` / `--sha-tin-district-check` / `--sai-kung-check` / `--tai-po-check` / `--tsuen-wan-district-check` / `--tuen-mun-check` | Terrain, water, seated buildings, the city edge and the Lion Rock and Sun Tin Wai drives / roads, tunnels, crossings, circuits and tunnel runs of Sha Tin District / the same for Sai Kung District / the same for Tai Po District / the same for Tsuen Wan District, with its three big bridges and the older buildings on its slopes / the same for Tuen Mun District, with its undersea tunnel |
| `--sha-tin-district-drives --circuit=<name>` | Only that drive: `F5` to `F9`, `bypass`, `tates-cairn`, `tsing-sha`, `shing-mun`, `tolo` or `forks` (`--sai-kung-drives` takes `F1` to `F4`, `sai_kung_town`, `hkust`, `pak_tam_chung`, `pak_sha_wan`, `westbound`, `links`, `tseung-kwan-o-tunnel`, `lam-tin`, `forks` or `on-yu`; `--tai-po-drives` takes `tai_po_market`, `tai_mei_tuk`, `tai_wo` or `pak_shek_kok`; `--tsuen-wan-district-drives` takes `route_twisk`, `tai_lam`, `tsing_lung_tau`, `sunny_bay`, or a group of [scripted drives](docs/TSUEN_WAN_DISTRICT.md#checks); `--tuen-mun-drives` takes `tuen_mun`, `lam_tei`, `ferry_pier` or `chek_lap_kok`, or a group of [its own](docs/TUEN_MUN.md#checks)) |
| `--hong-kong-island-check` / `--hong-kong-island-review` | Island joins, clearance, street names, speed limits, maps, six circuits and 106 local, ramp and tunnel drives / rendered selector, maps and scenery under `evidence/hong-kong-island/` |
| `--hong-kong-island-drives --circuit=<name>` | Run one island circuit or group of drives. Use `streets` for lanes, `western` or `eastern` for the harbour crossings and `bypass` for Central–Wan Chai. See [island checks](docs/HONG_KONG_ISLAND.md#checks) |
| `--road-check` / `--footpath-check` / `--building-check` / `--signal-check` | Early-exit subsets of the same `RunChecks` cascade — cheapest first |
| `--capture`, `--signal-capture`, `--audio-review`, `--route-capture` | Save rendered/recorded evidence, then quit |
| `--building-review`, `--footpath-review`, `--road-review` | Scenery capture sets; add `--before` to write `before-*` filenames |

There is no unit-test framework. `RunChecks` in `Scripts/Main.cs` **is** the test suite: it drives the real `BusController` through the real physics world and throws on failure. Add new checks there (or in the matching `Main.*.cs` partial) rather than introducing a test project. Checks print `ANTILA_*`-prefixed markers; `ANTILA_SELF_TEST_FAILED` accompanies exit code 1.

`python3 Tools/generate_audio.py --check-review` validates the recorded audio mix outside the engine.

## Architecture

**The scene is built entirely in code.** `Main.tscn` is a bare `Node3D` with one script attached; there are no other `.tscn` files, no editor-authored nodes, and no `[Export]` inspector wiring. `Main._Ready()` prepares the main page on a fresh launch. `Main.Loading.cs` advances `BuildWorld()` between rendered frames after confirmation. Direct launches and world checks consume the same steps synchronously.

```
RoadMap → LoadHarbourMap → LoadShaTinMap → LoadRoutes → LoadFreeDriveStarts
→ Hud and menu screens on a fresh launch
→ PrepareParkEntrances → BuildEnvironment → BuildShaTinCountryside → BuildGovernmentBuildings
→ BuildMongKokOpenSpaces → BuildHarbourScenery → BuildStreet
→ BuildNeighborhoods → BuildTrafficLights → BuildStops → BuildRoads → BuildRoadDetails
→ BuildFootpaths → FinishStreetMeshes → BuildCityWalks → BusController → Camera → BuildCab
→ selected drive and local building detail
```

Later stages read state accumulated by earlier ones (`_lots`, `_pavementPatches`, `_paint`, the terrain mask), so reordering these calls breaks placement. `FinishStreetMeshes` commits the batched `SurfaceTool` road paint — geometry added to `_paint` after it is lost.

`Main` is one `partial class` split by feature, all in `Scripts/`:

- `Main.cs` — lifecycle, terrain/street/neighborhood construction, camera, service progression, captures, `RunChecks`
- `Main.BuildingStreaming.cs` / `Main.BuildingStreamingChecks.cs` — building chunk residency and its loader/streaming regressions
- `Main.MapChecks.cs` — HUD map geometry and native render-buffer/resize checks
- `Main.Screens.cs` — the one screen state (`AppScreen`, plus `Paused` and `MapOpen` over a drive), moving between screens, pause and results keys
- `Main.Routes.cs` — `ServiceRoute`, the `Data/bus-routes.json` catalog, progress tracking, starting and finishing a service
- `Main.RouteMenu.cs` — route search, area and length filters, card and stop paging, route list and briefing input
- `Main.RouteBuild.cs` — `LoadLine` (road sections to route line, kerbside lane fitting) and stop construction (shelter or pole)
- `Main.RouteChecks.cs` — `CheckRouteData`, `CheckRoutes`, the scripted `DriveRoute` test driver and route captures
- `Main.StatsChecks.cs` — trip log and stats board checks, part of the menu checks
- `Main.Signals.cs` — `TrafficSignal`, `SignalAspect`, 42 approaches across 14 junctions
- `Main.DriveDirections.cs` — the legal direction of every road section (`RoadWays`), which the guided drives, lane paint, lights and maps read
- `Main.OneWayArrows.cs` — lane arrows on the one-way streets outside the Nathan Road map; `Hud.OneWayArrows.cs` draws those of the corner and local maps
- `Main.Vehicles.cs` — the session's vehicle pick, the picker's keys and clicks, vehicle checks and captures; `Hud.Vehicles.cs` draws the vehicle tiles
- `Main.Taxi.cs` — taxi shifts: the fare record, meter, destinations, pick-up and drop-off; `Main.TaxiChecks.cs` checks them and `Hud.Taxi.cs` draws their card, meter and pin
- `Main.RoadDetails.cs`, `Main.Footpaths.cs`, `Main.BuildingReview.cs`, `Main.AudioReview.cs`
- `Main.OpenSpaces.cs` — government-bounded Mong Kok recreation surfaces, furniture and checks
- `Main.ShaTinTerrain.cs`, `Main.ShaTinLandscape.cs`, `Main.CityJoin.cs` — the district terrain grid, its water and country parks, and the edge where the flat city meets it
- `Main.DistrictLanes.cs` — the lanes of a district road from its width, and where its edges run on, narrow or splay at a joint (`DistrictTapers`, which the street meshes, kerbs, walls, arrows, bus lines and guided drives read)
- `Main.ShaTinDistrict*.cs`, `Main.ShaTinBores.cs`, `Main.TseungKwanO.cs`, `Main.KowloonDistricts.cs`, `Main.TsuenWanDistrict.cs`, `Main.TuenMun.cs` — the district road packages: streets, verges, tunnels and cuts, scenery, guided circuits, checks and review captures

Standalone types: `RoadMap` (plain C# class, not a Node), `RoutePath` (a service line: points, lanes, streets, turns, projection), `VehicleProfile` (the drivable vehicle table, see `docs/VEHICLES.md`), `BusController : CharacterBody3D` (one body for every vehicle: `Apply` swaps model, wheels, doors, collision box, audio and camera offsets; `VehicleProfile.Doors` and `.Cockpit` gate those features, which only the bus has; `Coach` is the fitted double-decker, which carries the blinds, seats and lamps), `Hud : Control` (partial, custom drawn on a 1440×900 canvas; `Hud.RouteSelect.cs` draws the route list and its search box, `Hud.Routes.cs` the briefing and loading screen, `Hud.FreeDrive.cs` the free drive picker, `Hud.Driving.cs` the corner cards and prompts of the drive; `Hud.MapGeometry.cs` simplifies and culls HUD map road backgrounds without changing road or physics authority), `TestDriver` (plain C# class that steers the Sai Kung test drives: a lane follower on open road, and a search for a line through bends that keeps every wheel on the paving and the body off the walls).

The main page, lobby, config, stats, pause and results are Godot controls built in code, one `UiScreen` subclass per file (`MainScreen.cs`, `LobbyScreen.cs`, `ConfigScreen.cs`, `StatsScreen.cs` with its taxi tab in `StatsScreen.Taxi.cs`, `PauseScreen.cs`, `ResultsScreen.cs`), sharing the theme, fonts and icons in `UiKit.cs`. Each shows itself from `Main.Screen`. `Settings.cs` holds volume, fullscreen and starting camera in `user://settings.cfg`; runs with any user flag neither read nor write it. `TripLog.cs` does the same for finished trips in `user://trips.json`. Icons are Lucide SVGs in `Assets/Icons/`, read as text at run time; copy only the ones used. Each needs an `importer="keep"` sidecar, or exports leave it out.

`LoadRoutes` runs after the harbour and Sha Tin road alignments are ready. It reads the catalog and builds only the selected route's line; `LoadLine` builds others when first selected (the world build also loads the routes on Nathan Road, whose bays break the lane paint), and `BuildStops` puts a route's shelters and queues out when its drive starts. `BuildTrafficLights` runs first so bays can keep off stop lines. Decorative scenery keeps out of the fixed `SceneryStopReservations` sites (stop sites of the earlier fictional services that the seeded scenery and baked terrain masks depend on), so changing routes moves no scenery; `ClearOfServiceStops` covers the live bays for walkers and checks. Trip progress follows the bus from its last position (`Track`), because routes cross their own roads — do not replace it with a whole-line nearest-point lookup. `Route` is the active service; HUD guidance, stop logic and the map read it rather than `Map`. See `docs/ROUTES.md`.

**`RoadMap`** is the geometric authority. It parses `Data/nathan-road.json` at construction, joins same-name segments into polylines, and exposes the queries the rest of the build depends on: `At(distance, lane)`, `Forward`/`Heading`, `Project(position)`, `CanPaintLane`, `ClearOfRoads`, `LotClear`, `NearSideRoad`. It also generates the three-channel terrain surface mask (asphalt / paving / park) at 3 px per metre, consumed by `Assets/Materials/terrain.gdshader`. One blended terrain surface replaces stacked road meshes — do not add coplanar road geometry. The hills, water and coast outside the older city are baked offline into one shared 32 m grid (`Data/district-terrain.json`, `district-landscape.json`); the retained city ground stays flat at zero.

**Coordinates:** +X east, **−Z north**, 1 world unit = 1 metre, ground plane at Y = 0. Route positions are expressed as a distance along the Nathan Road corridor (or a `RoutePath`) plus a signed lane offset, negative to the left (the corridor's northbound driving lane is −7.3).

**Physics layers:** layer 1 = world/static, layer 2 = bus. Layers 3 (`BusController.GradeSurface`: every road strip with a surface of its own) and 4 (`GroundSurface`: the flat city ground and the hills) mark, on top of layer 1, what sets a vehicle's tilt and whose low edges it rides over. The bus is a kinematic `CharacterBody3D` with a bicycle steering model — no suspension or drivetrain sim.

`BusController` reports to `Main` through the `Notify` and `Moved` callbacks rather than signals, and exposes `AutomaticTest` / `TestThrottle` / `TestBrake` / `TestSteer` so checks can drive it physically. Input actions are registered programmatically in `Main.RegisterInput()`, not in `project.godot`.

Rendering is **GL Compatibility**, so avoid Forward+/Vulkan-only features.

`QuitGame()` forces `GC.Collect()` + `WaitForPendingFinalizers()` before `GetTree().Quit()`. This is a deliberate workaround for Godot 4.6 tearing down instance bindings while C# wrappers are still live — keep it.

## DVC asset workflow

Follow [docs/DVC.md](docs/DVC.md) for uv setup and Drive access. On a clean clone with DVC pointers run `dvc status`, then `dvc pull -j 4` before Godot import. In a development checkout inspect Git and DVC status and preserve pending binary edits before restoring. Never automate forced restores or remote garbage collection.

Use explicit binary targets for GLB, PNG, RES, WAV, OGG, MP3, compressed survey data and editable Blender files. Keep Godot sidecars, scenes, shaders, scripts and uncompressed JSON/GeoJSON in Git. Never add mixed directories or licensed passenger content to DVC. Review autostaged pointers and ignore rules, and run `dvc push -j 4` before pushing pointer updates to GitHub.

## Asset and data pipeline

The game ships fully offline with **no Python, Shapely or network dependency at runtime**. Tools are regeneration-only:

- `Tools/import_map.py` (stdlib only) — TD `CENTERLINE.kmz` → `Data/roads.geojson` + `Data/nathan-road.json`
- `Tools/import_bus_routes.py` (stdlib only) — TD bus stops and route lines → `Data/bus-routes.json` + `Data/bus-routes/*.json`; a new route is one line in its `ROUTES` list
- `Tools/import_buildings.py` — needs `.venv-geodata` (`uv venv .venv-geodata && uv pip install --python .venv-geodata/bin/python -r Tools/requirements-geodata.txt`); CSDI footprints → `Data/building-layout.json`
- `Tools/fetch_district_survey.py` — with `fetch_kowloon_survey.py`, `fetch_tsuen_wan_survey.py`, `fetch_tuen_mun_survey.py`, `fetch_tai_po_survey.py` and `measure_road_widths.py`, the only district tools that need the network; downloads the pinned Sha Tin, Sai Kung, Tai Po, elevation and landscape extracts (`--td-dir` holds the six TD route archives)
- `Tools/measure_road_widths.py` — runs after it; the widths of Sha Tin's and Tai Po's roads on the 1:1000 map → `Data/sha-tin-road-widths.json`, `tai-po-road-widths.json`
- `Tools/fetch_tai_po_survey.py` — the deck heights and the two rivers of Tai Po → `Data/tai-po-survey-source.json`. The land of every district reads it, so a new extract means baking all of them
- `Tools/import_sha_tin_district.py` → `Tools/import_sai_kung.py` → `Tools/import_tai_po.py` → `Tools/import_hong_kong_island.py` → `Tools/import_kowloon_districts.py` → `Tools/import_tsuen_wan.py` → `Tools/import_tuen_mun.py` → `Tools/import_district_terrain.py` → `Tools/import_sun_tin_wai.py` (run in this order, offline, geodata environment, `--check` to compare) — the roads and scenery of the districts, each joining the ones before it, then the shared terrain, water, coast and country parks (`Data/district-terrain.json`, `district-landscape.json`), then Sun Tin Wai. Helpers: `district_network.py`, `district_ground.py` (the land, and the pinned hash of every extract), `district_scenery.py`, `district_widths.py` (one width per section from the measurements), `district_motorways.py` (even motorways and flyovers at their surveyed height). Tests: `python Tools/test_districts.py`
- `Tools/fetch_kowloon_survey.py` → `Tools/import_kowloon_districts.py` — the same pair for what Yau Tsim Mong, Kowloon City and Sham Shui Po lacked (`Data/kowloon-districts*.json`). These districts are flat: see `docs/KOWLOON_DISTRICTS.md`
- `Tools/fetch_tsuen_wan_survey.py` → `Tools/import_tsuen_wan.py` — one extract, two packages: the hills, coast and bridges on the terrain (`Data/tsuen-wan-district*.json`), and the streets among the flat older town (`Data/tsuen-wan-town*.json`), which also hold the four guided drives. Files named `tsuen-wan-*` without `district` or `town` are the older town. The Sha Tin and Tai Po importers and the terrain read the extract too, so a new extract means baking all of them: see `docs/TSUEN_WAN_DISTRICT.md`
- `Tools/fetch_tuen_mun_survey.py` → `Tools/import_tuen_mun.py` — the same pair for Tuen Mun District (`Data/tuen-mun*.json`), all of it on the terrain. The Tsuen Wan importer and the terrain read its extract too: see `docs/TUEN_MUN.md`
- `Tools/import_open_spaces.py` — same geodata environment; selected iB1000 sites/sports → `Data/mong-kok-open-spaces.json`; source boundaries, authored planting/fittings
- `Tools/model_*.py` / `import_passengers.py` — run **through Blender MCP**, not `python3`. Each creates its own isolated Blender scene, exports only its own objects to `Assets/Models/*.glb`, and restores the user's previous scene. Preserve that isolation in any new modeling script.

`Art/` holds editable `.blend` sources and is `.gdignore`d so Godot does not import them. `Art/Passengers/`, `Art/passengers.blend` and `Assets/Models/passenger_*` are git-excluded: the Renderpeople license permits game use but not asset redistribution.

Data files carry provenance (source URL, download timestamp, SHA-256, origin). Regenerating data means updating attribution in `README.md`, the relevant `docs/*.md` and the in-game HUD credit.

## Working conventions

- **Every change is verified in-engine and recorded.** `evidence/` holds the run logs and rendered PNGs referenced from `README.md` and `docs/`; `--*-review` flags with `--before` produce before/after pairs. `Art/before-*/` keeps prior asset states for comparison.
- Each feature area has a companion doc — `docs/ROUTES.md`, `docs/TRAFFIC_LIGHTS.md`, `docs/GOVERNMENT_BUILDINGS.md`, `docs/FOOTPATH_POLISH.md`, `docs/ROAD_POLISH.md`, `docs/AUDIO_ASSETS.md`, `docs/DECORATION_ASSETS.md`, `docs/REALISM_ASSETS.md`, `docs/PASSENGER_ASSETS.md`, `docs/VEHICLES.md`, `docs/TAXI.md` — covering sources, exact generation prompts, approximations and check commands. Update the matching doc alongside code.
- C# is deliberately dense: compact one-line bodies, expression members, tuple lists as data tables, minimal spacing in the newer partials. `<Nullable>enable</Nullable>` is on; the codebase uses `= null!` for fields initialized in `_Ready`.
- Numeric constants in checks (231 map points, 1150 m, 437 sections, 53 roof probes) are asserted, not incidental. Changing the data means updating those assertions.
- The build is expected to be **0 warnings / 0 errors**.
- Claims about the prototype stay honest: it is stylized, road widths, lanes, traffic and waiting passengers are authored, and no surveyed reconstruction or performance benchmark is claimed. Keep new documentation to that standard.
