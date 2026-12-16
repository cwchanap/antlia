# Vegetation and street decoration

## Blender detail kit

`Tools/model_detail_kit.py` builds the fittings from original geometry and procedural materials using Blender MCP. The 1024 × 1024 atlas contains 16 finishes, including painted enamel, brushed trim, dashboard grain, tinted glass, striped canvas, ceramic and hazard markings. The window reflections and timetable graphic are decorative. The 512 × 512 formwork texture uses a separate repeating projection for concrete. No external image, passenger model or new map source is required.

### Editing and export

Run the script in a clean Blender 4.3.2 session through Blender MCP with `ROOT` set to the absolute project directory. It creates a separate scene and restores the previously active scene. Keep the existing `bus.glb` and `shelter.glb` in `Assets/Models/` for the editable assembly.

1. The script exports 23 meshes at their local attachment points to `Assets/Models/detail-kit.glb`. The GLB embeds the fleet atlas. The script also writes `Assets/Textures/detail-concrete.png`.
2. It lays out copies of the fittings with the original bus and shelter for inspection in `Art/detail-kit.blend`. Select the **Transit fittings** scene and Material Preview. The assembly includes reference geometry. Use the generator to preserve the individual game pivots when making changes.
3. Import the GLB and PNG through Godot 4.6.2 .NET. Keep the GLB import settings so Godot uses its embedded texture. The geometry, texture and material choices are authored approximations.

### Placement and checks

The hub caps and four door trims inherit their animated parent transforms. Wheel roll uses the imported axle orientation and a single angle wrapped every revolution. This keeps each cap aligned after long drives. The isolated bus check in `evidence/ram5/wheel.log` covered 180,000 rotation steps. Each door pulls 18 cm out from the body before it slides 55 cm along the bus. The clearance test compares both legs of the door travel against the wheel caps. The steering wheel rotates about its tilted column and the gauge follows the direction of the turn. The hub caps roll with the tyres. The doorway strips and parking brake stay on until the doors finish closing. The red lenses follow braking or the door interlock, and the white lenses follow reverse. Both side destination signs mirror the front display.

The body uses translucent glazing and a textured solar film. A hollow shell provides clear entrances at both doors. The two floor surfaces sit at 0.66 m and 2.54 m above the bus origin. Ten steps with bright nosings, lights and gold rails connect the lower aisle to the upper landing behind the driver. Seats have pedestals and the driver has a raised platform. Godot fills the benches with [commuters](PASSENGER_ASSETS.md) during service. The cab camera hides the exterior assembly and occupants together. The cab reader briefly confirms a tap as a party reaches the top step. The switches are decorative.

The shop fittings follow alternating recessed 10 m bays on qualifying government building fronts. They skip raised or supported footprints and the ridge buildings seated on terrain. Each shelter retains its glass, poster and stop name. Tunnel fixtures use the indoor lighting layer along the Cross-Harbour and Lion Rock bores. Lion Rock has striped portal piers. Raised road sections have inset joints, studs and grates. The new fittings have no collision shapes. Their locations and finish do not represent a survey of actual street furniture.

Repeated pieces share meshes through Godot MultiMesh batches in 192 m cells. Run these checks from the project directory after import.

```sh
./run.command --headless -- --detail-check
./run.command --headless -- --route-check
```

The first check covers the atlas, fitted hubs and doors, clear boarding openings, glazing, occupants, walking poses, gauge meshes, scenery batches, indoor lighting and shelter glass. The second drives all three services and tests departures with the throttle held during door closure. Run `./run.command --headless -- --sha-tin-check` for the Lion Rock tunnel and deck checks. Local logs and comparison PNGs are in `evidence/blender-detail/`. The matching cameras cover the bus, rear, cab, stop, street, approach, tunnel, portal and ramp. The additional `after/boarding.png` view shows the open front entrance.

## Bus and shelter corrections — 20 September 2026

Blender MCP regenerated `bus.glb` and `shelter.glb` using `Tools/model_assets.py` with `ONLY_BUS_STOP=True`; `Art/bus-stop-details.blend` holds these revised editable assets. The generator restores the previous Blender scene even if generation fails. The existing `Art/antila-assets.blend` remains the earlier full collection; rerunning the full generator also includes the corrections.

Both bus entrances now cut through the body and lower glazing, with three modeled steps, yellow nosings, handrails and inset vestibules. The front entrance moves to 4.2 m ahead of the model origin and the front axle to 3.0 m for wheel clearance. Front-door tactile paving follows the new offset. Animated `Door_*` nodes and all six `Wheel_*` nodes remain separate. The later saloon pass connects both entrances to the aisle.

The shelter uses three single-surface tinted panes, alpha 0.22, with clamp rails and visibility strips. Its separate glass material exports as glTF `BLEND`; the runtime selects Godot's ordinary alpha mode so the panes do not cast opaque shadows. Bus glazing keeps its existing material.

The existing planter mesh is also reused beside the island loop, with street lamps and road-clearance exclusions. Trees and passenger poses are unchanged. See [review follow-up](ASSET_DETAIL_REVIEW.md) for checks and rendered comparisons.

Created with Blender MCP and the built-in imagegen tool on 12 September 2026.

The banyan model uses tapered branches, buttress roots, hanging aerial roots and 112 static leaf cards with a double-sided alpha-cutout material. The same foliage texture supplies the small planters. Benches and orange litter bins are modeled meshes. All are original approximations for this scene.

The tree silhouette is informed by the [Hong Kong Zoological and Botanical Gardens Chinese banyan description](https://www.hkzbg.gov.hk/en/plants/tree/archsdcw6.html). Generated textures are original images, not photographs of that tree.

## Saved assets

- `Assets/Textures/banyan-leaves.png`: transparent leaf spray, used by the tree and planters.
- `Assets/Textures/banyan-bark.png`: bark albedo, UVs follow the branch length.
- `Assets/Textures/park-ground.png`: lawn albedo, two-metre repeat along the park.
- `Assets/Models/banyan.glb`, `bench.glb`, `bin.glb`, `planter.glb`: exported models, with images embedded where used.
- `Art/antila-assets.blend`: editable source scene with packed images.

The banyan, street-tree and planter GLBs retain their embedded source images. Godot's `Tools/remap_shared_glb_textures.gd` import hook redirects only their bark and leaf albedo references to the canonical PNGs above, preserving the imported material settings and sharing the same texture resources at runtime.

The canopy uses alpha cutouts rather than blended transparency. It is static; there is no wind animation. Props are decorative and do not add collision bodies. Boarding zones remain clear. The lawn is a flat textured surface.

All three saved PNGs are 1254 × 1254. The leaf alpha channel was checked for both transparent and opaque pixels. Exported tree and planter materials were checked for `alphaMode: MASK` and double-sided rendering. The tree has 1,924 triangles. Model exports assert valid, finite UVs. The final in-game views were visually inspected; `evidence/park-before-decoration.png` retains the earlier park for comparison.

The park-ground import now uses desktop BC1, retaining its logical dimensions, full mip chain and 2 m terrain repeat. The source PNG and tree textures remain unchanged. See the [17 November terrain-artwork comparison](STARTUP_PERFORMANCE.md#terrain-artwork-compression--17-november-2026) for close, bus-height and distant offscreen views and the shared texture budget.

## Generation prompts

### banyan-leaves

Use case: photorealistic-natural. Asset type: alpha-cutout foliage texture for layered 3D tree canopy cards in a Hong Kong bus simulator. Create a square photorealistic close view of ONE dense small spray of Chinese banyan foliage, roughly 50 to 70 small oval pointed leathery leaves on slender branching twigs. Natural irregular broad rounded silhouette, with many transparent gaps between leaves and twig stems. Deep olive and medium fresh green leaves, realistic fine veins, subtle waxy highlights, a few lighter new leaves. Flat straight-on botanical photography, diffuse daylight, sharp leaf edges and all leaves in focus. The foliage fills 88 percent of the square, keep a clear margin all around, entire spray visible. IMPORTANT: actual transparent RGBA background and actual transparent gaps between leaves, no checkerboard pattern, no solid background, no ground, no tree trunk, no pot, no text, no shadow outside the leaves. This will be placed on multiple intersecting 3D cards, not used as a picture of a complete tree. Real leaf proportions, not an illustration.

### banyan-bark

Use case: photorealistic-natural. Asset type: seamless repeating albedo bark texture for a modeled Hong Kong Chinese banyan tree trunk and aerial roots. Square photographic surface scan of weathered grey-brown banyan bark, a roughly one-metre wide patch. Fine shallow vertical fissures, subtle sinuous vertical root-like ridges, muted grey and taupe tones, small pale lichen flecks and softly worn patches. Banyan bark is relatively smooth, not chunky pine bark. Perfectly straight-on orthographic flat surface, uniformly lit diffuse daylight, no deep shadows, no glare. Repeat seamlessly horizontally and vertically, no distinctive focal knot, no curved trunk silhouette, no leaves, no background, no text or borders. Photographic realistic albedo, not painted art.

### park-ground

Use case: photorealistic-natural. Asset type: seamless repeating albedo ground texture for a Hong Kong urban park in a 3D bus driving simulator. Square overhead photographic scan of a two by two metre patch of slightly worn subtropical lawn. Short fine medium olive-green grass blades with varied growth direction, occasional tiny brown fallen banyan leaves, small irregular patches of dark earthy soil showing between grass. Restrained natural variation, not a uniformly perfect carpet, not a dry brown field. Flat orthographic top-down view, diffuse cloudy daylight, even exposure and sharp detail throughout. Seamless repeating on all four edges, no large distinctive patch, no tall plants, no flowers, no rocks, no pavement, no objects, no directional shadows, no text or border. Real photographic material, not an illustration.


## Verification

The C# build passed with zero warnings and errors. The complete 1.08 km driving check passed all three stops with 26 passengers and no route contacts. The first headless run emitted an intermittent resource warning at shutdown; the verbose follow-up exited cleanly. Both logs are retained in `evidence/`, with `self-test.log` containing the final run. The final five-view capture also exited cleanly.


## Island street details — 20 September 2026

The island expansion adds a Blender-modeled news kiosk and compact street-tree variant, using the generated kiosk display and existing bark/foliage textures. Runtime placement includes 18 kiosks, 122 trees, 170 lamp posts and 64 posed pedestrians, plus street-name boards and promenade furniture. [Exact prompt, files and verification](ISLAND_EXPANSION.md#street-detail).

### Harbour street lamps

The 5,375 harbour lamps retain their surveyed-road placements, box dimensions, materials, shadow settings and street-name text. Placement keeps the parts separate until road and flyover clearance is complete. The Ching Cheung check clips the original box faces against each sloping span so an obstructing board and its text can be removed while keeping a clear pole.

`BatchStreetLamps` groups the remaining 17,913 pieces by 256 m cell, shared box mesh and material. Each of the 2,829 groups uses a Godot `MultiMesh`. Nearby parts share a draw call and Godot can cull whole cells. Labels keep their original parents and orientations. The cell boundary does not set a viewing distance. No collision shapes, driving rules or asset files changed.

Run `just run -- --building-check` to compare every native instance transform with its placement, including the double-sided street signs and the board removed under the flyover. Headless checks use the submitted transforms because the dummy renderer discards instance data. `just run --headless -- --kwun-tong-town-centre-check` also verifies sign visibility, ground support and building clearance. See [startup measurements](STARTUP_PERFORMANCE.md#street-lamp-batches).

### Local scenery during a drive

The game keeps placements and clearance data for benches, planters and trees in 128 m cells. It creates the original Blender models near the camera. Park fixtures use a 900 m viewing range. Central street planting now uses the same 350 m range as harbour roadside props. The camera can move 32 m between checks. Each cell loads 64 m before its viewing range and remains live until the camera has moved 128 m beyond that range. This extra margin avoids repeatedly creating and freeing the same models near a boundary.

Walkers and bus stops use the full obstacle list before any of these cells appear. Roadside candidates that need exact flyover checks or conflict removal still use their original models during placement. Kiosks retain their collision bodies. The shared model scenes stay cached for reuse.

Run `just run --headless --fixed-fps 60 -- --streaming-check` for cell residency, clearance, eviction and return. See [gameplay memory](STARTUP_PERFORMANCE.md#gameplay-memory) for the measurements.
