# Passengers and pavement walkers

## Original Blender commuters

The standard checkout uses `Assets/Models/city-people.glb`. All 25 meshes use the same packed clothing and skin atlas. The eight outfits mix different hair, glasses, bags and clothing. Each design has a static queue mesh and a separate walker with eight stride poses plus ten poses each for climbing and descending the door steps. The key order and root heights in `Main.Boarding.cs` follow the authored sole positions in `Tools/model_pedestrians.py`. The bus has a driver and eight matching seated variants. Each waiting figure represents a party, with the authored passenger count split between up to four parties. Their clothing follows them from the kerb to their seats and back out at a later stop.

`Scripts/Main.Boarding.cs` animates the transfer relative to the stopped bus. Figures walk to the door and climb the steps. The animation switches to the matching seated pose at the aisle. The oldest party leaves via the middle door and stays on the pavement. Seating and alighting inside the aisle and on the stairs are implied. The 26 seat positions accommodate the longest current service. See [service behaviour](ROUTES.md) for the four-second stop and passenger counts.

To edit the figures, open the **Street and carriage** scene in `Art/city-people.blend`. The second row shows the shape keys at successive phases of a step. To regenerate the GLB and editable lineup, run `Tools/model_pedestrians.py` through Blender MCP in a clean Blender 4.3.2 session with `ROOT` set to the absolute project directory. The script exports the figures at their local origins before arranging the source scene. Preserve morph targets and the embedded texture on import.

`Scripts/Main.Pedestrians.cs` picks appearances, heights, walking speeds, initial phases and rest times at launch. Checks use a fixed seed. Each walker moves back and forth along a short, clearance-tested path beside a road. They stay on their own paths and have no collision shapes or road-crossing logic. City placement uses the footpath geometry checks. Outer sites use the scenery clearance indexes and skip elevated, sloping and tunnel sections. The route the world is built for gets first choice of sites, tried on both pavements every 10 m along its level streets outside the Nathan Road district. The other routes share the city and outer walks. At these route sites, the building check uses actual footprint edges. Walks range from 6 to 14 m depending on clear space. Longer pauses include a glance to one side. Both sets of paths use the city and harbour road alignments. Placement checks the full length of a walk, including room for a stride at each end. A grid limits road and building checks to nearby features. Godot creates animated meshes within 95 m of the camera and releases them beyond 105 m.

Run `./run.command --headless -- --detail-check` for the imported models, stride distance, pause and return. The check also samples both baked terrain layers every 25 cm along each path to catch gaps in pavement and overlaps with asphalt. Run `./run.command --headless -- --route-check` to drive KMB 281, or add `--route=all` for every service. The route check also interrupts and retries a transfer. Local captures and logs are under `evidence/city-life/`.

The detail check samples the service lane every 5 m from the start to the last stop, skipping points more than 1 m above or below ground. It counts samples within 40 m of a walking path centre. Queues and stationary props are excluded. Path proximity does not measure line of sight. The December pass covered 216/216 samples on H1, 762/766 on H2 and 189/284 on H3, on the earlier wrong-way alignments. After H2 and H3 moved to the legal direction (22 December), CI measured 216/216 on H1, 623/629 on H2 (longest gap 25 m) and 271/486 on H3 (longest gap 445 m). H1, H2 and H3 have since been removed. The check now prints `ANTILA_WALK_COVERAGE` for each route whose line is loaded and asserts no minimum.

The December drive, on the earlier wrong-way alignments, covered all 15 stops and carried 119 passengers across H1, H2 and H3 with no contacts or red-light crossings. At H1’s second stop, two of the first eight passengers left and twelve boarded. The HUD showed 18 aboard and 20 carried. Local evidence includes the 16 in-game views in `evidence/city-life/transit-final/` and the comparison PDF, `release-routes.log` and `stepchecks.log` in `evidence/city-life/transit/`.

## Optional scanned passengers

Prepared through Blender MCP on 12 September 2026 using free models from [Renderpeople](https://renderpeople.com/free-3d-people/). These are licensed scans, not imagegen outputs or original Antila character sculpts.

When installed locally, the Mei, Dennis and headphones scans can appear as stationary figures in the streetscape. The stop queues use the original Blender commuters so that each outfit has matching walking, step and seated poses. The family scan was part of the earlier static queues.

| Game asset | Source model | Source version |
| --- | --- | --- |
| `Assets/Models/passenger_mei.glb` | `rp_mei_posed_001` | 30k OBJ, supplied 2k diffuse texture |
| `Assets/Models/passenger_dennis.glb` | `rp_dennis_posed_004` | 30k OBJ, supplied 2k diffuse texture |
| `Assets/Models/passenger_family.glb` | `rp_fabienne_percy_posed_001` | 60k OBJ, supplied 2k diffuse texture |
| `Assets/Models/passenger_headphones.glb` | `rp_posed_00178_29` | Supplied GLB and base-color texture |

The original H1 trial used four posed groups per stop, including a parent and child. These figures disappeared together at the end of boarding. The animated service retains the same 8/12/6 boarding counts.

## Source and reproduction

- [Classic posed people ZIP](https://renderpeople.com/sample/free/renderpeople_free_posed_people_OBJ.zip): contains nested archives for Mei, Dennis, and Fabienne/Percy.
- [New posed person GLB ZIP](https://renderpeople.com/sample/free/rp_posed_00178_29_GLB.zip): contains the passenger wearing headphones.

Sources are kept under `Art/Passengers/<source model name>/`. The classic folders contain their 30k/60k OBJ and `tex/<source model name>_dif_2k.jpg`; the new model folder contains its GLB and supplied `tex/` directory. Run `Tools/import_passengers.py` through Blender MCP to rebuild the four exports. It creates an isolated `Antila_Passengers` scene and saves a packed, editable lineup to `Art/passengers.blend`.

Downloaded archive SHA-256: classic `42757bb8baef3ee31eb95cb0ade5ac93feaecb2d5b456628df57dc6a85ce4d1f`; new posed GLB `76071d1971f8df4d1a1585e56eb3f8254277874c7b2aa88a9b9d402d17c0fdff`.

The import converts centimetres to metres for the OBJ files and corrects the supplied new GLB's one-tenth scale. Mesh origins are centered horizontally and placed at the lowest foot point. Source UVs and diffuse textures are preserved. Materials use roughness 0.85; the supplied normal/specular maps are not used. Exports contain only the selected passenger, with its texture embedded. Assertions check human height, finite geometry/UVs and a bounded triangle count.

## License

© Renderpeople GmbH. The supplier's [terms and conditions](https://renderpeople.com/general-terms-and-conditions/) grant use of these free models for rendered imagery and computer/video games. They restrict redistribution or making the source models available as individual files. These assets are **not CC0** and are not part of the project's original generated art. Source files, the passenger Blender file and exported passenger assets are excluded from Git to avoid publishing them as a downloadable asset collection. Preserve these restrictions when distributing the game or sharing project source.

## Historical checks for the scanned queues

`evidence/passengers-before.png` preserves the earlier figures. `evidence/passengers.png` shows the scanned queue with the bus body hidden. The full-route check at the time verified four model groups per stop and that boarded queues disappeared.

The four exports were checked for one mesh, one embedded texture, finite source UVs, and grounded feet. Heights are 1.697 m (Mei), 1.871 m (Dennis), 1.714 m (family) and 1.725 m (headphones). They contain 30,004 / 30,039 / 59,961 / 50,033 triangles respectively. The final C# build completed with zero warnings and errors, and the rendered queue was visually inspected in Godot.

The full 1.08 km driving regression passed all three stops, loaded four passenger groups per stop, removed all boarded queues, and finished with 26 passengers and no route contacts. The final test and six-view capture exited without warnings or errors.

## Runtime texture storage

The four extracted JPEG `.import` sidecars are versioned separately from the licensed model/image files. Dennis, the family and the headphones passenger use desktop VRAM compression (BC1/DXT1 on the tested GL Compatibility renderer). Mei stays lossless: the actual Godot importer produced visible blue/purple skin artefacts at both normal stop distance and close range. This exception is pinned in her sidecar with automatic 3D compression detection disabled, so an editor preview cannot switch her back to BC1.

| Passenger | Resolution | Mip levels | Tested resident texture payload |
| --- | --- | ---: | ---: |
| Mei | 2048 × 2048 | 12 | 16.00 MiB, RGB8 |
| Dennis | 2048 × 2048 | 12 | 2.67 MiB, BC1 |
| Family | 2048 × 2048 | 12 | 2.67 MiB, BC1 |
| Headphones | 4096 × 4096 | 13 | 10.67 MiB, BC1 |

The actual bound textures total **33,554,471 bytes (32.00 MiB)**, down from **117,440,508 bytes (112.00 MiB)**: **83,886,037 bytes (80.00 MiB) less texture data**. The source JPEGs, embedded GLB textures, UVs, geometry, resolutions and complete mip chains retain their prior bytes/contracts. Only import settings are committed; the license exclusions for model/image/Blender files remain in place.

After rebuilding the licensed GLBs through Blender MCP, run the usual Godot import step. The extracted texture names retain their checked-in settings. Verification rebuilt all four passenger scene caches and checked that the four sidecar hashes survived unchanged. Other platforms can select different GPU formats; the table above is the tested macOS GL result.

Evidence is local under `evidence/passenger-compression-2026-11-16/`. Sixteen native comparison views cover front/back bodies at 2.3 m and faces/clothing at 1.05 m. The final comparisons use the actual imported textures, not just an in-memory compression prototype. Minor fine-detail differences remain on the compressed artwork; Mei’s restored RGB bodies are pixel-identical in all four views. Source checks verify one allocation per texture, unchanged dimensions/full mip payloads, physically driven H3, scene reload, footpath/collision details and 72 rendered terrain-boundary probes.

These are offscreen rendering and functional checks. The user selected offscreen checks after the live-window attempt became non-drawable; that attempted timing/physical-footprint run is excluded. No new live RAM/FPS, cross-GPU or manual-driving result is claimed. See the companion [performance notes](STARTUP_PERFORMANCE.md#passenger-texture-compression).

The standalone macOS debug export also passed the exact four-allocation budget and the filtered H3 offscreen route (four stops / 33 passengers). Its deep/strict local signature check passed after runtime verification. Temporary export settings and profiling callbacks are removed; the JPEG/GLB source hashes and unrelated import settings are preserved.
