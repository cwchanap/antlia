# Road polish — 12–13 September 2026

During [first-drive loading](STARTUP_PERFORMANCE.md#first-drive-loading), a 32 m grid narrows lane and edge paint checks to nearby segments. Each segment covers its half-width plus 4 m clearance and a 1 cm rounding allowance. Wider queries still scan all segments. The original distance and alignment tests decide placement. The road check in `evidence/ram4/roads.log` covers 4,907 asphalt markings and 1,910 studs.

- Corrected reversed paint triangles. White lines, crossing studs and yellow bay/junction markings now receive light from above; the mesh check verifies winding.
- Added lane divisions and mesh arrows following left-hand traffic. Connected parallel segments of the same road now share one lane layout: for example, the 30.1 m Chatham section has six lanes around a single centre divide. Separate road branches remain separate.
- Centre divides follow connected samples around bends. Full marking footprints are checked against the asphalt at tapers and forks. Crossings and signal approaches use the combined carriageway width; every approach lane is checked for the correct signal. Crossing studs are trimmed at the kerbs. The corrected crossing edges support 82 pavement landings, up from 73.
- Lane guides and arrows stop before crossing studs, stop lines and bus bays. Three yellow boxes sit inside the Nathan / Haiphong, Kimberley and Austin junctions.
- Moved the authored Kowloon Park stop from 520 m to 535 m: its previous bay crossed the Granville pedestrian crossing. Shelter, queue, boarding tiles, furniture and service marker follow the stop data. All three bays have ground lettering.
- Added fractional coverage at road/path mask edges at the existing three pixels per metre. Government centrelines and driving surfaces retain their geometry.

Existing generated textures are reused; paint remains batched by colour. Yellow boxes and arrows are visual markings, with no new turning restrictions or box-junction penalties. Locations and lane counts remain authored approximations. Visual reference: [HK Transport Department road markings](https://www.td.gov.hk/en/road_safety/road_users_code/index/chapter_8_the_language_of_the_road/road_markings_giving_orders_/index_t.html). Mesh convention: [Godot SurfaceTool](https://docs.godotengine.org/en/4.4/classes/class_surfacetool.html).

## Reproduce

```sh
./run.command --headless -- --road-check
./run.command --headless --fixed-fps 60 --single-threaded-scene -- --self-test
./run.command --disable-vsync -- --road-review
```

The focused check verifies paint is on asphalt and clear of crossings/bays, arrow direction and overlap, bay clearance, fractional road-edge coverage and consistent carriageway geometry in both travel directions. The full self-test also exercises scenery, pedestrians, audio, signals, road collision clearance and actual driving.

Original baseline/final renders are in `evidence/before-road-review/` and `evidence/road-review/`. The carriageway follow-up baseline is in `evidence/before-carriageway-review/`; its source backup is in `Art/before-carriageway-polish/`. The road capture now saves eight views, including a Chatham driver view and overhead crossing view.

| Before | After |
| --- | --- |
| ![Haiphong before](../evidence/before-road-review/haiphong-junction.png) | ![Haiphong after](../evidence/road-review/haiphong-junction.png) |
| ![Bus bay before](../evidence/before-road-review/park-bus-bay.png) | ![Bus bay after](../evidence/road-review/park-bus-bay.png) |
| ![Chatham before](../evidence/before-carriageway-review/chatham-junction.png) | ![Chatham after](../evidence/road-review/chatham-junction.png) |

Carriageway follow-up verification: build passed with zero warnings/errors. The final paint check passed 4,967 marking checks, 379 arrows, 1,910 crossing studs inside the kerbs, stop-line placement and all three bay clearances (`evidence/carriageway-edges.log`). Eight final rendered views were inspected (`evidence/carriageway-review.log`). Scenery, audio and all 48 signal approaches passed, followed by 3,110 bus-sized road queries, both side-street drives and the complete 1.08 km service with three stops, 26 passengers and no route contacts (`evidence/carriageway-self-test.log`). The final kerb trim changes only crossing paint and was checked separately after the full drive. These verification processes exited zero without shutdown warnings.

## Extension continuity — 20 September 2026

The harbour's separate flat asphalt mesh produced a lighter 12 m strip over the original wider roads. It is now hidden and the extension uses the same terrain material, combining a separate 2 px/m road/pavement mask with the original district mask. A small paint shader suppresses extension centre lines wherever the original district already has asphalt. This keeps one visible flat surface and carries paving and kerb edging through the district boundary. The source road paths, authored widths and collision ground remain unchanged. [Before/after area review](AREA_REVIEW.md#implementation-follow-up).

### Harbour marking batches

The harbour model supplies thousands of individual divider strips. Ramp fitting and grade separation need the individual names and transforms. Once those passes finish, the loader joins visible exterior strips using the same district paint shader within 384 m cells. It leaves tunnel layers, hidden markings, nested models and standalone strips alone. The loader releases the original scene after instantiation so its cached resources cannot keep the old strips alive.

The current map combines 6,303 strips into 343 batches. The [world streamer](STARTUP_PERFORMANCE.md#world-streaming) retains the source arrays and recreates render meshes near the camera with a nominal 1,800 m range. The physics window uses the full transformed bounds of each raised road, covered road, deck and rail. The road mesh stays in the scene while its local collision body comes and goes. Rebuilt bodies retain the 35 mm vertical offset and two-sided rail collision. Whole-map ray checks temporarily load all road bodies. The Kowloon checks finish those queries and release the full mask before the clearance runs and physical drives.

The physical harbour and area tests use the same local collision window as the player. At the start of each path and every 120 physics ticks, they verify that streaming is enabled, every nearby road body is present and the full survey has been released. The `ANTILA_DRIVE_STREAMING_OK` line reports the highest sampled body count on each path. Flat streets can have no streamed bodies because the base ground stays resident. The separate `--streaming-check` approaches a bridge in 16 m steps, probes the live collision, leaves and checks that the body is gone. It also repeats the checks on two immediate position resets.

The full self-test ran 76 physical paths and 499,327 bus clearance queries. The highest sampled count was 256 of 976 road bodies, at the Lin Cheung ramp entrance and on the Sham Shui Po to West Kowloon drive. The dedicated `--ching-cheung-check` releases the terrain image after its lane probes and before testing bus clearance and driving. The westbound drive covered 2,949 m without contacts, with a peak of 128 road bodies at the sampled points. See `evidence/ram8/physical-paths.csv` and `evidence/ram8/ching-cheung.log`.

The in-engine check compares each vertex in triangle order against the source transformed into harbour coordinates. All 85,936 triangles matched. Run `just run --headless -- --streaming-check` to check that comparison and `just run --headless -- --building-check` to include asphalt markings, kerbs and pavement. See [gameplay memory](STARTUP_PERFORMANCE.md#world-streaming).

## One-way streets

Lane arrows, lane lines, traffic lights and both maps read the legal direction of each road section from [one table](MAP_REVIEW_FIXES.md#free-drive-directions).

- **Around Nathan Road.** On a one-way street every lane has an arrow in the direction of traffic, and a plain lane line replaces the double centre line. The paint changes where the legal direction changes along a street. Two-way streets keep their layout.
- **Everywhere else.** The other one-way streets at ground level have lane arrows of the same shape: one set near the middle of each section and one more for every further 95 m. A set has an arrow in each lane: up to four on the [wide roads of Sha Tin](SHA_TIN_DISTRICT.md#widths-and-lanes), two on the other streets and one on narrow lanes. A set moves along its street to keep off junctions, flyover ramps, sharp bends, dips, open cuts, bus bays and the arrows of neighbouring streets. Where two carriageways share their asphalt, a lane that is not at least 2 m nearer to its own line than to the other has no arrow. Raised roads, tunnels, the [closed turn on Argyle Street](KOWLOON_DISTRICTS.md#fitting-a-flat-city) and sections shorter than 15 m have none, and a section shorter than 60 m goes without when a set in the same direction is within 40 m. The [world streamer](STARTUP_PERFORMANCE.md#world-streaming) draws them up to 265 m from the camera.
- **Maps.** Small arrows run along the one-way streets on the corner GPS and on the local map (**M**), about one per 95 pixels. They keep off each other, bridges and the line of the active drive, and an arrow behind a street name moves along its street to where it shows. Flyovers have none. In crowded places the corner GPS shows the 40 arrows nearest to the vehicle. The local map hides them when it is zoomed far out. The overview (**Shift+M**) and the itineraries do not have them.

The arrows give information only. Free drive does not stop anyone from driving against the traffic, turn restrictions are not marked, and there are no no-entry signs. The number and position of the arrows are authored; TD's data gives the direction.

`--road-check` compares the arrows around Nathan Road with the TD line under each and looks for one-way side streets without arrows. It also checks that the arrows everywhere else lie on their road, clear of ramps. `--route-data-check`, which needs no binary assets, compares those with the TD lines, looks for overlapping arrows, for one-way streets of 60 m or more without arrows and for wide ones where a lane has none. The map geometry check in the self-test does the comparison for the map arrows at all 24 free drive starting points and four zoom levels, looks for streets that lost their arrow behind a name, and counts the arrows of the corner GPS on Drake Street, the most crowded place found. `--gps-check` looks for the arrows' ink in the rendered maps, and `--ui-capture` saves Canton Road as `drive-one-way.png` and `map-one-way.png`.
