# Startup memory and scenery placement — 30–31 October 2026

See [first-drive loading](#first-drive-loading) for the selector and [compact terrain imports](#compact-terrain-imports) for the latest measurements. The earlier sections document previous terrain, scenery and [building streaming](BUILDING_STREAMING.md) changes.

The 29 October native `just run` investigation reproduced a menu that had not appeared after three minutes. Scenery placement took 154.22 seconds and allocated 12.83 GiB cumulatively in C#. Terrain construction later raised the process's macOS physical footprint to 9.83 GiB before the diagnostic monitor stopped it. Those were bounded diagnostic runs, not an observed out-of-memory crash or a steady-state measurement. [Investigation](../evidence/startup-memory-investigation-2026-10-29/REPORT.md).

## Fix

Scenery clearance uses conservative spatial bounds to select nearby candidates before applying the existing exact geometry checks. Placement order and the seeded random sequence remain part of the contract: 1,271 trees, 4,523 lamps, 544 pedestrians and 138 kiosks. Clearance still accounts for already-placed scenery and the reserved recreation fixtures.

`RoadMap.CreateSurfaceMask` now bounds every RGB8 image to **192 MiB of base pixels**, approximately **256 MiB including mipmaps**, as well as the existing 16,384-pixel axis limit. The budget is the same as the existing recreation-mask contract. The current Nathan Road and recreation masks already fit; the large outer-map road/paving mask uses lower sampling density. World coordinates and physics geometry retain their existing interpretation. GPU texture copies and other world assets consume additional memory; this is an image budget, not a total-process limit.

The budgeted outer-map mask conservatively covers paving by half a texel diagonal so bilinear sampling retains both roadside strips. This can broaden its visible outer paving edge; asphalt geometry, physics, and the higher-density district/recreation masks are not rescaled by this change. Two real failing roadside locations are pinned in the isolated check, and the full suite retains its existing coverage thresholds.

Generated boxes now share a `BoxMesh` by exact size, matching the existing material-cache pattern. The 4,523 harbour lamps alone previously created 13,569 meshes at just three sizes. Each instance retains its own material override and transform; solid boxes keep their own collision shapes.

Building instantiation disposes its one-shot `PackedScene` wrappers, releases hidden render meshes after creating their physics shapes, and shares the three imported facade/shopfront texture families across districts. All 23 building GLBs embed the same three byte-identical PNGs; tints, UVs and material sampling stay on the existing materials. Collision nodes remain available for chunk parity, roof probes and reload checks.

The original terrain/scenery changes needed no dependency or government-data update. Building streaming later added derived chunk assets while retaining source GLBs for offline regeneration. Detailed building residency is now bounded around the bus; props, pedestrians, terrain masks and other world assets still load globally. See [building streaming](BUILDING_STREAMING.md) for the asset and residency details.

## Checks

```sh
./run.command --headless -- --surface-check
./run.command --headless --fixed-fps 60 -- --self-test
./run.command --headless -- --streaming-check
./run.command --headless -- --streaming-loader-check
./run.command -- --map-buffer-check             # native renderer only; do not use --headless
just run
```

`--surface-check` exits before constructing the world. It exercises the actual image generator with a large two-dimensional extract, thin horizontal/vertical extracts, distant road coordinates, and road/pavement/park samples, then checks shared box geometry, independent materials and collision dimensions. It fails with exit code 1 if the budget or placement is wrong. The full self-test also runs these checks, scenery filtering regressions, all existing terrain probes, and the driving suite.

The earlier fix's verification and startup measurements are recorded under `evidence/startup-fix-2026-10-30/`.

## Eager-world measurement before building streaming

Before building streaming, the normal `just run` recipe reached `ANTILA_READY` in **54.49 seconds**, including build/import. The monitor then allowed at least 20 seconds of menu rendering. On the same M1 Pro / 32 GiB system, that run reached a peak macOS physical footprint of **8,519.63 MiB**, with **8,053.16 MiB** at the idle menu. The largest road/paving mask changed from 16,384 × 12,861 (602.86 MiB base / 803.81 MiB with mipmaps) to 9,246 × 7,258 (under 192 MiB base / 256 MiB with mipmaps).

The older eager-world baseline was deliberately stopped before menu completion, so its 9.83 GiB footprint is a lower bound, not a comparable full-startup peak. These local observations are not a performance benchmark. See `shared-boxes-summary.json`, `shared-boxes-memory.csv` and `shared-boxes-vmmap.txt` for the earlier completed startup measurement.

## Earlier fix verification results

At that earlier source snapshot, the C# build had **0 warnings / 0 errors**. The full headless `--self-test` exited 0: 25 exploration/approach drives, 133,749 full-bus clearance queries, H1/H2/H3 (15 stops / 119 passengers), both side-street turns, and the original 1.08 km service all passed. Scenery totals remained 1,271 trees / 4,523 lamps / 544 pedestrians / 138 kiosks; terrain probes retained the original thresholds, including both previously failing paving locations.

The native `--building-check` exited 0, including 72 rendered play-boundary probes, final terrain/asphalt priority, shared textures, roof collision and footpath checks. A separate native eastern capture exited 0; all eight district/street/stop/map views were inspected. Prior capture files were preserved and restored after the new views were copied into this fix's evidence folder.

The headless `--restart-check` exited 0 after **nine reloads / ten validated world states**, each with 6,270 building mesh nodes and 3,135 collision shapes. The final code review has no outstanding findings. Its independent numeric check covered all 34,368 roadside paving probes with a minimum coverage of 0.978 (required greater than 0.9); this is separate from the actual engine checks.

`validation.json`, the per-gate result JSONs and their logs record these checks; C# SHA-256 values match the source used for the completed native startup measurement. All verification game copies are stopped. Direct desktop keyboard interaction was not checked because the Mac was locked; the real-physics input/route checks and native renderer/captures were completed.

## Final combined-source startup measurement

On the same M1 Pro / 32 GiB system, the final normal `just run` recipe reached `ANTILA_READY` in **42.44 seconds**. Peak process-tree physical footprint was **5,481.55 MiB (5.35 GiB)**; the live idle game measured **5,479.90 MiB (5.35 GiB)** after at least 20 seconds. The previous eager-world measurement was **8,519.63 MiB peak / 8,053.16 MiB idle**. Peak fell **35.66%** and idle fell **31.95%**. The below-4 GiB peak goal remains unmet; the 2–3 GiB steady-driving budget has not been demonstrated.

The run used the normal recipe with cached build/import. It rendered at the same 1280 × 800 native viewport in a temporary unfocused, always-on-top screen-edge position; a separate probe verified 20 natural draw frames and `can_draw=true`. The temporary override was removed and all verification game copies were stopped. This is a local observation, not a formal benchmark or a measurement in the ordinary foreground presentation. The monitor recorded the live idle snapshot and `vmmap`, then intentionally terminated the process with signal 15 (exit 143). Manual desktop keyboard play was not checked. See `evidence/building-streaming-2026-10-30/startup-comparison.json`, `startup-measured-final-result.json`, and `startup-measured-final-vmmap.txt`.

All seven final gates passed without engine errors. The final headless self-test completed 25 exploration/approach drives and 133,749 clearance probes, H1/H2/H3 (15 stops / 119 passengers), the original 1.08 km service and both side-street turns. The restart check passed nine reloads and ten validated states. Native building and map checks passed; all 19 final captures were reviewed. Build: **0 warnings / 0 errors**. Full records are in `evidence/building-streaming-2026-10-30/validation.json` and `REPORT.md`.

Functional-test final footprint samples can be taken during teardown, so they do not demonstrate steady-driving memory. Do not use them to infer the 2–3 GiB driving target.

## HUD map drawing and final verification

The minimap, expanded M map and route-select map simplify and cull only their drawn road-background linework. Polyline endpoints are preserved exactly, and simplified linework stays within **0.35 physical output pixel** of its source; viewport culling retains segments that can touch the padded canvas. Lines are batched by road class for `DrawMultiline`, and a viewport resize redraws the map canvases and refreshes their textures. RoadMap data, route geometry, collision and driving physics are unchanged. `Hud.MapGeometry.cs` owns the drawing geometry; `Main.MapChecks.cs` runs the geometry and native resize checks.

The native `--map-buffer-check` passed at the initial size and after resizing the window to **2880 × 1800**; map textures refreshed at the larger presentation scale. `RenderingServer` reported **220.2 MiB** of buffers initially and **246.2 MiB** after resize. These are global mesh/canvas buffer counters for the whole scene, rather than a HUD-only allocation. A previous red run reported **1,180.2 MiB**; its [result](../evidence/building-streaming-2026-10-30/map-red-result.json) is retained. The final check's [log](../evidence/building-streaming-2026-10-30/map-budget-final.log) and [result](../evidence/building-streaming-2026-10-30/map-budget-final-result.json) are also recorded. These allocations overlap process physical footprint and must not be added to it.

## Follow-up — 31 October 2026

The Mong Kok builder now leaves recreation-texture creation to the immediately following eastern builder, which merges both datasets. This removes an unused 3,500 × 3,100 RGB image and its mipmaps (about 41.4 MiB of image payload), raster scratch data and upload work. A native comparison found all three final terrain images and every mip level byte-identical: 44 matching image/mip records. Steady renderer texture memory remained unchanged, as expected.

Fresh normal-recipe observations before/after this small cleanup measured 5,451.43 / 5,462.88 MiB peak and 4,201.86 / 4,238.88 MiB at the live idle menu. This does not demonstrate an overall process-memory reduction; the improvement is the avoided initialization work. The same native viewport and temporary screen-edge placement were used.

Managed-collection and macOS allocator-relief experiments were discarded: collection reduced the managed heap but did not reliably reduce startup peak, and native allocator relief returned zero bytes. No forced startup GC or platform-specific allocator code is retained. Larger gains should first target pre-baking the static terrain masks to avoid runtime raster buffers, then area-based terrain and prop residency. Savings from those changes have not been measured. Records are in `evidence/allocator-memory-2026-10-31/`.


## Baked terrain masks

Normal play uses lossless baked terrain data from `Assets/Textures/TerrainMasks/`, avoiding large managed raster buffers and repeated polygon/stroke work on every launch. The district and recreation PNGs and the RG8 harbour resource provide the source for the [compact terrain imports](#compact-terrain-imports). The [original recreation atlas](#sparse-recreation-mask--7-november-2026) remains part of the verified bake. The existing builders supply the same ordered lots, pavement, park paths, roads and recreation triangles to `RoadMap.CreateSurfaceMask`, the sole generator. World bounds, channels and source-image budgets are preserved. The camera controls district residency and which harbour pages the renderer holds.

The PNG import settings retain mipmaps, disable lossy compression and disable automatic 3D compression detection. `Data/terrain-masks.json` records each image's bounds, dimensions, format, mip count and full pixel/mip SHA-256. Ordinary startup checks bounds and dimensions without reading the large images back from the renderer. There is no runtime generation fallback.

When changing road/building/open-space data, mask inputs or rasterizer behavior, regenerate and verify with the Mono engine:

```sh
./run.command --headless -- --bake-terrain
./run.command --headless -- --terrain-mask-check
./run.command -- --building-check
```

The first command assembles the usual source geometry and writes all three canonical PNGs, metadata, compact recreation data, the RG8 harbour resource and all three `.antmask` digests. The next invocation imports the PNGs and refreshes any changed terrain textures before the check runs. `--terrain-mask-check` regenerates the current expected images and checks exact RGB pixels, every mip level and world bounds against the imported assets, then exits. The full `--self-test` includes this asset comparison and the sparse recreation CPU round-trip/binding checks. The native filtering gate is a separate `--sparse-recreation-check` invocation. `--surface-check` continues to test the synthetic rasterizer cases independently. Regeneration and checking need only the existing C# build and Godot. The game continues to run offline.


### Local measurements — 31 October 2026

Two normal-recipe comparisons used the same 1280 × 800 native viewport and temporary unfocused screen-edge placement. Each recorded a live menu snapshot after at least 20 seconds, then intentionally terminated the game (exit 143). The first optimized sample used the direct-load prototype; the second used the final bounds/metadata-validated loader.

| Sample | Ready, seconds | Peak physical footprint, MiB | Live menu, MiB |
| --- | ---: | ---: | ---: |
| Runtime generation, first | 48.59 | 4,827.02 | 4,448.35 |
| Saved textures, prototype | 36.19 | 4,826.49 | 4,014.57 |
| Runtime generation, repeat | 45.52 | 4,922.18 | 4,375.64 |
| Saved textures, final loader | 40.06 | 4,635.47 | 4,014.52 |

Menu physical footprint fell by **361–434 MiB (8.25–9.75%)**. Startup peak improvement ranged from negligible to about 287 MiB, so these observations do not establish a consistent large peak reduction. The below-4 GiB peak goal remains unmet. Renderer texture telemetry stays at 888,412,266 bytes: the terrain remains resident, and the saving comes from avoiding runtime generation work and buffers. The three source PNGs total 3,684,289 bytes (3.51 MiB), with derived import caches stored separately.

These are local observations, not a formal benchmark, steady-driving measurement or ordinary foreground/manual-play result. Detailed process-tree samples, live `vmmap` snapshots and ready times are in `evidence/prebaked-terrain-2026-10-31/startup-comparison.json`. Functional checks allocate image references/readbacks and must not be used as normal-play memory measurements.

The checker validates the full CPU image/mip digest against metadata, then compares fresh and imported textures through the same rendering backend. Native readback differs from CPU bytes at mip level 1; using a fresh reference upload preserves an exact comparison without a tolerance. The original and imported native textures matched in all 44 image/mip records, including every base pixel.

Final verification passed all six functional gates: headless generation, headless and native exact asset checks, the native image/mip proof, native building/terrain checks, and nine headless reloads restoring ten validated world states. The native check passed 985 roof and 72 rendered boundary probes, park coverage and footpaths. The final C# build has 0 warnings / 0 errors, functional engine logs have no warnings/errors, and all 36 recorded runtime input/DLL hashes stayed unchanged. Missing metadata, changed bounds, a stale digest and a one-pixel PNG change each produced the expected exit 1; original files were restored. A fresh code review and independent measurement/prose check found no actionable issues. Full driving, manual keyboard play and export packaging were not rerun. See the [trial report](../evidence/prebaked-terrain-2026-10-31/REPORT.md) and [validation record](../evidence/prebaked-terrain-2026-10-31/validation.json).

## Resource cleanup and allocation trace — 31 October–1 November 2026

The carriageway index used to fit scheduled routes is released after `LoadRoutes`; its measured backing-array capacity was **75.85 MiB**, plus containers. The Wong Tai Sin geometry check rebuilds and releases its own temporary index. Fitted lanes remain on the route paths. This removes retained managed references without adding forced collection or platform-specific allocator calls.

Godot skips the already-hidden, non-colliding harbour `RoadSurface` during import. A shared scene post-import hook also redirects eight albedo references in five models to the byte-identical canonical bark, leaf, pavement and asphalt PNGs. Tints, UVs, sampling and other material parameters stay on the imported materials. The GLBs, PNGs and Blender sources are unchanged; the saved imported scenes refer directly to the canonical textures. `CheckAssetDetails`, reached by `--building-check` and `--self-test`, checks the absent mesh and shared texture paths/identities.

Native renderer counters fell by **39.98 MiB of textures** and **31.61 MiB of buffers**, **71.59 MiB combined**. These are confirmed resource allocations within the process budget. The index capacity, engine counters and OS physical footprint overlap and cannot be added into a total RAM saving; managed garbage collection and native allocator retention also affect when memory returns to the OS.

Allocation/free histories identify large empty-labelled native heap regions previously used for WebP terrain decoding, decoded mip data, OpenGL uploads and temporary JSON strings. A separate **280.5 MiB** live allocation group matches Godot's retained renderer instance-pair pages. Their growth can be triggered by flushing queued scene updates during a node free; it is not the size of the three tiny footpath templates themselves. Terrain residency, decoder scratch, UTF-8 JSON loading and renderer pairing remain further candidates, with no additional change shipped here. See the [breakdown](../evidence/memory-breakdown-2026-10-31/REPORT.md), [cleanup trace and results](../evidence/memory-cleanups-2026-10-31/REPORT.md) and [validation record](../evidence/memory-cleanups-2026-10-31/validation.json).

The full headless self-test passed with 25 exploration/approach drives, 133,749 clearance queries, H1/H2/H3 (15 stops / 119 passengers) and the original 1.08 km service. This includes the cache-release assertion after the Wong Tai Sin check's temporary rebuild. The native building check passed 985 roof and 72 rendered boundary probes, shared-texture identity and footpath checks; seven native footpath captures were reviewed. All four final functional gates exited 0 without engine warnings/errors. C# builds had 0 warnings / 0 errors, and the fresh code/evidence review has no outstanding findings. Export packaging, manual keyboard play and steady-driving memory were not checked.

Two final normal launches measured **4,160.46 / 3,945.69 MiB** at the live menu and **4,809.97 / 4,785.85 MiB** peak process-tree footprint. The fresh baseline was **5,715.99 MiB** at the menu, but older unchanged launches were already about 3.9–4.9 GiB. Much of the spread tracks empty-labelled native heap regions, so the full observed difference is not a proven saving from these small resource changes. Final peaks remain about 4.7 GiB; the below-4 GiB peak target is unmet. These local observations use the same temporary screen-edge viewport and are not steady-driving measurements or a formal benchmark.


## Renderer allocations during construction — 7 November 2026

The three off-tree footpath templates now use `QueueFree()` after their meshes are assigned to the existing MultiMesh batches. Immediate `Free()` flushed global renderer updates during world construction. Deferring their deletion lets SceneTree flush pending transforms first and avoids about **281 MiB of retained native allocations** in the instrumented menu runs. The three templates are deleted at the end of the frame; their meshes remain owned by the MultiMesh resources.

H2/H3 replays also initialize the bus directly at the remembered service’s route start. The former H1-first reset could load and immediately evict a detailed chunk before `BuildScene` returned, triggering a similar renderer flush. The later `BeginRoute` still performs the normal trip setup. Building eviction and synchronous collision preparation retain their existing behavior.

Four fresh native runs used Mono Godot 4.6.2, the same imported assets and 1280 × 800 viewport, and the same temporary unfocused screen-edge placement. Baseline runs measured **814.22 / 814.31 MiB** on the native allocation counter; deferred-deletion runs measured **533.66 / 533.29 MiB**. All retained the same **846,491,906 texture bytes**, **199,917,220 buffer bytes** and **52,572 scene nodes**. A local 650 MiB native-allocation diagnostic failed before the change and passed afterward; it is not a portable process-memory limit.

Live menu physical footprints were **3,945.49 / 3,945.16 MiB** before and **3,639.08 / 3,630.97 MiB** afterward, about **306–315 MiB lower** in these observations. Sampled whole-run peaks were **4,836.63 / 4,716.00 MiB** before and **4,684.46 / 4,414.83 MiB** afterward. These direct native runs use cached build/import; peaks are sampled with gaps for `vmmap`, and capture work follows the menu snapshot. Earlier unchanged launches varied substantially, so these are local observations rather than a general RAM-saving guarantee or a `just run` benchmark. The below-4 GiB peak goal remains unmet in these samples.

The normal tunnel captures retain the earlier small brightness differences: four of six views are exact, one differs by at most 1/255 per channel and one by at most 10/255. The Compatibility renderer truncates insertion-ordered per-mesh light lists. Immediate deletion and deferred deletion produce different pairing histories. A diagnostic reset of all 123 existing lights after construction makes all six baseline/candidate captures exact, supporting pairing order as the explanation. The reset is not part of the game; light configuration and scene construction order stay as authored. The exact lamps responsible for the original pixel differences were not instrumented.

See [startup measurements](../evidence/template-lifecycle-2026-11-07/startup-measurements.json), [normal captures](../evidence/template-lifecycle-2026-11-07/normal-comparison.json), [normalized control](../evidence/template-lifecycle-2026-11-07/normalized-comparison.json) and the [investigation hypothesis](../evidence/template-lifecycle-2026-11-07/HYPOTHESIS.md). The final native lifecycle probe physically drove H3 for **3,385 m**, served **four stops / 33 passengers**, reached **−32 m**, and recorded **6,242 naturally drawn frames**, with no contacts or red-light violations. H3 and H2 scene replays restored a fresh active service at the matching route start. Native counters remained **549.03 / 550.58 MiB** after those replays; the template-only experiment had returned to **810.23 MiB** on H3 replay. Post-reload tunnel lighting/daylight and pavement/park-collision checks passed.

The matched H3 samples measured **4,104.57 / 4,002.27 / 3,986.58 MiB** at roughly 0.9 / 2.1 / 3.2 km before and **3,803.14 / 3,674.93 / 3,680.79 MiB** after, about **301–327 MiB lower** in this pair. The completed-drive samples were **3,991.80 / 3,683.55 MiB**, and H3 replay samples **4,260.22 / 3,920.02 MiB**. These are live process observations from one drive per source variant, not a formal benchmark. The later H2 replay reached **4,194.75 MiB**, and the final drive-plus-two-reloads sequence sampled a **4,903.91 MiB** peak. Native allocation improvements therefore do not establish a sub-4 GiB lifecycle peak or the 2–3 GiB driving target.

See [lifecycle measurements](../evidence/template-lifecycle-2026-11-07/lifecycle-measurements.json) and [physical comparison](../evidence/template-lifecycle-2026-11-07/physical-comparison.json). The temporary diagnostics were removed; the production build passed with zero warnings/errors. The final full headless `--self-test` exited 0 in **1,080.54 seconds**, covering 25 exploration drives, 133,749 clearance queries, H1/H2/H3 (15 stops / 119 passengers), both side-street turns and the original 1.08 km service. It used fixed physics timing with the headless render loop disabled; native rendering was verified by the separate lifecycle/capture probes. The early `--terrain-mask-check` exited 0 in **38.72 seconds**, including queued-template shutdown before bus construction. All nine game runs had no engine warnings/errors, and code/evidence reviews had no actionable findings. The [validation record](../evidence/template-lifecycle-2026-11-07/validation.json) also confirms unchanged runtime data/import inputs and cleanup. Export packaging, manual keyboard play and longer reload stress were not checked.


## Runtime harbour data — 7 November 2026

`BuildHarbour` now reads the compact runtime harbour export instead of parsing three offline-only triangle arrays. The canonical authoring file remains byte-identical. The derivative preserves all other fields, including source provenance, and is regenerated by `Tools/export_runtime_harbour.py` or the existing tunnel importer. [Regeneration and data-equivalence checks](CROSS_HARBOUR.md#runtime-data-export--7-november-2026).

The input falls from **41,118,951 to 5,685,005 bytes (86.17%)**. This avoids unused parsing/string work; it does not reduce the authoritative road arrays or the resident terrain/GLB payload. The full canonical comparison runs only for the explicit data check or self-test.

A controlled native pair used the same cached imports, 1280 × 800 viewport and H3 drive/reload harness. Automatic rendering was disabled and the harness manually drew every process frame without swapping buffers, avoiding macOS occlusion pauses. Completed manual draws increased **1,704 → 8,187 → 9,507** before and **1,750 → 8,936 → 10,338** afterward; both reported **1,380 / 2,439 / 4,925** draw calls at menu, drive completion and reload. These are local manually rendered observations, not ordinary foreground play or a `just run` benchmark.

Startup cumulative managed allocation fell from **1,666,195,192 to 1,528,140,544 bytes**, **131.66 MiB less allocation traffic**. This is not a retained-RAM saving. Texture/buffer, node and detailed-chunk counts matched at all three checkpoints. The initial renderer counters remained **846,491,906 texture bytes**, **199,917,220 buffer bytes** and **52,572 nodes**.

| Physical footprint, MiB | Canonical loader | Runtime loader |
| --- | ---: | ---: |
| Live menu | 3,623.75 | 3,691.72 |
| Completed H3 drive | 3,672.79 | 3,720.10 |
| After H3 reload | 3,641.68 | 3,722.77 |
| Sampled whole-lifecycle peak | 4,511.74 | 4,740.43 |

**Overall RAM reduction is not demonstrated.** The candidate's matched physical samples were higher, despite lower startup allocation traffic. Earlier unchanged baseline menu observations varied from **3,647.63 to 5,193.29 MiB**. The original drive pair also had unequal natural rendering activity, so its lower candidate samples cannot support a memory-saving claim. The retained heap, engine counters and OS footprint overlap and must not be added together. Peaks are sampled every 0.2 seconds with gaps for `vmmap`; the below-4 GiB peak target remains unmet.

The engine data check confirms all **26 retained fields** match. Missing output, changed retained values and extra authoring fields fail with exit 1; normal startup fails clearly when the runtime file is missing even while canonical data is present. Standalone export/check/recovery regressions pass. The tunnel importer can import the shared exporter; full geodata regeneration was not run.

Both native H3 drive/reload probes passed **3,385 m**, four stops and 33 passengers with no contacts or red-light violations, plus post-reload tunnel lighting/daylight and footpath checks. Five of six normal tunnel views are exact; the sixth differs in **134 pixels**, at most **1/255** per channel. A PCK smoke check loaded the normal world with both loose JSON files absent and verified the packed runtime hash. This does not validate a complete exported executable.

The final production build has **0 warnings / 0 errors**. The full headless `--self-test` exited 0 in **1,151.48 seconds**, covering 25 exploration/approach drives, 133,749 clearance queries, H1/H2/H3 (15 stops / 119 passengers), both side-street turns and the original 1.08 km service. Headless-only render skips are recorded in the log; native tunnel views and lifecycle checks are separate above. All six completed native probe/capture runs and the full suite have no engine warnings/errors. Nine recorded source/data/DLL hashes stayed unchanged, canonical data still matches Git HEAD, and temporary game diagnostics, window settings and the owned test process were cleaned up. Code/evidence reviews found no outstanding issues. Full geodata regeneration was not checked; subsequent native/export and keyboard verification follows below.

Measurements and raw logs are recorded in [the trial report](../evidence/runtime-harbour-2026-11-07/REPORT.md), [measurement record](../evidence/runtime-harbour-2026-11-07/measurements.json) and [validation record](../evidence/runtime-harbour-2026-11-07/validation.json).

### Native and standalone follow-up

The source game's native `--building-check` passed in **123.07 seconds**, including 985 roof probes and the 72 rendered terrain-edge probes skipped by headless checks. A local universal macOS .NET export then passed packed harbour-data equivalence, building streaming with six teleports, the native building/render check and a filtered H3 service drive (**3,385 m, four stops, 33 passengers**, no contacts or red-light violations). The exported app ran from `/private/tmp` without a source-project path argument. Its isolated terrain-check PNG is byte-identical to the source game's. All completed automated data, streaming, building and route checks have no engine warnings/errors.

The export used verified official 4.6.2 Mono templates, a temporary solution/preset and a temporary ETC2/ASTC import setting required by the Apple Silicon exporter. Apple's signing tool corrected malformed DER entitlements emitted by Godot's built-in signer; the original four .NET entitlements were preserved. The app starts successfully and passes final deep/strict signature verification. This validates a local development export; distribution/notarization was not tested. All nine recorded production hashes and 3,328 import metadata files remain unchanged, and temporary project files/settings are removed.

After the user unlocked the Mac, the standalone app passed a native keyboard smoke check with a visible always-on-top test window: H3 selection/briefing/start, acceleration, braking to zero, cab camera, doors, map, pause, a fresh H3 restart and clean quit. An earlier background/non-top window remained on its splash image under automation despite world readiness; that behavior was not isolated or fixed. The visible source-engine probe recorded 5,022 naturally drawn frames with drawing enabled. The keyboard run's initial F12 save failed because the export omits its evidence directory; preparing the output folder allowed captures, which were archived and removed from the app before final signature verification. No project window preference was changed.

These functional runs do not establish a new memory result. Full human route driving and distribution/notarization remain unchecked. See the [follow-up report](../evidence/runtime-harbour-2026-11-07/followup/REPORT.md) and [validation record](../evidence/runtime-harbour-2026-11-07/followup/validation.json).


### Ordinary foreground window check

Two subsequent source-game probes ran without always-on-top or forced redraw. Drawn frames advanced **24 → 76** and **59 → 225**, with rendering enabled throughout. Hidden/unfocused samples generally reported `can_draw=false`; a focused/drawable state was observed in each run. Native keyboard input selected H3 in the ordinary foreground route menu. No game window/focus policy was changed: normal drawing is demonstrated, while the exact historical exported background-window cause remains unproven. See [window-state evidence](../evidence/window-startup-2026-11-07/REPORT.md).


## Sparse recreation mask — 7 November 2026

The canonical 8,192 × 7,664 RGB8 recreation mask retains all 14 authored mip levels and its original world bounds. Normal play replaces its 239.499 MiB dense pixel/mip payload with 196 occupied 128-pixel pages. Every stored page has a one-texel gutter copied from its original global mip; absent pages are exactly zero. A 2,048 × 2,048 mipless atlas and nearest-filtered lookup preserve the original NPOT mip dimensions. The power-of-two backing avoids additional coordinate rounding at page seams. The three compact textures total **12,672,828 decoded bytes (12.09 MiB)**, including the LOD helper, and remain globally resident.

Native filtering on this Mac does not use the continuous blend weights of the initial manual sampler. A 65,532-byte RGBA8 helper encodes each mip number as a four-bit Gray code. Its per-mip colors are constant, so implicit sampling with the original texel footprint exposes the native integer levels and blend weight without a device-specific rounding rule. Zero-weight upper mips are not sampled. The native gate compares against the original imported texture at a channel-error threshold of 1/255, including integer/fractional transitions, occupied seams, borders, Y-dominant and rotated views, and tilted perspective. The authored CPU chain is used as the byte authority because native readback of mip 1 differs from shader sampling on this Mac.

`Data/sparse-recreation.json` records schema/source bounds, image and source-JSON SHA-256 digests, per-mip page layout, decoded payload and hashes of the three binary resources. Startup validates the source linkage, layout, resource hashes and the 32 MiB payload cap before binding the material. Missing, stale or corrupt resources fail clearly; normal play does not generate a dense reference. The canonical source PNG remains available for authoring, while bake/check paths reuse the same C# generator and bundled JSON so checks also work in an exported PCK.

```sh
./run.command --headless -- --sparse-recreation-bake
./run.command -- --sparse-recreation-check
./run.command --headless -- --terrain-mask-check
```

The first command refreshes only the sparse derivative. The full `--bake-terrain` workflow also refreshes it. The native checker saves its paired captures under `user://sparse-recreation-check/` and prints the resolved directory, allowing export checks without writing into the signed app. CPU image/page checks run in `--terrain-mask-check` and `--self-test`; native filtering is checked separately.

Measurements and validation are recorded in `evidence/sparse-filtering-2026-11-07/`. Functional image checks allocate dense references and are separate from normal-play memory measurements. The visible, unfocused window uses the ordinary render loop at 1,280 × 800, temporary always-on-top placement, and the same automated H3/reload sequence. All measured frames reported drawable windows and nonzero draw calls. The H3 driver uses 4× simulation time; frame intervals are observations between engine-drawn frames, not hardware GPU timings.

| Physical-footprint checkpoint | Dense baseline, MiB | Sparse integration, MiB |
| --- | ---: | ---: |
| Menu | 3,592.13 | 3,472.78 |
| Completed H3 | 3,740.21 | 3,431.60 |
| After reload | 4,971.60 | 4,550.83 |
| Sampled lifecycle peak | 5,482.79 | 4,570.91 |

In this local pair, the integration was 119 MiB lower at the menu, 309 MiB lower after H3 and 421 MiB lower after reload. The sampled peak was 912 MiB lower; **the below-4 GiB peak goal remains unmet**. H3 median frame interval changed from 13.484 to 14.122 ms, and p95 from 28.740 to 30.696 ms. Menu/reload medians changed from 12.874/21.051 to 13.601/21.389 ms. These observations show a small rendering cost, not a frame-rate improvement or a formal cross-device benchmark; see `production-comparison.json` and raw phase samples.

Allocator retention makes exact RAM savings variable. An earlier sparse run held more memory at its first menu checkpoint, then released about 1.1 GiB while texture/buffer counts stayed stable. Matched menu holds identified the changing charge as `MALLOC_LARGE (empty)` mappings, not growing graphics residency. In the repeated hold the sparse game settled near 3.21 GiB, but baseline retained-empty regions differed substantially between runs. Do not generalize an individual checkpoint or add renderer counters to physical footprint. See `menu-retention-comparison.json` and the timed `vmmap` snapshots.

The final source and standalone native checks each passed **83,710,983 exact authored mip pixels** and **214,433,792 GPU comparisons**. Standalone captures are byte-identical to the source check, and the packed harbour-data check passes. The local universal macOS .NET export ran from `/private/tmp` without a source-project path and completed the filtered H3 route: **3,385 m, four stops, 33 passengers**, no contacts, red-light violations, engine warnings or errors. Its supported `--print-fps` output reported 38–97 project-loop FPS (median 69 across 108 one-second observations); this is not a paired frame-time or hardware GPU benchmark. The sampled standalone peak was **4,172.71 MiB**, still above 4 GiB. The exported player does not support the external `--script` timing probe, so that interrupted attempt is excluded.

The full terrain bake regenerated the derivative while preserving all seven canonical PNG/import/manifest files byte-for-byte. The terrain-mask check passes, and invalid schema, source linkage and atlas hashes each fail with exit 1. All 3,328 import metadata files and temporary export settings were restored. The local app uses the same four .NET entitlements as the previous export, with Apple's ad-hoc signature and final deep/strict verification. Cross-GPU filtering, manual driving and distribution/notarization were not checked for this change.

The final build has **0 warnings / 0 errors**. The complete fixed-60 headless `--self-test` exited 0 in **1,052.17 seconds**, including 25 regional/approach drives, 133,749 bus-envelope queries, H1/H2/H3 (15 stops / 119 passengers), both side-street turns and the original 1.08 km service. Headless terrain-edge render skips remain recorded separately from the native comparison and normal-window lifecycle checks above. The suite has no engine warnings or errors. Final validation confirms all 11 recorded runtime input hashes, seven canonical mask files and 3,328 import metadata files are unchanged, with temporary diagnostics/settings removed. Code and evidence reviews found no outstanding issues. See `evidence/sparse-filtering-2026-11-07/validation.json` and `REPORT.md`.

## Two-channel harbour mask — 10 November 2026

The harbour mask writes asphalt to red and paving to green; its blue channel is zero throughout all 14 authored mips. The canonical **9,246 × 7,258 RGB8** PNG and `Data/terrain-masks.json` remain unchanged. Normal startup loads `harbour-rg8.res`, preserving dimensions, mip pixels and the ordinary terrain sampler while omitting the empty channel. The decoded payload falls from **268,416,555 to 178,944,370 bytes (255.98 → 170.65 MiB)**. This is an **85.33 MiB texture-payload reduction**, distinct from an OS physical-footprint result.

The baker checks the canonical RGB mip digest, every retained R/G byte, the zero-blue contract and the full mip count before saving. Future blue data fails clearly rather than being discarded. Separate metadata records the canonical linkage, RG8 mip digest, bounds, format, payload, compressed resource size and SHA-256. Runtime validates these fields, file integrity and texture format/dimensions without reading back or regenerating the image. The decoded resource has a 192 MiB cap. Existing R/G readback consumers and the terrain shader keep their existing sampling behavior.

```sh
./run.command --headless -- --harbour-rg8-bake
./run.command -- --harbour-rg8-check
./run.command --headless -- --terrain-mask-check
```

The full `--bake-terrain` workflow also refreshes this derivative. Its recorded run preserved all seven canonical PNG/import/manifest files and all four sparse-recreation artifacts byte-for-byte. The terrain check retains the original RGB generator/import comparison and separately compares the converted reference with the loaded RG8 texture through the same renderer. Invalid schema, source linkage and resource hashes each fail with exit 1; the test restores the valid metadata byte-for-byte.

The native in-game checker compares the production RG8 resource with the actual imported RGB `CompressedTexture2D`, including integer/fractional mip transitions, occupied/empty areas, borders and oblique views. **186,122,240 GPU pixel comparisons across 710 windows passed** at the unchanged channel-difference threshold of 1/255. Captures and a structured result are saved under `user://harbour-rg8-check/`, allowing the same check in a packed app. A blue background sentinel independently rejects incomplete viewport coverage; fixed oversized geometry prevents tiny UV probes from leaving a one-pixel background border.

An earlier sparse-atlas experiment used 96.09 MiB but failed 231 native comparisons, so it was not retained. RG8 keeps the native texture-coordinate and mip-filtering path. Initial menu frame comparisons were excluded because the menu camera moves and changed the draw workload. A controlled same-process comparison fixed the camera and paused the `Main` controller while leaving the render loop active: warmed RG8/reference medians were **8.930/8.926 ms**, with p95 **10.373/10.272 ms**. Both textures were deliberately resident, so that diagnostic is neither a RAM comparison nor a normal-gameplay or hardware GPU benchmark.

The normal-rendering lifecycle probe used the same static camera at menu/reload and drove H3 with the existing 4× scripted physics driver. Each measured phase advanced at least 300 drawn frames with nonzero draw calls. All three runs completed H3, reloaded the scene and passed the native boundary/functional checks. Menu texture residency fell by exactly **89,472,185 bytes**, matching the decoded payload reduction; node and buffer counts matched the baseline.

| Physical-footprint checkpoint | RGB baseline, MiB | RG8 first run, MiB | RG8 repeat, MiB |
| --- | ---: | ---: | ---: |
| Menu | 3,283.74 | 3,318.44 | 3,324.28 |
| Completed H3 | 3,446.69 | 3,348.80 | 3,445.25 |
| After reload | 3,547.19 | 3,747.11 | 3,566.24 |
| Sampled lifecycle peak | 4,555.50 | 4,191.58 | 4,060.24 |

The lower sampled peaks did not translate into a consistent checkpoint reduction. This sample establishes the smaller texture, not a reliable process-wide RAM saving or a repeatable below-4 GiB lifecycle peak. Only the repeat fell below 4,096 MiB, by 35.76 MiB; the first RG8 peak remained above it. H3 median/p95 frame intervals were **14.455/31.254 ms** in the baseline, **18.301/38.536 ms** in the first RG8 run and **14.735/31.341 ms** in the repeat. The first-run slowdown was not reproduced; these local unfocused-window observations are not a cross-device performance guarantee. Initial readiness took 36.04/34.29/34.31 seconds respectively.

Evidence, excluded trials and lifecycle measurements are recorded in `evidence/harbour-sparse-2026-11-10/`. Renderer counters, managed allocations and physical footprint must be interpreted separately; allocator retention still limits attribution from individual samples.

The final source build has **0 warnings / 0 errors**. The complete fixed-60 headless `--self-test` exited 0 in **1,283.92 seconds**, passing all 25 regional/approach drives, H1/H2/H3 (15 stops / 119 passengers), both side-street turns and the original 1.08 km service. Its log contains no engine warnings or errors. Headless terrain-edge render skips remain separate from the native comparisons and normal-window lifecycle checks above.

The local universal macOS .NET debug export ran from `/private/tmp` without a source-project path. Its packed harbour-data check and native RG8 comparison passed; the structured comparison result and all six captures are byte-identical to the source run. With the ordinary render loop active, the filtered H3 route completed **3,385 m, four stops and 33 passengers**, with no contacts, red-light violations, engine warnings or errors. This is a standalone functional check, not an additional paired memory or frame-time benchmark.

The app uses the existing four .NET entitlements and an Apple ad-hoc signature, with deep/strict verification after the runtime checks. Cross-GPU filtering, manual driving and distribution/notarization were not checked.

Final validation verified all 13 recorded runtime-input hashes, seven unchanged canonical mask files, four unchanged recreation artifacts and 3,328 unchanged import metadata files. Project settings match the committed version, temporary profiling callbacks/export files are absent, and the final build remains at 0 warnings / 0 errors. See `evidence/harbour-sparse-2026-11-10/validation.json` and `REPORT.md` for the checks and excluded trials.

## Passenger texture compression

Three Renderpeople albedos now use desktop VRAM compression while keeping their original 2K/4K dimensions and full mip chains. Mei remains RGB8 because the actual imported BC1 image showed visible skin artefacts. The four bound allocations total **112.00 → 32.00 MiB**, saving **80.00 MiB** of reported texture payload. The combined native texture/render-buffer counter changed from **522,761,904 to 438,875,867 bytes**, exactly the same 83,886,037-byte reduction. Each family has one loaded texture allocation. This is distinct from OS physical footprint.

Only the four JPEG import-setting sidecars are versioned, with narrow Git exceptions; the licensed source JPEGs, GLBs and Blender files stay excluded. No runtime compression or image readback was added. The original in-memory BC1 experiment suggested a 93.33 MiB cut, but the final importer produced different pixels and the visual review rejected Mei’s compressed version. The retained three-texture selection preserves her appearance. See [passenger details and budget](PASSENGER_ASSETS.md#runtime-texture-storage).

The local evidence directory is `evidence/passenger-compression-2026-11-16/`. Source allocation checks compare actual renderer resources, and native offscreen checks cover H3, reload and terrain/scenery regressions. The initial live-window run did not meet its drawing gate and is excluded. The user chose to continue with offscreen checks only, so this change makes no new whole-game physical-RAM or frame-time claim.

The local universal macOS .NET debug export passed the same **33,554,471-byte** bound passenger budget, including Mei’s RGB8 exception, and drove filtered H3 offscreen: **3,385 m, four stops, 33 passengers**, no contacts or red-light violations. It ran from `/private/tmp` without a source-project argument or external game script. The final build has **0 warnings / 0 errors**. Apple ad-hoc signing and deep/strict signature verification passed after the runtime check. Temporary export settings, solution/preset files and profiling callbacks were removed; all 3,322 import metadata files were restored to the selected settings. This local export is not a distribution/notarization or cross-GPU check.

## Terrain artwork compression — 17 November 2026

The four colour textures `asphalt.png`, `paving.png`, `park-ground.png` and `pavement-stone.png` now use desktop VRAM compression (`compress/mode=2`, high quality disabled), producing BC1/DXT1 RGB8 imports on GL Compatibility. Their source PNGs and logical 1,254 × 1,254 dimensions remain unchanged. Godot's compressed storage is 1,256 × 1,256 to align blocks; full mip chains remain present. Terrain samplers, 2 m asphalt/paving/grass repeats, 0.6 m stone repeat, UVs and material tints are unchanged. Shared model materials still reference the same external images; no runtime compression or readback was added.

The actual game reports one allocation per image, totalling **25,152,216 → 4,211,936 bytes (23.99 → 4.02 MiB)**. This saves **20,940,280 bytes (19.97 MiB)** of texture payload. The combined native texture/render-buffer counter falls from **438,875,867 to 417,935,587 bytes**, matching that reduction. These offscreen allocation checks do not measure whole-game physical RAM or frame time.

Twelve native paired captures compare direct source PNGs with full generated mips against the actual imported resources, using matched lighting, cameras, terrain filtering and repeat scales. Close, bus-height and oblique/distant views show minor grain/colour changes; visual review found no conspicuous blocks, excessive blur or added seams. The captures use isolated planes and do not establish motion shimmer or every tinted model's appearance. The failed first helper attempt to hide the main window is excluded; the corrected run exits cleanly. All terrain data masks remain lossless and unchanged.

Evidence is local under `evidence/terrain-compression-2026-11-17/`, including native resource inventories, the budget checker, paired captures and input hashes. The C# build has **0 warnings / 0 errors**. No new unit-test framework or runtime profiling code was introduced.

The local universal macOS .NET debug export passes the same **4,211,936-byte** bound terrain-colour budget and filtered H3 offscreen: **3,385 m, four stops, 33 passengers**, no contacts, red-light violations, engine warnings or errors. It runs from `/private/tmp` without a source-project argument or external game script. Apple ad-hoc signing and final deep/strict verification pass. All 3,322 import sidecars were restored after the temporary export settings; only the four selected imports differ from the baseline, and all 67 recorded source/data inputs are unchanged. The full self-test, manual driving, other GPUs, motion quality and distribution/notarization were not rerun for this import-only change.

## Building atlas compression — 17 November 2026

The three shared facade/shopfront PNG imports now use desktop VRAM compression (`compress/mode=2`, `compress/high_quality=false`), producing BC1/DXT1 RGB8 on GL Compatibility. Source PNGs, logical dimensions (1,254 × 1,254 facade; 2,172 × 724 shopfronts), full mip chains, material references and UVs remain unchanged. Native facade storage aligns to 1,256 × 1,256 pixels for compressed blocks. No runtime code, geometry, collision or terrain-mask settings changed.

The packer writes these settings during regeneration while preserving existing texture UIDs. Its checker requires compression mode, quality and mip generation; the synthetic self-test rejects missing/incorrect settings and retains both UID-preservation cases. The self-test and complete `--check` pass for **23 source models and 3,135 chunk pairs**, including exact geometry/material/UV equivalence and source hashes.

The native game reports one allocation per atlas, totalling **18,866,142 → 3,155,464 bytes (17.99 → 3.01 MiB)**. The **15,710,678-byte (14.98 MiB)** texture reduction matches the combined native texture/render-buffer counter delta, **417,935,587 → 402,224,909 bytes**. These are offscreen allocation results; no new whole-game physical RAM or frame-time comparison was made.

Nine paired native captures compare original PNG `ImageTexture` references with generated full mips against the actual imported resources. Full-atlas, close-detail and oblique/distant views pass visual review for all three. Minor colour steps and grain are most visible in cafe interiors and frosted glass; windows, displays, shelves and structural edges remain readable without conspicuous new seams or severe blur. Isolated flat quads do not establish motion stability or every building's rendered appearance.

The focused native `--building-check` exits cleanly offscreen, including shared-material ownership, mip retention, **985 roof probes**, **320,031 facade edges**, **72 rendered terrain-boundary probes**, open spaces, asset details and footpaths. The C# build has **0 warnings / 0 errors**. Evidence is local under `evidence/building-compression-2026-11-17/`.

The local universal macOS .NET debug export passes the same **3,155,464-byte** atlas budget and filtered H3 offscreen: **3,385 m, four stops, 33 passengers**, no contacts, red-light violations, engine warnings or errors. It runs from `/private/tmp` without a source-project argument or external game script. Apple ad-hoc signing and final deep/strict verification pass. All **70 recorded source/data inputs** are unchanged; all **3,322 import sidecars** were checked, with only the three selected imports differing from baseline. Temporary export/project settings and solution/preset files were removed. The full self-test, manual driving, motion stability, other GPUs and distribution/notarization were not rerun for this change.

## Local rebuilds and startup memory

`just run` and `./run.command` print the checkout and HEAD, then use `dotnet build Antila.csproj --no-incremental` before Godot imports and launches. The rebuild includes uncommitted source files on disk even if their timestamps predate the last build. The revision identifies the checked-out commit only. The launcher leaves Git branches, the DVC cache and the Godot import cache in place. Godot can reuse unchanged imports. A build or import command that exits with an error stops the launch.

Run `just memory` (or `./run.command -- --startup-memory`) for a local report. It opens the initial map-only selector, samples the menu after at least twelve process frames and five seconds from the early sample, performs a diagnostic .NET collection, prints a final reading and quits. Ordinary play skips the diagnostic collection. Use `just run --headless -- --startup-memory` to measure the same selector with the dummy renderer.

- `rss` is the game process working set in MiB. The build and editor import run in separate processes. The macOS Activity Monitor Memory column measures physical footprint, which can differ from RSS.
- `managed` estimates .NET heap usage. The first readings include temporary objects. `godot` is Godot's debug static allocation counter. The renderer reports textures and buffers separately. These quantities overlap, so adding them does not yield process memory.
- Compare the same window size, renderer and machine. A short menu sample does not establish a steady driving budget or rule out later leaks.

### Tunnel lights during startup

Godot normally batches transform updates. During harbour scenery placement the game frees objects displaced by surveyed roads before the first frame. With pending light positions, the first removal coincided with a jump of about 638 MiB in Godot's allocation counter. Calling `ForceUpdateTransform()` immediately after adding each tunnel light reduced that jump to 14 MiB. This is consistent with avoiding temporary light and geometry pairings at the origin. Positions, ranges, shadows and layer masks are unchanged.

Matched runs used Godot 4.6.2 .NET, Linux, the Compatibility renderer with Mesa llvmpipe, a 1280 × 800 window, dummy audio and a fixed 60 Hz simulation step. The same 68,342 scene nodes were present at startup. The values below are process RSS in MiB.

| Checkpoint | Before | After |
| --- | ---: | ---: |
| Parks loaded | 1,190.4 | 1,190.8 |
| Harbour scenery placed | 1,958.9 | 1,378.6 |
| Ready, before the first menu frame | 2,426.7 | 1,846.5 |
| Menu, frame 12 | 3,776.9 | 3,155.8 |
| Menu after diagnostic collection | 3,707.3 | 3,086.4 |

At the menu the change saved about **621 MiB (16%)**. Both runs reported 391.9 MiB of textures and about 256 MiB of rendering buffers. Both managed heaps measured 199 MiB after collection. The headless baseline measured 1,671.9 MiB at frame 12. The graphics backend and the first rendered frames account for a substantial part of the remaining working set on this software renderer. A matching macOS comparison is still needed to quantify the savings there.

Local measurements and launcher checks are in `evidence/startup-refresh/`. See `native.log` and `lights.log` for the paired runs, `harbour.log` for the temporarily instrumented scenery pass, and `final-memory.log` for a repeat through the launcher.

### Survey loading and startup collection

The building loader indexes the top-level fields of each UTF-8 layout and parses one building or pavement patch at a time. Each row uses the original bytes and releases its JSON metadata before the next row. The eastern park loader uses the same approach for gardens. During play the terrain comes from the baked masks, so the park loaders skip constructing the paving triangles and pond cutouts used only by the generator. Baking and checking still use the complete source geometry.

The kerb lookup stores each road segment once. Nearby grid cells hold integer indices in the original traversal order, preserving the order of distance comparisons. After the world is built, a single blocking .NET collection compacts the heap before the first frame. This can add work to scene loading. Driving and building streaming do not trigger this explicit collection.

The following readings use the Linux setup above with the tunnel light fix already applied. Memory is process RSS in MiB. The menu reading precedes the profiler's separate diagnostic collection.

| Checkpoint | Before | Survey and kerb changes | With startup collection |
| --- | ---: | ---: | ---: |
| Buildings loaded | 879.3 | 837.2 | 838.7 |
| Parks loaded | 1,190.6 | 976.7 | 978.0 |
| Ready | 1,846.2 | 1,592.2 | 1,451.5 |
| Menu | 3,199.2 | 2,951.2 | 2,830.4 |
| Menu after diagnostic collection | 3,133.3 | 2,903.3 | 2,822.8 |

A repeat measured 2,872.5 MiB at the menu. Across the two runs, the menu used **327–369 MiB less (10.2–11.5%)** than the baseline. The managed heap after diagnostic collection fell from 199.0 to 51.7 MiB. All runs had 68,342 nodes, 391.9 MiB of textures and about 256 MiB of render buffers. The first rendered frames still add roughly 1.3 GiB on llvmpipe. These measurements do not establish macOS physical footprint, frame rate or long-session memory use. Some tests ran concurrently, so elapsed times are unsuitable for comparison.

Local logs in `evidence/startup-refresh/` are named `round2-baseline.log`, `round2-data.log` and `round2-compact.log` in column order. The repeat is in `round2-repeat.log`.

All 62 startup reports outside the memory counters matched the baseline. The three terrain masks matched the generator, including mipmaps. The eastern parks check covered 92 sites, 4,765 fixtures and 149 court colliders. H1, H2 and H3 completed all 15 stops without contacts or red-light violations. The map checks covered all eight Free Drive starts with mouse and keyboard input, restart and GPS. Eight 1280 × 800 UI captures with 3D disabled matched the prior PNGs byte for byte. See `round2-verify.log`, `round2-terrain.log`, `round2-parks.log`, `round2-routes.log`, `round2-guides.log` and `round2-input.log`.

The native building checks passed 1,072 roof collision probes, 325,548 facade edges, 72 rendered terrain boundary probes and the footpath and tunnel lighting checks. Streaming passed seven teleports, including background loading, eviction and return. See `round2-buildings.log` and `round2-streaming.log`.

### Street lamp batches

The [harbour street lamps](DECORATION_ASSETS.md#harbour-street-lamps) now share render instances by cell, shape and material. This removes 18,670 scene nodes at the menu. The number and placement of lamps are unchanged. Culling happens per group, so an intersecting cell can submit a few parts beyond the edge of the view.

The comparison uses a separate build of `af4c1434` and the same imported assets, Godot 4.6.2 .NET, Linux Compatibility renderer with Mesa llvmpipe, 1280 × 800 window, dummy audio and fixed 60 Hz step. The process readings come from `--startup-memory` before the diagnostic collection. macOS physical footprint and long-session memory use remain unmeasured.

| Measurement | Before | With batches |
| --- | ---: | ---: |
| Ready RSS, MiB | 1,493.1 | 1,389.5 |
| Menu RSS, MiB | 2,873.4 | 2,758.1 |
| Godot static allocations at menu, MiB | 624.3 | 545.1 |
| Scene nodes | 68,342 | 49,672 |
| Draw calls in the captured menu frame | 10,107 | 7,220 |

The menu used **115.3 MiB less RSS (4.0%)**. Another run with the same lamp rendering measured 2,758.2 MiB. Both versions reported 391.9 MiB of textures. Rendering buffers increased from 255.9 to 256.6 MiB. A separate trial grouping district trees and signal housings reached 2,770.6 MiB, so those changes were dropped. Draw counts are frame samples and do not establish a frame rate.

All three service routes and the Kwun Tong Town Centre drive completed without contacts. Native checks verified the submitted lamp transforms, 3,110 bus clearance queries, 1,072 roof probes, 72 rendered terrain edge probes and pedestrian paths. The Lai Po Road sign close-up matched at every pixel. The menu captures differed at 1,652 of 1,024,000 pixels with the live 3D scene behind the UI.

Local evidence in `evidence/ram3/` includes `original.log`, `final.log`, `direct.log`, `original-sign.log`, `final-sign.log`, the paired PNGs, `image-comparison.log`, `buildings.log`, `routes2.log`, `town2.log` and `guides.log`.

### First-drive loading

A fresh launch reads the street network, service alignments, stops and starting poses used by the map previews. The selector draws a map backdrop and one preview viewport. It releases the temporary kerb lookup after fitting service lanes. The driving overview maps, 3D models, terrain materials, building proxies, traffic, bus and audio wait for confirmation. The launcher still builds and imports the local checkout before starting the game.

The first service, Free drive start or guided shortcut runs the same ordered construction steps as the in-engine checks. Godot presents the loading screen between steps on the main thread. Percentages track construction milestones. A large asset can hold the indicator at one step for several seconds. The first bus reset loads detailed buildings at the chosen start. The bus and trip stay paused while the renderer prepares the first view. Returning to the selector keeps the shared world and resumes live previews. [Building details](BUILDING_STREAMING.md) continue to stream around the bus.

The following comparison uses the lamp batches in both runs, Godot 4.6.2 .NET on Linux, Mesa llvmpipe, Compatibility rendering, a 1280 × 800 window and dummy audio. It excludes the build and import processes.

| Before the first drive | Live city behind menu | Map-only menu |
| --- | ---: | ---: |
| Ready RSS, MiB | 1,389.5 | 291.1 |
| Rendered menu RSS, MiB | 2,758.1 | 347.9 |
| Scene nodes | 49,672 | 6 |
| Renderer textures, MiB | 391.9 | 13.0 |
| Renderer buffers, MiB | 256.6 | 8.2 |

The rendered menu used **2,410.2 MiB less RSS (87.4%)**. A repeat measured 347.7 MiB. The full `just memory` launcher measured 349.1 MiB after rebuilding and importing on the same system. Linux fell back to dummy audio on this machine. The menu became ready roughly 2.8 seconds after process launch in this run. The previous launch built the entire scene in about 50 seconds before showing the menu.

Driving still needs the shared city. The Tai Wai check measured 1,916.2 MiB after three process frames in Free drive. The first H1 service measured about 2,776 MiB in an external RSS sample after seven driving frames. These short samples depend on camera, location and renderer. They do not establish a sustained driving budget or a macOS physical footprint.

Run `just memory` for the cold menu. Run `just run -- --startup-memory --loading-check` to trace construction and measure the first Pak Sha Wan frames, then check reuse on a second service. The headless regression command is `just run --headless --fixed-fps 60 -- --loading-check`. The latter two commands automatically choose the drive.

Local evidence includes `evidence/ram3/final.log` for the baseline and `evidence/ram4/` for the new measurements. See `final.log`, `repeat.log`, `tai-wai.log`, `h1.csv`, `h1-loading11.png`, `h1-loading24.png`, `h1-drive.png`, `roam-location.png` and `shortcut-drive.png`. All 63 world construction reports matched the prior build after excluding diagnostic, selector and screenshot messages and allowing for the changed load order.

## Gameplay memory

After confirming a drive, the game keeps the shared city, roads, walk paths and clearance data in memory. It creates [nearby trees, benches and planters](DECORATION_ASSETS.md#local-scenery-during-a-drive) from their original models as the camera approaches. At the H1 start, 179 of 10,346 streamed placements needed live models. The first H1 view had about 29,360 scene nodes, down from 49,670. The skyline and camera far plane are unchanged. Central planting and signal heads now have 350 m and 450 m viewing ranges respectively.

The 6,180 × 3,724 district texture is shared by terrain and street paint. A distant start such as Tai Wai can skip it. The game estimates the farthest corner of the wider camera view using the viewport aspect ratio. It requests the texture when the district comes within 600 m of that reach, waits for completion inside 80 m and releases both bindings beyond 1,000 m. Teleports straight into the district load it synchronously. An ultrawide display can keep the texture loaded farther away. The global harbour and compact recreation textures remain available throughout the drive.

### Matched driving runs

The baseline was `ecb1e05d`. Both builds used Godot 4.6.2 .NET debug, Linux, GL Compatibility, Mesa llvmpipe, dummy audio and a 1280 × 800 window. Each row shows peak Linux process RSS during a drive in MiB. The rows within each group ran consecutively in one process. Free Drive started in a separate process.

| Drive | Before | After | Saved |
| --- | ---: | ---: | ---: |
| H1 | 2,936 | 2,624 | 312 |
| H2 | 3,068 | 2,779 | 290 |
| H3 | 3,075 | 2,782 | 292 |
| Free Drive, Tai Wai | 1,959 | 1,754 | 206 |
| Free Drive, Tsim Sha Tsui | 2,758 | 2,465 | 293 |
| Free Drive, Tai Wai return | 2,791 | 2,545 | 246 |
| Free Drive, Tsim Sha Tsui return | 2,864 | 2,724 | 141 |

Savings use the unrounded readings. The three services peaked at 2.72 GiB, down 9.5% from 3.00 GiB. The headless run peaked at 1,345 MiB during driving, down from 1,418 MiB. All 15 stops and 119 passengers were served without contacts or red-light violations. Physics, traffic and loading ran throughout 20 min 19 s of simulated driving. The software renderer drew 83 selected frames including launches, stop changes and 20-second intervals. The Free Drive test rendered every frame at two frames per simulated second over four six-second drives. RSS was sampled every 100 ms of wall time and at driving checkpoints. Including transitions, the Free Drive process peaked at 2,786 MiB, down from 2,865 MiB.

A separate test alternated between Tai Wai and Tsim Sha Tsui ten times. The sixth Tai Wai visit ended at 2,492 MiB, down from 2,879 MiB on the baseline. It still used 754 MiB more than the first visit despite returning to 28,522 nodes and nearly the same renderer counters. A separate Linux allocator diagnostic released 109–228 MiB of unused pages on return visits. Gameplay leaves allocator behavior unchanged. The remaining growth has no single confirmed cause. The baseline and first updated route runs both reported live Godot objects at shutdown. A verbose repeat identified a single zero-reference object and a pending `process_frame` name. Ending the sampler at the last stop cleared the warning in the final run.

After the wheel alignment fix, a final rendered repeat peaked at 2,766 MiB (2.70 GiB), 10.0% below the baseline. It collected the same 1,235 samples, 83 rendered views and all 15 stops. The table retains the first matched run for comparison. The two runs cannot isolate the effect of the wheel change on memory.

These are short local measurements. The software renderer contributes to process RSS, and macOS Activity Monitor uses different accounting. Sustained driving under 2 GiB remains unverified.

Run `just run -- --loading-check` to check the cold selector, Pak Sha Wan, a second service, district texture eviction and prefetch. Run `just run --headless --fixed-fps 60 -- --streaming-check` to check cell residency and clearance, and `just run -- --route-check` for the route checks; `--route=all` drives every service. Local evidence in `evidence/ram5/` includes the benchmark commands in `README.md`, the matched traces, `summary.csv`, `validation.log`, `report.html` and the separate `heap.log` diagnostic.

The final headless `--self-test` passed, including 76 physical harbour and district drives, both side-street turns, the six wheel hubs, all 14 signal junctions, collision and service checks. See `evidence/ram5/self-test.log`. The final rendered service repeat is in `finish.csv` and `finish.log`.

## Building and road marking memory

The game now switches detailed buildings to [skyline geometry](BUILDING_STREAMING.md#distant-skyline) beyond the local driving area. A 700 m loading radius and 900 m eviction radius replace 1,000 m and 1,500 m. The 250 m synchronous collision window is unchanged. The loader also [groups nearby harbour paint](ROAD_POLISH.md#harbour-marking-batches) after fitting ramps. Building facades can switch to the simpler model sooner, and distant lighting can differ slightly.

The first H1 camera comparison used the same 1280 × 800 window, 12 draws and no driving input. These are single-run measurements. The rows below add one change at a time.

| H1 view | Process RSS, MiB | Render buffers, MiB | Nodes | Draw calls |
| --- | ---: | ---: | ---: | ---: |
| `b037aafa` | 2,398 | 256.6 | 29,358 | 5,595 |
| Smaller detail window | 2,300 | 246.9 | 29,188 | 5,451 |
| Grouped harbour markings | 2,245 | 244.4 | 23,228 | 4,135 |
| Compact skyline | 2,128 | 180.5 | 23,228 | 4,132 |

A separate elevated view rendered 79,323 primitives with both the original and compact Kowloon skyline. The mean absolute colour difference was 0.18% of the channel range. The renderer retained the full original mesh for the seven ridge sections with adjusted heights.

### Service and Free Drive results

The following comparison uses the same Linux RSS and driving protocol as the [matched driving runs](#matched-driving-runs). The service baseline is the final `b037aafa` repeat. The earlier Free Drive baseline predates the wheel animation correction. The software renderer contributes to process memory, so these figures cannot predict macOS physical footprint. Each row reports peak RSS during a drive.

| Drive | Before, MiB | After, MiB | Reduction |
| --- | ---: | ---: | ---: |
| H1 | 2,613.7 | 2,339.5 | 10.5% |
| H2 | 2,765.6 | 2,396.8 | 13.3% |
| H3 | 2,766.4 | 2,397.9 | 13.3% |
| Free Drive, Tai Wai | 1,753.8 | 1,598.1 | 8.9% |
| Free Drive, Tsim Sha Tsui | 2,465.1 | 2,271.3 | 7.9% |
| Free Drive, Tai Wai return | 2,544.7 | 2,273.9 | 10.6% |
| Free Drive, Tsim Sha Tsui return | 2,723.8 | 2,418.4 | 11.2% |

The three rendered services peaked at 2.34 GiB. The headless driving peak fell from 1,345 to 1,170 MiB. The corresponding distance, time, elevation, passenger totals, stop indices and contact counts matched at all 1,235 scheduled checkpoints. Both modes served all 119 passengers at 15 stops without contacts or red-light violations.

Including transitions, the Free Drive process peaked at 2,506 MiB. A separate ten-switch test ended at 2,367 MiB in Tai Wai, down from 2,492 MiB. That was still 799 MiB above its first visit despite returning to the same 22,562 nodes. The changes lowered peak use while leaving substantial memory resident after a switch. Dense districts still exceed 2 GiB.

The native streaming check passed seven teleports, background loading, collision, eviction and return. The building check verified 1,072 roof probes and 145,920 facade edges. Eight approach drives and 499,327 bus envelope queries found no obstructions. Run `just run -- --streaming-check`, `just run --headless -- --building-check` and `just run --headless -- --harbour-clearance-check` to repeat these checks.

Local evidence in `evidence/ram6/` includes `report.html`, `summary.csv`, `baseline-summary.csv`, `validation.log` and `README.md` with reproduction commands. See `baseline.csv`, `r700.csv`, `batch.csv`, `sky.csv` and the standalone `flat.gd` renderer comparison for the individual changes.

A rendered repeat with verbose logging peaked at 2,310.8 MiB and matched the first run on all 1,235 gameplay checkpoints. The first run reported live Godot objects at exit. The verbose repeat exited cleanly. Both used the sampler that stops at the H3 terminus, so the warning is intermittent and its cause remains unconfirmed. The comparison uses the higher peak.

## World streaming

The game prepares a local window when the player confirms a drive or switches starting points. During a drive, road collision and [building detail](BUILDING_STREAMING.md) follow the bus. Terrain and scenery follow the camera. Turning the camera cannot remove the road under the bus. GPS, street names and route guidance keep the full road network.

The 1280 × 800 selector used 347.9 MiB of process RSS before a diagnostic collection. A separate cold launch used 1,365.3 MiB on the third rendered frame of Tai Wai Free Drive. The larger district texture stayed unloaded until the switch to H2. Run `just memory` and `just run -- --startup-memory --loading-check` to repeat the measurement sequence. The current check starts in Pak Sha Wan, so the historical Tai Wai figure is for a different location. The [driving results](#driving-results) use the same Linux software renderer.

The loader uses the bus heading and signed speed to look up to six seconds or 96 m ahead. Moving either the current or predicted position by 32 m refreshes the road and scenery queues. The loader requests objects 64 m beyond their nominal range and keeps them an extra 64 m to avoid flicker at the boundary. Each queue normally adds up to four cells and drops up to four per update, including while stationary. Objects within 32 m of entering range and explicit position resets bypass that limit. Road collision uses a 700 m nominal radius. Lamp batches use 1,500 m and [harbour paint](ROAD_POLISH.md#harbour-marking-batches) uses 1,800 m. Very distant lamps and lane dividers may disappear sooner. Street fittings, park props and Sha Tin woodland keep their previous visibility ranges.

### Terrain tile lifetime

In the original streaming build (`8cd26eab`), the first drive decoded the validated 9,964 × 6,734 RG8 harbour road and paving mask once. Godot copied the two finest levels into 1,333 individually compressed tiles. [Compact terrain imports](#compact-terrain-imports) now do that work before launch. The [tile codec](../Scripts/HarbourTileCodec.gd) keeps 3.7 MiB of compressed data in Godot and returns an image handle on each decode. This avoids a 170.6 MiB managed copy during loading and a temporary 130 KiB managed array per upload. The renderer keeps 49 fine and 25 medium slots plus the original coarser mip levels. It uploads up to two tiles per frame during a drive and fills the destination window immediately on a reset.

One-texel borders preserve bilinear filtering across tile edges. The shader uses the original image dimensions for the sampling gradients because the height rounds down at the second mip level. Where a diagonal view crosses the edge of the map, the shader uses the mip level selected by the existing lookup texture. It falls back to coarser coverage while a tile is absent. The source mask and DVC files are unchanged. The base terrain, main road meshes, placement records, shared models and skyline remain resident.

Run `just run -- --streaming-check` to compare tile contents, slot reuse and native texture readback. It also renders the production sampling function against the original texture at three locations with a return to the first. All 3,342,336 pixels across 51 views differed by less than 1/255 on Mesa llvmpipe. The original 48 views previously had 8,862 pixels at or above that threshold. Three additional views test the diagonal edge. In a wider test of 75 rotated views, 27 of 4,915,200 pixels differed by at least 1/255. All differences were below 1.1/255.

In four frozen gameplay views at 1280 × 800, the paged and original textures produced one-step channel differences in 1,619 of 4,096,000 pixels. No pixel changed by more than one step. Restoring the original test configuration reproduced the first capture exactly in each view.

The headless check skips rendering and still verifies source bytes, the managed allocation limit, predictive loading, bridge collision and eviction. See [road checks](ROAD_POLISH.md#harbour-marking-batches) for the live collision assertions. The standalone `--harbour-rg8-check` computes the Kowloon road file hash before using the production loader. It passed 710 windows and 186,122,240 GPU pixels. A separate copy with a modified road file correctly failed the hash check.

### Driving results

The table shows peak process RSS during each drive in MiB. The first column uses the earlier build on `52b31c7d`. Its two rendered service runs peaked at 2,397.9 and 2,310.8 MiB. The table keeps the higher run for consistency with the earlier measurements. The next column shows the first implementation of world streaming. The last two columns use the revised loader before and after the diagonal map edge correction.

All runs used the same assets, Godot 4.6.2 .NET debug on Linux and a 1280 × 800 Mesa llvmpipe window. Each service test rendered 83 frames across three consecutive services. Physics, passengers and streaming continued between draws. The four short Free Drive visits rendered every frame. The figures include software renderer memory and can vary between runs. macOS uses different memory accounting.

| Drive | Before streaming | Initial streaming | Revised loader | Final test |
| --- | ---: | ---: | ---: | ---: |
| H1 | 2,339.5 | 2,127.9 | 2,034.2 | 2,057.3 |
| H2 | 2,396.8 | 2,155.6 | 2,112.6 | 2,149.6 |
| H3 | 2,397.9 | 2,174.5 | 2,113.6 | 2,150.8 |
| Free Drive, Tai Wai | 1,598.1 | 1,430.1 | 1,392.4 | 1,395.5 |
| Free Drive, Tsim Sha Tsui | 2,271.3 | 2,029.9 | 1,977.0 | 1,995.3 |
| Free Drive, Tai Wai return | 2,273.9 | 2,048.4 | 2,017.2 | 2,019.3 |
| Free Drive, Tsim Sha Tsui return | 2,418.4 | 2,087.3 | 2,058.4 | 2,045.2 |

In the final test the service peak was 2,150.8 MiB, down 23.7 MiB from the initial streaming implementation and 247.1 MiB from the higher pre-streaming run. The matched headless service peak fell from 1,065.2 to 932.5 MiB. Including loading and transitions, Free Drive reached 2,262.4 MiB in the first test of the revised loader and 2,246.7 MiB in the final test.

Both rendered runs and the headless control matched the initial streaming build at all 1,235 service checkpoints for time, distance, speed, elevation, stops, riders and collisions. The bus served 119 passengers at 15 stops with no collisions or red-light violations. All 48 short Free Drive readings and 22 repeated-visit samples also matched on those measures. Background loads finished on different frames. In the final rendered service test node counts differed at 425 checkpoints by up to 50 nodes. Peak counts were 17,626 and 17,631 respectively. Headless counts matched throughout.

### Returning to the same district

The first ten-switch test ended at 2,172 MiB in Tai Wai, up from 2,072 MiB with the initial streaming version. Three additional pairs repeated the ten switches at 1280 × 800 with managed-memory readings enabled. The earlier build ran first in pairs 1 and 3. The table shows process RSS at the last visit, plus median managed memory across the three runs, all in MiB.

| Build | Pair 1 | Pair 2 | Pair 3 | Median RSS | Median managed |
| --- | ---: | ---: | ---: | ---: | ---: |
| Initial streaming | 2,068.8 | 2,078.7 | 2,127.8 | 2,078.7 | 204.3 |
| Revised loader | 1,995.8 | 1,997.3 | 2,180.4 | 1,997.3 | 110.1 |

Managed memory fell in all three pairs. Process RSS fell in two and rose in the third. A diagnostic collection after the last gameplay sample brought median managed memory to 68.0 MiB in both builds. The resulting median RSS was 1,996.7 and 1,974.1 MiB respectively. These tests demonstrate lower temporary allocations. They do not establish a fixed saving in process memory.

In a separate 640 × 400 run, the revised loader alternated between Tai Wai and Tsim Sha Tsui 120 times. Tai Wai used 1,274 MiB initially, then 1,906, 1,893, 1,901 and 1,896 MiB at switches 30, 60, 90 and 120. The process peaked at 2,227 MiB including transitions. Each location returned to the same node count with zero orphan nodes across all 121 visits. Memory settled above the first visit.

An isolated Linux build measured the allocator after ten switches at 1280 × 800. It used 1,992.4 MiB when driving ended and 1,968.7 MiB after a diagnostic managed collection. Asking glibc to return unused pages with `malloc_trim(0)` reduced RSS to 1,770.7 MiB while the node count remained 14,738. The allocator held some of the extra memory for reuse. This test does not account for all retained memory. The game leaves memory reclamation to the allocator.

### Repeated terrain updates

A separate 640 × 400 test alternated 31 short Free Drive visits between Tai Wai and Tsim Sha Tsui. Each visit involved four seconds of simulated driving and braking, with a single draw at the end. The last visit used 1,960.1 MiB, down from 2,128.0 MiB. The process high-water mark including transitions fell from 2,313.3 to 2,282.2 MiB. Both versions finished with 14,738 nodes and no orphan nodes. Releasing resources does not guarantee an immediate drop in process RSS.

With the bus and renderer idle, the test replaced the entire 74-slot window 90 times. In the first 30 replacements, before a test-only collection, RSS rose by 0.1 MiB compared with 156.9 MiB previously. The median update call took 4.69 ms compared with 5.95 ms previously. This measures full replacements on a shared CPU. During driving each frame uploads at most two tiles. The in-engine allocation check recorded 52,096 managed bytes for a full refresh, down from at least 9.4 MiB for the prior raw tile arrays. No forced collection runs during tile streaming.

A further 1,000 full replacements with no diagnostic collection increased RSS by 11.3 MiB. Godot static memory and the reported texture size stayed at 337.7 and 219.1 MiB. Another 200 crossings each loaded a single column of seven fine tiles over four updates. The median update took 0.16 ms and the 95th percentile was 0.32 ms across 800 calls. These figures exclude drawing the scene and the other world streaming tasks.

### Streaming verification record

The native and headless streaming checks covered seven resets, background loading or its headless equivalent, collision, eviction and return. A bridge probe used 86 of 976 road bodies. H1 used 423 of 16,426 prop placements and 54 of 3,687 detailed building chunks. The GPS and menu checks covered eight Free Drive starts, 30 guides, all three services and a 2880 × 1800 map resize. Render buffers rose from 172.5 to 204.5 MiB during the resize. All nine [restart cases](BUILDING_STREAMING.md#verification-and-memory) passed.

One existing check failed on this Linux software renderer in `8cd26eab`. The [compact park texture](#compact-terrain-imports) subsequently passed it. `--sparse-recreation-check` compared the separate park and sports-ground mask with its dense reference. All 77,011,247 source mip pixels matched. Both `52b31c7d` and `8cd26eab` flagged the same 88,198 of 214,433,792 GPU samples at the 1/255 threshold. All 144 reported per-view counts and the two reference screenshots matched between builds. Additional diagnostics found one sample at or above 2/255 and none at 3/255. The recreation sampler and threshold were unchanged in that comparison.

Local evidence in `evidence/ram8/` includes the offline `report.html`, the run commands in `README.md`, the two sets of drive peaks in `summary.csv` and `confirmation.csv`, all six repeat runs in `paired.csv`, the 121-visit sequence in `extended.csv`, and the known failure comparison in `sparse-comparison.csv`. The diagnostic runs that load dense references are separate from the gameplay measurements.

## Compact terrain imports

After restoring the DVC assets, `just run` builds the C# editor plugin before Godot scans the project. The plugin prepares three terrain resources in `.godot/imported/`. Further launches reuse this cache. The selector still waits for the player to confirm a drive before loading the world.

- **Harbour.** The [importer](../addons/terrain_masks/TerrainMaskImporter.cs) splits the two finest RG8 levels into 1,333 independently compressed tiles. The original lower levels and the compressed tiles travel together in a single resource. The game still checks the RG8 file against its manifest. A drive no longer decodes the full 170.6 MiB image or reads it back from the renderer. The camera window still has 74 slots and accepts at most two uploads per frame during movement.
- **District.** Of 799,795 patches in the two finest RGB levels, 68,610 are distinct including the neighbouring pixels used for filtering. A 4,096 × 1,280 atlas stores the lookup table and one copy of each 6 × 6 patch with a one-pixel border. The [sampler](../Assets/Materials/terrain-tiles.gdshaderinc) shares this atlas between the ground and road paint. Godot filters the other 11 original levels directly. Both textures follow the [same camera thresholds](#gameplay-memory) and are released together.
- **Parks.** The same sampler handles 392,364 patches spread over the four finest recreation levels. A 4,096 × 272 atlas holds 2,750 distinct 14 × 14 patches with one-pixel borders. A 512 × 440 texture preserves the remaining ten levels. The shader adjusts derivatives for the original image height of 7,051 pixels. Godot still checks the original three sparse resource hashes. Ordinary play uses the compact pair and the existing mip selection helper.

| Godot texture counter | Original MiB | Compact MiB |
| --- | ---: | ---: |
| District | 87.8 | 25.5 |
| Parks | 32.0 | 5.1 |
| Combined | 119.8 | 30.6 |

Each isolated unload returned to the same 8,220,963 bytes on the renderer. The unchanged 65,532-byte helper is outside the table. These measurements overlap process RSS. A distant start can already skip the district allocation in either build.

The short `.antmask` files contain SHA-256 digests. The district and recreation digests cover original RGB pixels including mipmaps. The harbour digest covers `harbour-rg8.res`. A full terrain bake updates all three. The targeted `--sparse-recreation-bake` and `--harbour-rg8-bake` commands refresh their respective digests. Keep markers, import sidecars and matching metadata in Git and binaries in DVC. After a digest mismatch, check the DVC checkout before regenerating anything. Changes to the packed layout need a matching importer version, shader and checks.

The [editor plugin](../addons/terrain_masks/TerrainMaskPlugin.cs) retries invalid or outdated imports once after the first filesystem scan. A clean import processed all 3,767 models and three masks. A repeat processed none of them. On a project with its model cache already present, updating all three masks took the editor process to 1,232.4 MiB peak RSS. A warm import peaked at 746.3 MiB. These processes exit before the game starts. Supplying bad digests in an isolated copy failed all three imports. Correcting them restored the cache. In a separate test, repairing just a damaged harbour file rebuilt only that resource, including when the marker itself had not changed. The recovered files were byte-identical to the originals.

The [background loader](BUILDING_STREAMING.md#background-loading-and-release) also changed. It takes district and building resources from completed .NET tasks to avoid retaining Godot 4.6.2 load tokens. The load and eviction distances, shared materials, per-frame budgets and synchronous physics window are unchanged.

### Matched drive measurements

The reference is `8cd26eab`. The tests used identical assets, Godot 4.6.2 .NET debug on Linux, Mesa llvmpipe in Compatibility mode, dummy audio and a 1280 × 800 window. Each service run drove H1, H2 and H3 consecutively with 83 scheduled draws. Each short Free Drive visit rendered every frame. RSS was sampled every 100 ms and at driving checkpoints. Active peaks cover the interval between the first and last checkpoint in a drive. Whole-process peaks use the Linux high-water counter and include loading and switches. All values are MiB. Software rendering contributes to RSS and macOS physical footprint uses different accounting.

| Peak RSS | Reference 1 | Local 1 | Saved 1 | Reference 2 | Local 2 | Saved 2 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| H1–H3 active | 2,064.7 | 1,873.1 | 191.6 | 2,025.3 | 1,911.2 | 114.1 |
| H1–H3 whole process | 2,065.8 | 1,873.4 | 192.4 | 2,026.1 | 1,911.2 | 114.8 |
| Free Drive active | 2,137.8 | 1,891.7 | 246.1 | 2,061.0 | 1,895.0 | 166.0 |
| Free Drive with switches | 2,271.9 | 1,892.1 | 379.8 | 2,263.1 | 1,895.3 | 367.8 |

Both builds followed the same paths in two independent launches per scenario. Each pair matched at all 1,235 service checkpoints and all 48 Free Drive checkpoints for simulation time, distance, speed, elevation, stop index, passengers and collisions. Each service run handled 119 passengers at 15 stops with no contacts or red-light violations. Background jobs finished on different frames, with peak differences of 40 nodes in the first service comparison and 50 in the second.

Using the same reference recordings, the terrain changes alone saved 86.8–98.4 MiB during service and 240.5–333.3 MiB across Free Drive including switches. Process memory varies between launches, so subtracting these savings from the combined figures would give an unreliable estimate of the loader’s effect. Godot logged a live-object warning at shutdown in one of four reference runs and two of four terrain-only runs. It logged none in the four combined runs. The [isolated loader tests](BUILDING_STREAMING.md#background-loading-and-release) check for retained resources directly.

A separate selector launch measured 347.6 MiB on the reference and 347.0 MiB after the terrain changes. Both reported 13.0 MiB of textures and 8.2 MiB of buffers. Neither had loaded terrain. In a separate cold drive from Tai Wai, the process high-water reading by the end of harbour setup fell from 790.7 to 405.5 MiB. On the third rendered frame after loading the rest of the city, RSS was 1,353.2 and 1,337.1 MiB respectively.

Three more runs per build alternated Tai Wai and Tsim Sha Tsui ten times. Median process peak fell from 2,220.9 to 1,839.3 MiB. Median RSS after returning to Tai Wai fell from 2,017.4 to 1,839.2 MiB. The median increase from the first Tai Wai visit to the last was still 557.6 MiB locally. All 66 paired driving and node-count samples matched, with 14,738 nodes and no orphan nodes at the end.

A 31-visit run at 640 × 400 drew once per visit. Peak RSS fell from 2,111.9 to 1,749.7 MiB, with final readings of 1,907.7 and 1,749.5 MiB. The local build began at 1,201.8 MiB. On every return to Tai Wai, Godot reported 110.0 MiB of textures, 144.5 MiB of buffers, 14,738 nodes and 7,030 resources. These counters overlap. These counts stayed constant after the first return, while RSS could still grow.

### Verification

Run `just run --headless --fixed-fps 60 -- --loading-check` for the selector, cold drive, eviction and warm prefetch. Use `just run --headless -- --terrain-mask-check` or the full `--self-test` to compare imported pixels, borders and coarse levels against the canonical masks. Run `just run -- --streaming-check` with the native renderer to test tile reuse, camera changes, collision, paint cutoffs and texture filtering. These diagnostic checks intentionally load the large reference images. Measure ordinary drives separately.

The final local build passed `--self-test` with 380 success markers, including 76 streaming paths, 499,327 bus clearance queries and all three services. The workspace launcher rebuilt with zero compiler warnings or errors and passed `--streaming-check` after the background loader change. The ExportRelease build also compiled cleanly. DVC status was unchanged after the tests.

On this renderer all 12,451,840 district samples in 190 views and 3,342,336 harbour samples in 51 views differed by less than 1/255. A further 665 rotated district views flagged six of 43,581,440 samples at that threshold. All six differences were below 1.5/255. Every road-paint decision matched.

Run `just run -- --sparse-recreation-check` for the dedicated park comparison. The new sampler passed all 214,433,792 GPU comparisons under the original 1/255 threshold. All 77,011,247 source mip pixels matched exactly. The dense and compact captures had identical SHA-256 digests. The dedicated `--harbour-rg8-check` also passed 186,122,240 samples across 710 views. The building check passed 1,072 roof probes, all 72 play-area boundary probes and asphalt priority.

A separate test froze six real 1280 × 800 scenes and rebound the two original shaders, their original textures and the matching metadata. H1, H2, H3 and the H1 return differed by 568, 0, 529 and 568 pixels, all by one RGB step. Overhead comparisons of courts in Mong Kok and East Kowloon matched exactly. Blanking the relevant mask affected every view. Restoring the local textures reproduced each initial frame exactly.

In the frozen H1, H2 and H3 views, each shader configuration submitted the same draw calls and primitives. Each timed draw and image readback followed an untimed warmup. Across six samples per configuration per view, median time changed by −0.2% on H1, +3.1% on H2 and +0.9% on H3. The ranges overlapped in all three views. These measurements cover Linux software rendering and cannot predict frame rates on a Mac.

With the terrain changes alone, the headless restart check restored 3,796 city meshes, 55 collision shapes and 54 detailed chunks across the initial launch and nine reloads. Peak RSS fell from 1,335.8 to 1,162.4 MiB. With the new loader as well, two immediate restarts and a quit after requesting district and building resources completed without errors. The separate `--map-guides-check` passed all eight Free Drive starts with keyboard and mouse, 30 guided shortcuts and all three service maps. The map check under a Mesa OpenGL 4.1 core context refreshed the map after a resize from 1440 × 900 to 2880 × 1800. Godot reported 172.5 and 204.5 MiB of render buffers, both under its 512 MiB test limit.

### Memory after leaving the district

An earlier three-visit test with the district and harbour changes ran the same menu inputs and four seconds of acceleration and braking in each location. At six checkpoints the simulated bus state and node counts matched in all three processes. Each row shows end-of-visit RSS in MiB before any test-only garbage collection.

| Rendering mode | First Tai Wai | Tsim Sha Tsui | Return to Tai Wai | Increase |
| --- | ---: | ---: | ---: | ---: |
| Headless | 765.8 | 768.6 | 768.9 | 3.1 |
| Graphics resources loaded, drawing disabled | 978.3 | 1,018.2 | 1,018.5 | 40.2 |
| Two draws per visit | 1,346.6 | 1,838.3 | 1,840.5 | 494.0 |

The largest increase followed drawing the dense scene. Process RSS includes memory retained by the allocator and the graphics driver after the scene releases its textures.

In a diagnostic Linux project, two more 1280 × 800 runs ended at 1,888.4 and 1,858.3 MiB. Managed collection reduced these readings by about 19 MiB each. Asking glibc to return unused memory with `malloc_trim(0)` then released 301.9 and 302.0 MiB. At 2560 × 1600, the return visit used 2,099.5 MiB, falling to 2,080.7 after collection and 1,772.0 after the trim. All three visits finished with 14,738 nodes. The diagnostic ran after the drive stopped, so it does not establish a safe way to reclaim that memory during play. It includes memory that may already have been reusable before the first visit. The game does not call `malloc_trim`.

Two further pairs tested the combined changes at 640 × 400. Each pair compared a single visit with 31 visits in separate processes. The second pair reversed the order. After the first visit a trim could already release 56.8 and 68.9 MiB. After 31 visits it released 214.7 and 201.5 MiB. Subtracting the single-visit controls leaves 157.9 and 132.6 MiB of extra reclaimable memory. The longer runs still used 437.1 and 376.3 MiB more after collection and trimming.

In the 31-visit runs, the changes in RSS over the final ten switches were 0.0, +55.5 and +0.1 MiB across the main test and two diagnostic repeats. A separate teardown comparison dropped the entire driving scene after one or 31 visits, drew a fresh selector, collected twice and trimmed again. All four processes ended with six nodes, four resources, no cached terrain imports, 11.1 MiB of textures and 52.2 MiB of buffers. Even then, the longer runs used 334.4 and 384.5 MiB more than their controls. Ordinary Tab switches keep the world for quick reuse.

### Native allocation profile

A separate Heaptrack 1.5 run recorded outstanding native allocation requests by library at 640 × 400. These figures measure requested bytes, which differ from process RSS. The allocations still live after closing the driving scene and trimming were 426.6 MiB larger in Mesa after 31 visits than after one visit. The corresponding difference in allocations attributed to Godot was 0.8 MiB. At shutdown, outstanding Mesa allocations fell to about 0.1 MiB in both traces.

Matching the stacks to Mesa 25.0.7 debug symbols attributed 273.3 MiB of the difference to triangle setup, 39.1 MiB to other llvmpipe scene data and 97.7 MiB to texture allocations. The software driver [reclaims finished work when a scene is reused](https://gitlab.freedesktop.org/mesa/mesa/-/blob/mesa-25.0.7/src/gallium/drivers/llvmpipe/lp_setup.c#L79-116). [Cleanup](https://gitlab.freedesktop.org/mesa/mesa/-/blob/mesa-25.0.7/src/gallium/drivers/llvmpipe/lp_scene.c#L223-322) releases resource references and frees the extra data blocks. A drop in live game nodes can therefore precede a drop in driver memory.

With three llvmpipe workers, two 31-visit profiles had 619.3 and 558.9 MiB of outstanding Mesa allocations after teardown. For a diagnostic run with [synchronous rasterization](https://gitlab.freedesktop.org/mesa/mesa/-/blob/mesa-25.0.7/src/gallium/drivers/llvmpipe/lp_rast.c#L1108-1124), the corresponding reading was 173.6 MiB. Godot accounted for 169.9–170.2 MiB across these three profiles. Thread scheduling changes how quickly a software driver can draw. The game does not override it.

The savings remained visible in two more unprofiled ten-switch comparisons at 1280 × 800 with synchronous software drawing. Peaks fell from 1,612.6 to 1,381.3 MiB and from 1,581.5 to 1,370.9 MiB. The differences at the final return were only 26.7 and 7.1 MiB. All 44 paired checkpoints matched for driving state and node counts. This gives stronger evidence for reducing peak memory during switches than for predicting a fixed saving after returning. The next useful comparison for macOS is a native graphics trace and process physical footprint over the same drive.

Local evidence in `evidence/ram9/` includes an offline `report.html`, reproduction commands in `README.md`, the per-drive measurements, gate logs and the loader stress test in `loader-results.csv`. Measurements cover the game process unless labelled as editor runs.

## Free Drive return test

Run from the project root with the same display settings for both builds. The launcher rebuilds the local checkout and imports changed assets first. Each invocation starts a new game process. Use different filenames for each recording.

```sh
just memory --resolution 1280x800 2>&1 | tee menu.log
just memory-drive --resolution 1280x800 2>&1 | tee drive.log
just memory-drive --resolution 1280x800 --disable-render-loop 2>&1 | tee scheduled.log
just memory-drive --headless 2>&1 | tee headless.log
```

The menu test samples the selector and exits before loading the city. For a normal menu reading, use `ANTILA_MEMORY menu` before the diagnostic garbage collection. The first driving command draws every frame. The second draws the selector and two frames per visit, at ticks 60 and 240. The third runs without graphics. Compare runs in the same mode. Both recipes accept Godot options. Add `--audio-driver Dummy` on a machine without audio hardware. A fixed 60 Hz simulation makes the drive repeatable even on slow machines. Timing these runs does not measure interactive frame rate.

Each run starts on the cold selector. The test takes the Free Drive card to Tai Wai, switches to Tsim Sha Tsui and returns to Tai Wai twice. At each start the bus accelerates for 160 ticks and brakes for 80. It must cover 7–9 m, stop and avoid collisions. Each `ANTILA_DRIVE_VISIT` line includes distance, contacts, building chunks, pending loads, scenery and road cells, district texture residency, resource count and orphan nodes. The last `ANTILA_DRIVE_MEMORY_OK` line gives the change between visits 1 and 5. The test uses the usual initial scene cleanup and adds no forced collections while driving.

The `ANTILA_MEMORY` lines report the game process in MiB. Linux and Windows include peak working set. On macOS, compare `footprint_mib` and `peak_footprint_mib` from [Apple’s process usage counters](https://github.com/apple-oss-distributions/xnu/blob/main/bsd/sys/resource.h). The peak is cumulative from launch. If a call fails, the line includes `footprint_unavailable_errno`. Keep RSS separate from physical footprint. Managed memory, Godot’s internal allocations, textures and buffers overlap with process memory. Adding them double-counts bytes. The macOS structure layout and error handling were checked against a native fixture on Linux. A physical Mac measurement is still needed.

### What stays loaded

The game keeps the shared city available between trips. Each Tsim Sha Tsui visit in this test had 54 detailed building chunks and the district texture. Each return to Tai Wai ended with zero detailed building chunks, zero pending building loads, the district texture released and zero orphan nodes. The node count returned to the initial Tai Wai value for that build.

The skyline is still visible from a distance. The game now [compacts the proxy meshes](BUILDING_STREAMING.md) one pack at a time. The [tactile paving](FOOTPATH_POLISH.md) keeps all 416 ochre bases and streams the fine studs in 19 groups near the camera. The [local GPS](ROUTES.md#map-drawing) draws nearby streets directly. Whole-region textures are only prepared when a player opens the regional map or a guided itinerary.

In two pairs of 640 × 400 Linux allocation traces with one draw per visit, the paving and skyline changes reduced outstanding Mesa requests on the final visit from 799.3 to 644.7 MiB and from 724.2 to 645.6 MiB. The pairs ran in opposite orders. Godot’s native requests were 415.6 and 415.3 MiB in both pairs. These figures are allocation sizes from Heaptrack. The process measurements below use RSS.

In a separate test each version reloaded a fresh selector after five visits, three times. After diagnostic collections each fresh selector had six nodes, four resources and no cached assets among 3,915 paths checked. One pavement texture cleared on the third collection in the paving build. Rendering buffers remained at 52, 76 and 78 MiB after successive reloads in both versions. The renderer can retain memory after the scene releases resources.

### Free Drive results

These runs used Godot 4.6.2 .NET, C# Debug and GL Compatibility on Linux with Mesa 25.0.7 llvmpipe. Each build adds to the preceding one. Main is `8cd26eab` with the recorder. Terrain adds compact imports and background loading. Paving adds the local studs and earlier skyline cleanup. Combined also changes how the HUD draws and caches maps. The source assets are identical. Several isolated game instances shared this software renderer. The numbers describe individual process memory on this machine.

In menu-only runs with silent audio, main used 336.5 MiB RSS at 1280 × 800 and 413.7 MiB at 2880 × 1800. The combined version used 334.6 and 406.3 MiB. Each version ran once at each size, so the small differences can include run-to-run variation. These settled samples came before the menu test’s diagnostic collection. Godot reported 13.0 and 50.7 MiB of textures respectively, and 8.2 MiB of buffers at both sizes.

At 1280 × 800 with every frame drawn, the table gives resident memory in MiB at the selector and after each drive. The peak is the process high-water mark up to the final sample. TW is Tai Wai and TST is Tsim Sha Tsui. Each build ran once.

| Build | Selector | TW 1 | TST 1 | TW 2 | TST 2 | TW 3 | Peak |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Main | 347.8 | 1,407.1 | 2,026.6 | 2,033.5 | 2,041.8 | 2,049.2 | 2,255.0 |
| Terrain | 347.5 | 1,369.2 | 1,923.5 | 1,929.5 | 1,941.8 | 1,947.9 | 1,954.0 |
| Paving | 347.1 | 1,354.6 | 1,834.8 | 1,842.9 | 1,870.5 | 1,877.3 | 1,881.2 |
| Combined | 318.5 | 1,242.2 | 1,727.9 | 1,737.3 | 1,776.2 | 1,788.1 | 1,788.1 |

Compared with main, the combined build used 164.9 MiB less on the first drive, 261.1 MiB less on the last return and 466.9 MiB less at peak. Within the combined run the last return was 545.9 MiB above the first drive.

Separate runs compared window sizes with two draws per visit. The numbers are **first drive / last return / peak** in MiB. Each graphical entry averages two runs. The headless column gives one run without graphics per build.

| Build | 1280 × 800 | 2880 × 1800 | Headless |
| --- | ---: | ---: | ---: |
| Main | 1,291.8 / 1,896.5 / 2,099.6 | 1,578.0 / 2,282.4 / 2,452.5 | 785.4 / 818.1 / 967.8 |
| Terrain | 1,300.0 / 1,812.7 / 1,812.7 | 1,565.4 / 2,149.1 / 2,149.1 | 780.8 / 784.1 / 843.0 |
| Combined | 1,196.1 / 1,577.7 / 1,577.7 | 1,423.9 / 1,915.2 / 1,915.2 | 738.4 / 751.9 / 794.7 |

### Longer runs

At 1280 × 800 the test started in Tai Wai and cycled through all eight Free Drive places three times. Each visit drew at the end of a four-second drive. The second circuit also opened Shift+M at every stop. Each run had 25 visits. The first four readings below are from Tai Wai. All three builds matched in position, distance, speed and contacts at each visit. The 24 regional texture hashes matched. The combined build rose another 24.3 MiB over its last circuit, so the shorter loop below cannot establish a memory ceiling for the entire city. Values are in MiB.

| Build | First drive | First return | With overview | Last return | Peak |
| --- | ---: | ---: | ---: | ---: | ---: |
| Main | 1,294.1 | 1,969.6 | 2,013.5 | 2,021.5 | 2,226.8 |
| Terrain | 1,265.8 | 1,780.0 | 1,881.0 | 1,906.8 | 1,906.8 |
| Combined | 1,158.7 | 1,606.0 | 1,698.0 | 1,722.3 | 1,722.3 |

On the incline in Sham Tseng the stationary bus oscillated vertically by about 34 mm while physics ran. We reproduced this on main with the map closed. All 2,904 height readings matched at corresponding active ticks in headless tests with and without a pause on both builds. The bus never moved horizontally and held its transform while paused.

A separate run alternated Tai Wai and Tsim Sha Tsui 30 times at 640 × 400, drawing once per visit. The last column gives the change in RSS at Tai Wai over the last ten switches in MiB.

| Build | First drive | First return | Last return | Peak | Last ten |
| --- | ---: | ---: | ---: | ---: | ---: |
| Main | 1,245.1 | 1,603.2 | 1,840.8 | 2,048.3 | -3.0 |
| Terrain | 1,212.5 | 1,575.2 | 1,768.7 | 1,768.7 | 9.1 |
| Combined | 1,139.8 | 1,388.4 | 1,637.2 | 1,637.2 | 0.8 |

A 61-visit headless run measured cumulative managed allocation using `GC.GetTotalAllocatedBytes(false)`. Reusing the unchanged selector preview cut allocations over 60 switches from 516.1 to 166.4 MiB. Generation-zero collections fell from 33 to 11. The combined run used 739.6 MiB RSS initially, 762.6 at visit 21 and 766.8 at visit 61. The last six Tai Wai readings spanned 0.2 MiB. Three diagnostic collections after the last visit reduced RSS to 740.4 MiB. Temporary allocation and resident memory measure different costs.

In a further pair of 31-visit Heaptrack recordings, live Mesa allocations on main grew by 439.4 MiB between the first and last visits. They grew by 232.7 MiB on the combined build. Live Godot allocations grew by 5.0 and 9.7 MiB respectively. On the combined build the driver held 719.6 MiB at the last stop, 328.7 MiB after replacing the city and collecting, and 0.1 MiB at process shutdown.

The matching Mesa debug symbols identified 148.4 MiB of the combined build’s increase as llvmpipe scene blocks. Triangle setup accounted for 119.5 MiB of that figure. The driver held 153.8 MiB of scene blocks even after the city was replaced by a fresh selector. Texture allocation stacks grew by 120.4 MiB on main and 3.0 MiB on the combined build. These numbers describe the software renderer’s allocation requests. They exclude the game’s own objects.

After the last stop in the same trace, a diagnostic managed collection and glibc heap trim reduced RSS by 291.7 MiB with the city still loaded. Live Mesa requests stayed the same. Live Godot requests fell by 1.1 MiB. The process can hold reusable memory after the assets have gone. The diagnostic step runs only in this probe. These traces cannot measure the Apple driver or the macOS allocator.

### Driving and display checks

The H1, H2 and H3 service runs matched both main and the terrain version on all 1,235 samples of time, distance, speed, stop index, passenger count, bus height and contacts. The run served 119 passengers at 15 stops without contacts or red-light violations. Each version drew 83 frames on a schedule and at stops. The table gives the highest RSS sampled on each service. The game ran all three routes in sequence, with readings roughly once per simulated second and at stops.

| Service | Main (MiB) | Terrain (MiB) | Combined (MiB) | Saved vs main (MiB) |
| --- | ---: | ---: | ---: | ---: |
| H1 | 1987.6 | 1916.5 | 1718.4 | 269.2 |
| H2 | 2032.8 | 1962.5 | 1799.0 | 233.8 |
| H3 | 2036.6 | 1965.8 | 1800.7 | 235.9 |

Across seven frozen paving comparisons, 9 of 15,488,000 pixels differed. The 1280 × 800 crossing and cab views matched exactly. Removing the studs changed 4,522 pixels in the crossing control. The H1 and H2 views submitted 49.2% and 56.7% fewer primitives respectively. The H3 count stayed unchanged.

With 3D disabled, 26 overview and 48 selector frames matched the respective earlier builds at standard and double resolution. Another 168 pairs matched on first use, reopening and changes of scale. At the 724 px preview width, rejecting offscreen roads before projection reduced median H1 thread time from 101.0 to 11.8 ms and managed allocation from 6.01 to 0.35 MiB in six geometry runs per version. Drawing and readback are excluded from these thread times.

### What it costs to open a map

The HUD draws the regional overview and the guide inset on first use while the bus is paused. These measurements cover the time in milliseconds between input and the first captured frame, including drawing and reading the image back. They compare Paving with Combined, with 3D disabled. Each combination ran twice in opposite build orders. The table gives the mean of both runs. The first driving HUD frame took 380 ms on Paving and 81 ms on Combined at 1440 × 900. At 2880 × 1800 it took 531 and 123 ms. These timings isolate the HUD. Hardware input latency may differ.

| Window | View | Paving, first | Combined, first | Combined, reopen |
| --- | --- | ---: | ---: | ---: |
| 1440 × 900 | Regional | 45 | 305 | 34 |
| 1440 × 900 | Itinerary | 154 | 307 | 30 |
| 2880 × 1800 | Regional | 114 | 536 | 104 |
| 2880 × 1800 | Itinerary | 263 | 376 | 101 |

The game keeps the finished textures after first use. In an experiment we shrank the two large maps to 2 × 2 when closed and redrew them on demand. Across eight cycles this freed about 8.65 MiB of reported texture memory at both window sizes. Renderer buffer usage stayed flat. In five cycles the process RSS changed by less than 0.1 MiB. The three larger drops were all on the first attempt in a process. None of the four repeat attempts reduced RSS. Reopening incurred the drawing cost again. The experiment stays outside gameplay.

The final Debug and ExportRelease builds had zero warnings and errors. The full headless self-test completed with 381 success markers. The GL 4.1 checks passed with 124.6 MiB of render buffers initially and 200.5 MiB after the 2× resize. The GPS, loading, 30 guided shortcuts, three services, streaming, collision and terrain checks passed. All 19 GPS captures matched the earlier images. DVC status was clean before and after the measurements.

See `evidence/ram10/` in the measurement workspace for the offline report, commands, recorded counters, images and verification scripts.

## Map lines as one polygon — 1 January 2027

`DrawMultiline` builds each soft line from nine quads, which take 18 canvas instances of 128 bytes. The Compatibility renderer keeps the instances in three buffers that take turns, each as large as the largest canvas it ever held. With every district on the regional overview, the maps alone held more than 180 MiB. The HUD now draws all lines of one road class as a single polygon with the same soft edges (`DrawMapStrokes` in `Hud.MapGeometry.cs`). Its buffers go with the canvas after the frame.

| Render buffers (MiB), limit 512 | World loaded | Maps open, 1440 × 900 | After the resize to 2880 × 1800 |
| --- | ---: | ---: | ---: |
| With Tsuen Wan District, `DrawMultiline` | 360.3 | 541.0 | 605.0 |
| With Tsuen Wan District, polygons | 359.3 | 371.0 | 371.0 |

Before Tsuen Wan District the same machine read 316.8 MiB at the start and 547.5 MiB after the resize. The figures come from `--map-buffer-check` on Mesa llvmpipe; another driver gives others. In eight pairs of map images, at most 2.1% of the pixels differ, each by one level of 255.
