# Bus routes and trip results

The game opens on the drive selection screen. Pick a service, read its briefing, drive it stop by stop and finish at its terminus. A results screen then reports the trip. The card below the services starts Free drive. Pick Tsim Sha Tsui, Mong Kok, Hung Hom, Wan Chai, Kai Tak, Tsuen Wan, Sham Tseng, Tai Wai, Sha Tin Centre, Fo Tan, University Station, Ma On Shan, Tseung Kwan O, Hang Hau, Tiu Keng Leng or Po Lam. The last four starts have guided circuits on **F1–F4**. The Sha Tin circuits use **F5–F9**. **Shift+1** through **Shift+9** work on keyboards where the function keys control other features. The starting positions use Nathan Road and the existing directed drive approaches. A route-free bus has no scheduled stops, passengers or scoring. The guided drives are still available through their shortcuts.

On a fresh launch the selector displays map data. Browsing a briefing, changing the camera or switching starting points leaves the 3D world unloaded. Confirm a service or starting point, or use a guided shortcut, to [load the first drive](STARTUP_PERFORMANCE.md#first-drive-loading). Input during the transition cannot change the selected drive. The same scene serves subsequent selections.

Press **M** during a service to see the nearby streets, the bus and the next stop. Press **Enter** on that map to see the complete stop list and route. The itinerary marks the next stop with **NEXT** until the service ends or you abandon it with **Tab**. **Shift+M** switches to the Hong Kong overview. The bus stays paused while either map is open. [Map controls and tests](MAP_REVIEW_FIXES.md#route-guides)

## Services

The six services are real franchised bus routes. Numbers, stop names, stop positions and route lines come from the Transport Department. The road surface, lane positions, stop furniture and waiting passengers are authored; there is no ridership data, timetable or fare.

| Route | Operator | From → to | Length | Stops | Passengers |
| --- | --- | --- | --- | --- | --- |
| 1 | KMB | Tsim Sha Tsui → Chuk Yuen Estate | 9.0 km | 24 | 115 |
| 211 | KMB | Tsui Chuk Garden → Wong Tai Sin Station (circular) | 5.1 km | 17 | 68 |
| 281 | KMB | Tai Wai Station → Sun Tin Wai (circular) | 4.0 km | 9 | 36 |
| 81K | KMB | Sun Tin Wai → Sui Wo Court | 7.8 km | 15 | 62 |
| 22D | CTB | Kai Tak Station → Kai Tak Runway Area (circular) | 6.6 km | 13 | 54 |
| 296M | KMB | Hong Sing Garden → Hang Hau Station | 11.3 km | 22 | 87 |

KMB 1 starts at its second published stop, Middle Road: the approach from Star Ferry along Salisbury Road is not joined to the Nathan Road model.

## Route data

`Tools/import_bus_routes.py` (standard library only) builds the services offline from two Transport Department downloads that stay out of the repository:

- [`JSON_BUS.json`](https://static.data.gov.hk/td/routes-fares-geojson/JSON_BUS.json): every stop of every franchised bus route.
- `FB_ROUTE_LINE`: the route lines from the CSDI web feature service, saved as GeoJSON in EPSG:4326.

Both are free to reuse with attribution under the [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The catalog records each URL, the retrieval date and the SHA-256.

```sh
python3 -I Tools/import_bus_routes.py JSON_BUS.json FB_ROUTE_LINE.json
```

The tool matches each listed route to the game's own road sections, following only the legal direction of travel in the centreline survey and keeping stops off flyovers and tunnels that run beside them. It stops with an error if a route leaves the map or cannot be followed legally. Consecutive stops closer than 60 m are merged (none of the current six are). Waiting passengers are 2–7 per stop, derived from a checksum of the route number and stop index so a rebuild gives the same counts; nobody waits at the terminus.

- `Data/bus-routes.json` is the catalog the menu reads: number, operator, origin and destination in English and Chinese, whether the route is circular, length, stop names, area, colour and the data file.
- `Data/bus-routes/<number>.json` holds what a drive needs: the signed road section ids (a leading `-` reverses one; `NATHAN` is the separately modelled Nathan Road corridor), where the trip starts on them, its length, and each stop's distance and waiting passengers.

**Adding a route:** add one line to `ROUTES` in the tool (number, TD route id and sequence, area, colour), rerun it, then run `--route-data-check` and `--route-check --route=<number>`. Heights come from the game's road data at load, so route files carry none.

## Playing a route

| Screen | Keys |
| --- | --- |
| Route select | Up / Down moves through the listed routes and the Free drive card; Left / Right or the Prev / Next buttons turn the page; 1–5 or a click picks a card. Enter, or a second click, opens the briefing. Esc clears a search. |
| Search box | Click it or press Ctrl+F (Cmd+F). Every key goes to the box. Up / Down move through the results, Enter opens the briefing, Esc clears and leaves. |
| Free drive | Space on the menu or click the card. Left / Right or a click selects a start, `[` / `]` or a click selects a [vehicle](VEHICLES.md). Enter or the start button launches. R resets to that start. Tab returns to the previously selected route. |
| Briefing | Enter starts, C picks chase or cab view, Left / Right turns the stop page, Escape returns. |
| Driving | Tab ends the route early. R restarts the same route. Escape pauses. |
| Results | Left / Right turns the stop table. R drives the route again, Enter or Tab returns to route select. |

Everything on these screens also works with the mouse.

**Search** matches the start of a route number, part of an area name, or part of a stop, origin or destination name in English or Chinese. A card found by a place says which one. Typing a listed route's whole number selects that route, so "1" does not leave 211 selected; a choice made afterwards with the arrows or chips stays. **Filters** are one row of area chips and one row of length chips; they combine with the search. Area chips come from the catalog and length chips show only the bands that have a route, so a new route or area needs no menu code. Five cards show per page. The selected route is always one of the results, and with no results nothing can be started.

Stop lists show ten stops per page. The preview map numbers the listed stops that have room for a number and shows the rest as dots. The M map during a trip keeps the next stop in view.

The [guided drive shortcuts](../README.md#play) still start from the menu and are listed on the Free drive panel. **4** and **5** are card keys while a route is selected, so select the Free drive card first for those two drives. Menu code is in `Scripts/Main.RouteMenu.cs` and `Scripts/Hud.RouteSelect.cs`.

Pull into the green bay, stop with the bus aligned to the road and press E. After four seconds of boarding, press E again. The parking brake releases when the sliding doors finish closing. A stop left more than 30 m behind counts as missed so the trip can go on; the terminus can never be missed. Serving the terminus ends the trip. A banner warns of each junction turn on the route from 220 m ahead.

The HUD distinguishes passengers aboard from the total carried. Up to four figures represent each stop's full headcount. At each served stop after the first, the earliest party still on the bus leaves through the middle door. Each new party crosses the front step and takes a seat with the same outfit. On a long route the parties riding longest give up their seats when the bus is nearly full; the total carried is unaffected. Closing the doors early restores the original queue and seats. The counts change only at the end of the four seconds. Missed stops have no exchange.

The results screen shows journey time, distance actually driven, average speed, stops served and missed, passengers boarded, bay accuracy (the mean distance from the bus centre to the stop mark when boarding finished), contacts, red-light crossings and speeding, with a table of every stop, ten per page. The table's ARRIVED time is when the doors first opened in that bay, not when boarding finished. Signals and taxis exist only on the original Nathan Road and Tsim Sha Tsui junctions, which only KMB 1 passes.

## Overspeed

The bus pulls toward a 70 km/h top speed, the legal cap for a bus in Hong Kong regardless of the posting (Road Traffic Ordinance s.40(5)). `BusController.IntegrateSpeed` keeps the bus's acceleration curve unchanged below the old ~52 km/h ceiling, then tapers to a slower rate up to 70 km/h, so every existing drive (capped well under 52 km/h by its scripted throttle) behaves exactly as before. The [other vehicles](VEHICLES.md) have higher top speeds and get the same warning.

`Overspeed.Step` is a pure function, tested directly like `IntegrateSpeed`: it takes the current speed, the posted limit (`PostedRoadLimit`, the same value behind the HUD's limit badge) and the physics time step, and returns the new state. More than 3 km/h over the posted limit starts an excursion; the HUD warns — red speed digits, a glowing limit badge and an "OVER THE LIMIT" banner naming the limit and street — once that has held for a full second, in every mode. The event is counted at that moment and stays one event until the bus is back at the limit. An unposted stretch never starts an excursion; one already in progress is held, and ends if the bus slows to the last known limit. The oncoming-lane and map-limit notices take the banner's place when they apply. The results screen's SPEEDING stat is the trip's event count and largest excess, reset to zero by a restart like the other trip counters.

## How a route is laid out

The catalog loads at startup. A route's line, lanes and turns are built when it is first selected. Its stops and queues are built with the world for the route selected then, otherwise on its first drive, so more routes do not slow loading and highlighting a card places nothing. Only the selected route's stops are out. The exception is a route on Nathan Road: its line is built and its stops are placed with the world, because the corridor's lane lines and arrows break at its bays whichever route is selected.

The harbour roads are government centrelines given authored widths. Bus lanes are fitted from those widths, not from surveyed lane markings.

- **Reference line.** The sections are joined, averaged over ±8 m so junction jogs do not jerk the lane, then corners tighter than a 12 m radius are eased so the bus model can turn them. Easing can cut a few metres inside a junction corner.
- **Kerbside lane.** Every 2.5 m the fit scans left for the first 2.5 m of ground that no same-level carriageway covers. That edge plus 2.4 m is the running lane. On decks and in tubes the lane stays inside the hard edge. Inside left turns it moves toward the line, a median removes junction mouths, and lane changes are limited to 0.12 m per metre. On the Nathan Road corridor the lane stays at −7.3.
- **Progress.** Guidance, stop detection and the map follow the bus from where it last was (60 m back to 160 m ahead), because routes cross and repeat their own roads. After a reset it rejoins the line where the bus is on it and heading the right way.
- **Road edges.** The harbour and district roads are separate strips, and the lane may cut a junction corner or follow a merge onto the next one. Where a neighbouring strip sits a little above the vehicle's underside, the bus or any other [vehicle](VEHICLES.md) rides over its edge (up to 0.35 m) instead of stopping against it. This applies only to road surfaces marked as continuous road profiles; walls, parapets and kerbs elsewhere still stop the bus.
- **Stops.** A bay sits 0.4 m nearer the kerb than the running lane. A shelter needs clear pavement 4.9 m beyond the bay centre; otherwise a flag pole stands beside the bay door. Sites must be clear of building footprints, scenery, carriageways and the two Kowloon Park entrances on Nathan Road, and a bay never lies across a pedestrian crossing or a signal's stop line. Where the published position has no room, the bay moves up to 20 m along a straight stretch. Where nowhere has room for furniture and a full queue, a pole and its queue stand on the kerb edge; `--route-check` logs these.

Generated park and street objects keep out of a fixed table of reserved corridors, `SceneryStopReservations`, taken from stop sites of the earlier fictional services. The seeded scenery and the baked terrain masks depend on that placement, so changing routes moves no scenery. Walking passengers feed neither, so they keep out of the current stops only; route-side walks are generated for the route selected when the world is built.

## Map drawing

The live GPS draws the nearby part of the street network, including the Nathan Road model, with the bus facing up. The local map starts north-up, about 1.7 km wide. Both use the same road lines and bus pose. The HUD caches roads inside a padded area and clips each stroke to the current view. The service line follows the driving lane through each stop bay. Zooming around the cursor preserves the selected world position. Panning affects only the paused local view.

The route selector prepares its preview at startup. Neither the corner GPS nor **M** needs a texture of the entire region. **Shift+M** creates the regional overview on first use. Opening a guided Free Drive itinerary creates the guide and its small regional inset independently. These views render while the bus is paused.

After a frame finishes, the HUD keeps each map texture and releases the drawing commands for its road network. Returning to the same route reuses the preview. Changing the route redraws its background when the bounds change. If several selections arrive before the next frame, one canvas draws the latest selection. Resizing refreshes only the views already created.

The regional overview, inset and route preview simplify and cull their road backgrounds. Before allocating projected points, the HUD checks whether a polyline can reach the padded canvas. The bounds include every bend, so a road can start and end offscreen and still cross the map. Simplification joins existing points, preserves endpoints and keeps the visible linework within 0.35 physical output pixel of the original. The HUD groups lines of the same class into `DrawMultiline` calls. Route geometry, collision and driving physics use the original road data.

The native `--map-buffer-check` exercises the local map, regional overview and guided itinerary. It checks the number of active views, reads back the cached pixels after the drawing commands are gone, switches routes twice before drawing and tests a resize to 2880 × 1800. See [Free Drive measurements](STARTUP_PERFORMANCE.md#free-drive-return-test) for the memory results.

## Reproduce checks and views

```sh
./run.command --headless -- --route-data-check        # every route: assembly, lane, stops, progress tracking, a simulated drive; then the menu
./run.command --headless -- --route-check             # the above, then stops for every route, boarding, menu flow, and KMB 281 driven
./run.command --headless -- --route-check --route=296M
./run.command --headless -- --route-check --route=all # drive all six (a long run)
./run.command --headless -- --map-guides-check        # free drive starts, GPS controls, guided drives and every service map
./run.command -- --navigation-review                  # drive picker, GPS, zoom, route guide and stop screenshots
./run.command -- --gps-check                          # native GPS stop, bridge, legend and itinerary pixel checks
./run.command --headless -- --loading-check           # cold previews, first load, repeated input and reuse
./run.command -- --map-buffer-check                   # native renderer only; HUD geometry, buffers and 2x resize refresh
./run.command -- --route-capture                      # evidence/routes/*.png: menu, briefing, staged bays, maps, KMB 281 results
./run.command --headless --fixed-fps 60 --single-threaded-scene -- --self-test  # includes --route-check and --vehicle-check after the harbour drives
```

`--route-data-check` reads only JSON, so it runs without the DVC binary assets. It asserts that each route matches its catalog length within 1%, that stops are in order and at least 59 m apart, that the lane stays on the kerb side, that progress follows the line every 5 m, and that a simulation of the bus steering and pedals reaches every stop within 3.5 m of the lane and 3 m of each mark. It then drives route select, the briefing and a stand-in results table through real input events: paging, filter chips, search in both languages, an empty result, that typing reaches no shortcut and that the vehicle keys and chips work only outside the search box.

`--route-check` also builds every route's stops and checks that highlighting a card builds none, that shelters stand under their own route's node, queues, map labels and walker clearance, exercises boarding, the menu, free drive, a missed stop and an abandoned trip, checks that every drivable vehicle rides over a low road edge but not the same step elsewhere, then drives with the player's controller. It repeats the menu checks in the running game. Each drive must serve every stop with no contact, no red-light crossing and no lane departure over 3.5 m.

## Limits

Lane positions come from authored road widths, not surveyed lane markings. Only one direction of each route exists. There are no other buses, timetables or fares, and no traffic beyond the Nathan Road taxis. Stop clearance does not test the Sha Tin and Tseung Kwan O backdrop buildings, so check a new route's stops there by eye. The scripted test driver proves the routes can be driven cleanly; it is not a player benchmark.

## Verification — 23 December 2026

Runs used Godot 4.6.2 .NET headless on Linux, without the DVC binary assets.

- Build: 0 errors, and no warnings from the changed files.
- `--route-data-check` passed for all six routes. Worst simulated lane error was 2.33 m (KMB 211) and worst bay offset 2.1 m.
- A temporary harness, not committed, ran the `--route-check` and `--route=all` code in a stand-in world: the real bus controller and signals, a floor along each route line, building footprints as walls, and stub models and audio. All six were driven to their termini with every stop served, no contact and no red-light crossing. It has no parapets, piers, scenery or street props, so **it does not replace the in-world run**, which has not been done here.

The route menu was checked the same day, again without the binary assets:

- `--route-data-check` passed, including the menu checks. In the stand-in world `--route-check` (driving KMB 281) and the map guide check passed with the menu in place.
- Route select, search, filters, the briefing, the results table and the M map were driven with real X11 mouse and keyboard events under Xvfb at 1440×900, and the screenshots inspected. Chinese text was pasted into the search box; composing it with an input method was not tried.

### First in-world drive

CI then drove all six routes with the real assets. KMB 1, 211, 281, 81K and 22D completed. KMB 296M stopped at 212 m, where the front corner of the bus met the open edge of the adjoining road strip on Po Lam Road North. The stand-in world above had no district road solids, so it could not show this.

A second temporary harness built the code-generated Sha Tin and Tseung Kwan O world, with stub models, textures and audio, and reproduced that contact at the same position. It found two more on 296M, at 3,865 m on Po Fung Road and 6,381 m on Po Shun Road, with the edges 0.05–0.23 m above the bus underside. With the road-edge rule all 22 stops of 296M are served with no contact, and KMB 281 and 81K drive as before. KMB 1, 211 and 22D meet no road surface that the rule applies to. The in-world run of 296M has not been repeated here.

### After code review

Checked the same day, without the binary assets:

- Build: 0 errors, and no warnings from the changed files.
- `--route-data-check` passed, also with the catalog padded to 7, 10, 11 and 16 routes.
- In stand-in worlds with stub models, textures and audio, these passed: `--route-check` driving KMB 281, the HUD check, the six services of the map guide check, the road marking, footpath and review-regression checks, and the end of `--self-test` (both side streets and the 1.08 km Nathan Road drive). Its outer barrier probe was skipped.
- The footpath check first failed: KMB 1's Kimberley Road shelter stood 3.6 m from the Kowloon Park entrance at 560 m. Stops now keep clear of both entrances and that bay moves 4 m.

CI does not run `--self-test` on pull requests, and the full in-world run has not been done.

### After a second code review

Checked the same day, without the binary assets:

- Build: 0 errors, and no warnings from the changed files. `--route-data-check` passed, including a menu check that types a route number, arrows to another result and presses Enter.
- In stand-in worlds, `--route-check` drove KMB 281 and KMB 1, and the road marking, footpath and review-regression checks, the end of `--self-test`, the HUD check and the six services of the map guide check passed.
- The crossing check, now run against real bays, first failed: KMB 1's Middle Road bay lay across the zebra crossing at 110 m and its shelter removed the west tactile landing. The bay now sits 12 m further on and the landing is back.
- The `--capture` and review cameras were rendered with stand-in models and frame the Kimberley Road bay. The images in `evidence/` have not been regenerated.

### After rebasing onto the drivable vehicles

Checked the same day, without the binary assets:

- Build: 0 errors; the 14 nullable warnings are the ones `main` builds with.
- `--route-data-check` passed, including new menu checks for the vehicle keys and chips.
- In stand-in worlds with stub models, textures and audio, `--route-check --route=all` drove all six routes with every stop served, no contact and no red-light crossing, and each of the four vehicles rode over a low road edge and stopped at the same step elsewhere. `--vehicle-check` passed, including the 180 km/h run on the Ma On Shan Bypass road solids. The HUD, map guide, road marking, footpath, signal and review-regression checks and the end of `--self-test` passed; the outer barrier probe was skipped.
- Not run: the parts of `--self-test` that need the real assets (buildings, open spaces, audio, streaming, harbour and district drives), and `--loading-check` and `--map-buffer-check`.
