# Building streaming — 30 October 2026

Detailed buildings load around the bus. The current manifest contains 3,687 independently loadable render and collision pairs. Selection uses their actual world-space mesh bounds, including buildings extending beyond nominal 128 m cells. Detail loads within 700 m. The loader can keep recently visited chunks out to 900 m to avoid repeated loads at the edge. The 200 m gap spans four 50 m movement checks. Up to eight background requests prepare approaching chunks. At most two completed chunks are instantiated per physics tick during normal driving. A synchronous 250 m critical window prevents physics from outrunning collision loading.

The [world streaming system](STARTUP_PERFORMANCE.md#world-streaming) projects the bus position six seconds ahead, up to 96 m, including reverse travel. The loader gives the current window priority. It counts the render and collision vertices in the building manifest, including outstanding requests when planning prefetch. A soft budget of 1.8 million vertices limits speculative loads and trims the farthest cached detail first. Required nearby geometry can exceed the budget in dense neighbourhoods. The loader normally releases up to four chunks per physics tick and finishes queued work when the bus stops. Teleports prepare the destination synchronously.

The [cold selector](STARTUP_PERFORMANCE.md#first-drive-loading) uses only the road map. Detailed chunks and skyline proxies first load when a drive is confirmed. Every `BusController.ResetAt` prepares the destination before changing position, covering subsequent live previews, service starts and exploration shortcuts. Scene teardown drains pending requests, frees detailed nodes and disposes their owned mesh/material/shape wrappers. Three shared facade/shopfront textures survive chunk eviction. Global road, roof and stop checks prepare their probe regions; camera-only captures prepare the viewed region. Checks continue to use real imported collision, with no all-city detail mode.

Low-detail skyline proxies remain globally resident and use the original collision wall/roof geometry without physics or textures. Each proxy hides while its detailed counterpart is resident. Distant storefronts, facade colours, parapets and rooftop fittings are intentionally omitted from these proxies. The government footprint/height data, detailed vertices, UVs, materials and collider geometry remain unchanged.

## Background loading and release

Godot 4.6.2 can [report completion](https://github.com/godotengine/godot/blob/4.6.2-stable/core/io/resource_loader.cpp#L406-L430) before a [worker releases its load token](https://github.com/godotengine/godot/blob/4.6.2-stable/core/io/resource_loader.cpp#L487-L488). Taking the result in that interval can leave the resource cached. In a stress test, three batches of 768 different building scenes left 22, 20 and 17 scenes cached after the caller disposed every result. The same number of zero-reference objects appeared at shutdown. A second test reproduced this with plain resources in an otherwise empty project.

The [streamer](../Scripts/Main.BuildingStreaming.cs) now calls the synchronous resource loader on .NET background tasks and takes results only after those calls return. The main thread owns scene creation, material changes, collision and eviction. The district terrain prefetch uses the same mechanism. An immediate jump, a collision-critical load or scene shutdown can wait for unfinished work. During these waits the main thread [services rendering requests](https://github.com/godotengine/godot/blob/4.6.2-stable/core/io/resource_loader.cpp) so a single-threaded renderer can continue an upload. A normal prefetch checks for a completed task without waiting.

All three repeats with the new loader released all 768 discarded building scenes. This test deliberately makes resources arrive in bursts and measures lifetime. Its peak RSS varied between launches. See [the drive measurements](STARTUP_PERFORMANCE.md#compact-terrain-imports) for whole-process memory. The focused `--streaming-loader-check` also checks a missing file, retries after repairing it and verifies that 32 discarded loads leave no cached scene.

When the game adjusts a building to the terrain, it copies the materials on visible meshes. Collision meshes only need their triangles. Copying their default material kept a reference in the Godot cache after each unload until the .NET garbage collector ran. Three passes over the 229 adjusted cells left zero collision materials cached after the change. The test also verified the 3,033 visible surface materials and the triangle counts of all 687 collision shapes.

## Distant skyline

During first-drive loading, the builder opens each skyline pack when its first chunk appears in the manifest. It replaces each eligible mesh with the compact geometry and releases its reference to the original immediately. This keeps the full-size meshes of earlier packs out of the next pack's loading step. The skyline stays visible across the map and the detailed building window still follows the bus.

Godot imports a second mesh for shadows that shares corners between neighbouring walls and roofs. For flat, untextured neutral concrete, the skyline can render that smaller mesh directly. The shader derives the face normal from the view-space triangle. It cools the concrete walls and adds faint storey bands that fade with distance, keeping the harbour skyline legible from the Peak. The 229 meshes fitted to the terrain and street clearances keep their adjusted geometry and use the same shading. On [Hong Kong Island](HONG_KONG_ISLAND.md#sources-and-modelling), 133 retained building lots have recessed ground floors. The game moves each building’s detail, collision and skyline together, then builds the supports around the street below.

The current pack reuses the compact geometry for 3,458 of 3,687 proxies, removing 2,962,711 render vertices from their main geometry. The engine reports these counts in `ANTILA_SKYLINE` and checks that vertex use falls and that building detail replaces each corresponding proxy. The original Blender and glTF assets are unchanged. See [the gameplay comparison](STARTUP_PERFORMANCE.md#building-and-road-marking-memory).

## Regeneration

After exporting changed government building models through Blender MCP, run:

```sh
python3 Tools/split_building_chunks.py
python3 Tools/split_building_chunks.py --self-test
python3 Tools/split_building_chunks.py --check
./run.command --headless -- --streaming-loader-check
./run.command --headless -- --streaming-check
```

The standard-library packer copies existing glTF accessor payloads without remodelling. `Data/building-chunks.json` records source SHA-256 values, per-chunk bounds and paths. Its `--self-test` and `--check` validate source hashes, pruned resource references, exact attribute/index payloads, transforms, UV/material equivalence, proxy geometry and all three shared PNG import configs. Regenerated `.import` configs preserve existing texture UIDs across updates and directory regeneration, with mipmaps and desktop VRAM compression (`compress/mode=2`, `compress/high_quality=false`). The checker rejects missing or incorrect compression and mip settings. The 23 original source GLBs stay available for offline regeneration; the runtime uses only the independently packaged assets. Python and Blender are not runtime dependencies.

The [17 November texture follow-up](STARTUP_PERFORMANCE.md#building-atlas-compression--17-november-2026) retains the three shared PNGs, logical dimensions and full mip chains while reducing their reported native texture payload from **17.99 to 3.01 MiB**. Compression changes colour precision; source images, detailed geometry, UVs and collision stay unchanged.

Packaged detail is 1,074,387,480 bytes, skyline proxies 105,782,192 bytes and the three shared PNGs 7,421,615 bytes. This adds derived assets alongside the original offline source models; it trades disk space for independently releasable runtime resources.

## Verification and memory

The focused engine check covers bounded starting residency, negative bounds/cell edges, distant teleports, real roof collision, destroyed nodes and disposed mesh ownership, background loading, obsolete requests and return to the start. The full self-test includes it.

R restarts a drive in place through the same teleport path, so no scene is reloaded; `--route-check` covers it. When restart still reloaded the scene, all nine reloads of its former check restored the same H1 state with 54 of 3,687 detailed building chunks, 3,796 mesh nodes and 55 collision shapes in the city subtree. See `evidence/ram8/restart.log`.

### Original building streaming measurements

Godot 4.6.2's headless dummy renderer has a non-thread-safe mesh RID allocator, so headless streaming checks load nearby detail on the main thread. Normal native play retains background chunk requests ([dummy allocator](https://github.com/godotengine/godot/blob/4.6.2-stable/servers/rendering/dummy/storage/mesh_storage.h#L50), [GLES allocator](https://github.com/godotengine/godot/blob/4.6.2-stable/drivers/gles3/storage/mesh_storage.h#L252)). An initial full headless attempt hit nine engine errors after 626 seconds, 133,749 clearance queries and 11 drives; see the retained [failed-run log](../evidence/building-streaming-2026-10-30/self-test-final.log). After the headless loading workaround, the final `--self-test` passed in 1,052.23 seconds with 25 exploration/approach drives, all 133,749 clearance probes, H1/H2/H3 (15 stops / 119 passengers) and the original 1.08 km service. See the [clean test log](../evidence/building-streaming-2026-10-30/self-test-clean.log).

All seven final gates passed without engine errors. The native building check passed 985 roof probes, 72 rendered boundary probes, footpaths, materials and the mipmap assertion. Before the importer-config fix, `CheckBuildings` caught missing mipmaps; the [red assertion log](../evidence/building-streaming-2026-10-30/mipmap-red.log) is retained. The packer self-test and `--check` now pass, and the fresh import retained mipmaps on all three shared textures.

The native map resize check passed at 220.2 MiB initially and 246.2 MiB at 2880 × 1800; these are renderer buffers, not process physical footprint. Nine reloads restored ten validated states with 3,299 mesh nodes (including 3,135 skyline proxies), 82 detailed render/collision pairs and 82 collision shapes per state. All 19 final captures passed independent visual review; facade aliasing is resolved and the nine earlier eastern images were restored byte-for-byte. The pre-fix aliased captures remain archived under [`before-mipmap-fix`](../evidence/building-streaming-2026-10-30/before-mipmap-fix/). The [validation record](../evidence/building-streaming-2026-10-30/validation.json) lists the final gates, preserved red runs, capture hashes and unchanged runtime inputs.

The original isolated loader regression requested a missing temporary scene, consumed its failed native request token, created the repaired fixture and retried successfully. Expected native missing-file diagnostics are muted only inside this fixture and normal diagnostics are restored in `finally`; assertion failures still report normally. Imported Blender `.001` proxy suffixes are matched to Godot's `_001` names, with one-to-one inventory checks across all 3,135 proxies.

Before building streaming, a normal eager-world launch measured 8,519.63 MiB peak and 8,053.16 MiB at the idle menu. The October implementation measured 5,481.55 MiB peak and 5,479.90 MiB idle. At that point props, pedestrians, terrain masks and other world assets still loaded globally. See [startup performance](STARTUP_PERFORMANCE.md) for the later selector and [gameplay measurements](STARTUP_PERFORMANCE.md#world-streaming) for streaming coverage and limits. See [compact terrain imports](STARTUP_PERFORMANCE.md#compact-terrain-imports) for the latest measurements.
