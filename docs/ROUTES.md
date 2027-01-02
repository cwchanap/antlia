# Bus routes and trip results

The game opens on the main page (Start, Stats, Config, Exit). Start opens the lobby, split into Bus route, [Taxi](TAXI.md) and Free drive. For a service: pick it from the route list, read its briefing, drive it stop by stop and finish at its terminus. A results screen then reports the trip, and the [stats board](#stats-board) keeps it. Free drive has its own screen: pick a vehicle and one of Tsim Sha Tsui, Mong Kok, Hung Hom, Wan Chai, Kai Tak, Tsuen Wan, Sham Tseng, Tai Wai, Sha Tin Centre, Fo Tan, University Station, Ma On Shan, Tseung Kwan O, Hang Hau, Tiu Keng Leng, Po Lam, Sai Kung Town, HKUST, Pak Tam Chung, Pak Sha Wan, Tai Po Market, Tai Mei Tuk, Tai Wo, Pak Shek Kok, Kennedy Town, North Point, Aberdeen, Stanley, Route Twisk, Tai Lam Tunnel, Tsing Lung Tau, Sunny Bay, Tuen Mun, Lam Tei, Tuen Mun Ferry Pier and Chek Lap Kok Link as the start. The Sai Kung District starts have guided circuits on **F1–F4** and **Alt+1–4** ([Sai Kung District](SAI_KUNG.md)), the Tai Po District starts on **Alt+5–8** ([Tai Po District](TAI_PO.md)), [Hong Kong Island](HONG_KONG_ISLAND.md) on **Alt+Shift+1–6**, [Tsuen Wan District](TSUEN_WAN_DISTRICT.md) on **Alt+Shift+7–0** and [Tuen Mun District](TUEN_MUN.md) on **Alt+9**, **Alt+0**, **Alt+-** and **Alt+=**. The Sha Tin circuits use **F5–F9**. **Shift+1** through **Shift+9** work on keyboards where the function keys control other features. The starting positions use Nathan Road and the existing directed drive approaches. A route-free bus has no scheduled stops, passengers or scoring. The guided drives are still available through their shortcuts, from the Free drive screen or while stopped in a drive.

On a fresh launch the menu screens show map data only. Browsing a briefing, changing the camera or switching starting points leaves the 3D world unloaded. Confirm a service or starting point, or use a guided shortcut, to [load the first drive](STARTUP_PERFORMANCE.md#first-drive-loading). Input during the transition cannot change the selected drive. The same scene serves subsequent selections.

Press **M** during a service to see the nearby streets, the bus and the next stop. Press **Enter** on that map to see the whole route and the stops around the next one. The itinerary marks the next stop with **NEXT** until the service ends or you abandon it with **Tab**. **Shift+M** switches to the Hong Kong overview. The bus stays paused while either map is open. [Map controls and tests](MAP_REVIEW_FIXES.md#route-guides)

## Services

The six services are real franchised bus routes. Numbers, stop names, stop positions and route lines come from the Transport Department. The road surface, lane positions, stop furniture and waiting passengers are authored; there is no ridership data, timetable or fare.

| Route | Operator | From → to | Length | Stops | Passengers |
| --- | --- | --- | --- | --- | --- |
| 1 | KMB | Tsim Sha Tsui → Chuk Yuen Estate | 8.9 km | 24 | 115 |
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

- `Data/bus-routes.json` is the catalog the menu reads: number, operator, origin and destination in English and Chinese, whether the route is circular, length, stop names, area, colour (red for Kowloon, orange for Sha Tin, blue for Tseung Kwan O) and the data file.
- `Data/bus-routes/<number>.json` holds what a drive needs: the signed road section ids (a leading `-` reverses one; `NATHAN` is the separately modelled Nathan Road corridor), where the trip starts on them, its length, and each stop's distance and waiting passengers.

**Adding a route:**

1. In `JSON_BUS.json`, find the features whose `routeNameE` is the route number and whose `companyCode` is the operator, and note their `routeId` and `routeSeq`. One number can have several variants and two directions; `locStartNameE` and `locEndNameE` tell them apart.
2. Add one line to `ROUTES` in the tool (number, `routeId`, `routeSeq`, area, colour and an options dict, usually empty) and rerun it.
3. Run `--route-data-check`, then `--route-check --route=<number>`.
4. Update the route table above and the list of routes in the [README](../README.md).

"N line parts do not fit N stops" or "no legal road path" from the tool, or a failed simulated drive in the data check, mean that variant does not work on this map: choose another route or variant. Add routes a few at a time, because the tool and the data check both stop at the first failure. Heights come from the game's road data at load, so route files carry none.

## Playing a route

| Screen | Keys |
| --- | --- |
| Main page | Up / Down or a click picks Start, Stats, Config or Exit; Enter presses it. |
| Stats | Left / Right or a click switches between Bus and Taxi. Up / Down or a click picks a route or place, running on to the next page. On the Bus tab Enter or Route opens the route's briefing. Esc returns to the main page. |
| Lobby | Left / Right or a click picks Bus route, Taxi or Free drive; Enter opens it. Esc returns to the main page. |
| Taxi | A click or Left / Right selects where the first passenger waits; Enter or Start shift launches. See [taxi shifts](TAXI.md). |
| Route list | Up / Down (or W / S) moves through the listed routes; Left / Right or the pager arrows turn the page; 1–5 or a click picks a route. Enter, Continue or a second click opens the briefing. Esc clears a search, then returns to the lobby; the back arrow returns at once. |
| Search box | Click it or press Ctrl+F (Cmd+F). Every key goes to the box. Up / Down move through the results, Enter opens the briefing, Esc clears and leaves. |
| Briefing | Enter or Drive starts, C or the Chase / Cab toggle picks the view, Left / Right turns the stop page, Esc returns to the route list. |
| Free drive | A click or Left / Right selects a start, `[` / `]` or a click selects a [vehicle](VEHICLES.md). Enter, Drive or a guided drive key launches. R resets to that start and Tab returns here. |
| Driving | Esc or the pause button pauses. Tab ends the route early. R restarts the same route in place and keeps the view in use. |
| Pause | Resume (Esc), Restart (R), End route (Tab), Config (O), Main page (Q). On a guided drive R starts the selected service, and its station is labelled with that route. |
| Results | Left / Right or a click on a station picks a stop. R drives the route again, Enter or Tab goes to the route list, S to the route's stats, Q to the main page, Esc goes back to the route list. |
| Config | Sound volume, fullscreen and the starting camera (Chase or Cab), with a read-only list of keys. A V-key mute greys the slider and crosses out the speaker; moving the slider lifts it. Guided drives in the bus always open in the cab. Esc goes back. |

Everything on these screens also works with the mouse. Config choices are saved in `user://settings.cfg` and finished trips in `user://trips.json`; checks and captures, which run with flags, neither read nor write them.

**Search** matches the start of a route number, of an operator name or of both ("KMB 1"), part of an area name, or part of a stop, origin or destination name in English or Chinese. A route found by a place says which one. New search text selects the listed route with that number, otherwise the first result; a choice made afterwards with the arrows or chips stays. **Filters** are area chips followed by length chips in one row that wraps when it is full; a second click on the chosen length lifts it. They combine with the search. Area chips come from the catalog and length chips show only the bands that have a route, so a new route or area needs no menu code. Five routes show per page. The selected route is always one of the results, and with no results nothing can be started.

The briefing shows the stops as a line diagram, ten per page. The preview map numbers the listed stops that have room for a number and shows the rest as dots. The M map during a trip keeps the next stop in view.

The [guided drive shortcuts](../README.md#play) work on the Free drive screen (and while stopped in a drive), not on the route list, so letters typed with the search box unfocused do not start a load. Their full list is on the in-game overview map (**Shift+M**). **[** and **]** change the vehicle on the Free drive screen, so the Beacon Hill drives start only from a stopped drive. Screen state is in `Scripts/Main.Screens.cs`; the main page, lobby, config, stats, pause and results are Godot controls (one `*Screen.cs` each); the route list, briefing and free drive picker are drawn by `Scripts/Hud*.cs` with their input in `Scripts/Main.RouteMenu.cs` and `Scripts/Main.FreeDrive.cs`.

Pull into the green bay, stop with the bus aligned to the road and press E. After four seconds of boarding, press E again. The E prompt waits until the bus has stopped. Past the bay, stop and press Q to reverse back to it; R restarts the whole route. The parking brake releases when the sliding doors finish closing. A stop left more than 30 m behind counts as missed so the trip can go on; the terminus can never be missed. Serving the terminus ends the trip. The turn arrow at the top of the screen shows each junction turn on the route from 220 m ahead.

The HUD shows the passengers aboard; the results screen shows the total carried. Up to four figures represent each stop's full headcount. At each served stop after the first, the earliest party still on the bus leaves through the middle door. Each new party crosses the front step and takes a seat with the same outfit. On a long route the parties riding longest give up their seats when the bus is nearly full; the total carried is unaffected. Closing the doors early restores the original queue and seats. The counts change only at the end of the four seconds. Missed stops have no exchange.

The results screen shows journey time, distance actually driven, stops served, passengers boarded, bay accuracy (the mean distance from the bus centre to the stop mark when boarding finished), contacts, red-light crossings and speeding, with the stops as stations on the route's line (a tick, or a yellow station with a cross for a missed one). The text under the line gives the picked stop's arrival time, distance from the mark and boardings. The arrival time is when the doors first opened in that bay, not when boarding finished. A time that beats the route's best turns green and names the old one. Signals and taxis exist only on the original Nathan Road and Tsim Sha Tsui junctions, which only KMB 1 passes.

## Stats board

A trip is recorded when a route is finished at its terminus. One ended early, restarted or left for a menu is not, and neither is a free drive. A [taxi](TAXI.md) fare is recorded when the passenger is dropped off, even if the shift then ends early.

The **Bus** tab lists the routes, most driven first; each line's length is its share of the most driven route's count. The chosen route shows its drives, best and average time, clean drives (no speeding, contact, red light or missed stop), its last ten drives side by side and the all-time total of each fault. Best and average time count only drives that served every stop; the others show as grey stations and set no time. There is no timetable, so times are only compared with the player's own.

The **Taxi** tab lists the 36 taxi places as destinations, with the fares taken to each and what they earned, on the regional road map. Where places stand close together their counts are moved apart, so a badge can sit a little off its place. Taxi times are kept but not ranked, because fares to one place start from different pickups.

`Scripts/TripLog.cs` holds the trips and their file, and stores no totals: `StatsScreen` works every figure out from the list when it opens. It needs no world, so it opens before the city has loaded. Each save replaces the file only once it is fully written. A missing or unreadable file is an empty board. To start over, delete `trips.json`.

## Overspeed

The bus pulls toward a 70 km/h top speed, the legal cap for a bus in Hong Kong regardless of the posting (Road Traffic Ordinance s.40(5)). `BusController.IntegrateSpeed` keeps the bus's acceleration curve unchanged below the old ~52 km/h ceiling, then tapers to a slower rate up to 70 km/h, so every existing drive (capped well under 52 km/h by its scripted throttle) behaves exactly as before. The [other vehicles](VEHICLES.md) have higher top speeds and get the same warning.

`Overspeed.Step` is a pure function, tested directly like `IntegrateSpeed`: it takes the current speed, the posted limit (`PostedRoadLimit`, the same value behind the HUD's limit badge) and the physics time step, and returns the new state. More than 3 km/h over the posted limit starts an excursion; the HUD warns — the dial's number and arc turn red beside the limit sign — once that has held for a full second, in every mode. The event is counted at that moment and stays one event until the bus is back at the limit. An unposted stretch never starts an excursion; one already in progress is held, and ends if the bus slows to the last known limit. Prompts such as Keep left and the map limits show at the bottom of the screen. The results screen's Speeding stat is the trip's event count and largest excess, reset to zero by a restart like the other trip counters.

## How a route is laid out

The catalog loads at startup. A route's line, lanes and turns are built when it is first selected. Its stops and queues are built with the world for the route selected then, otherwise on its first drive, so more routes do not slow loading and highlighting a card places nothing. Only the selected route's stops are out. The exception is a route on Nathan Road: its line is built and its stops are placed with the world, because the corridor's lane lines and arrows break at its bays whichever route is selected.

The harbour roads are government centrelines given authored widths, except in Sha Tin District, where the widths come from the [government's map](SHA_TIN_DISTRICT.md#widths-and-lanes). Bus lanes are fitted from those widths, not from surveyed lane markings.

- **Reference line.** The sections are joined, averaged over ±8 m so junction jogs do not jerk the lane, then corners tighter than a 12 m radius are eased so the bus model can turn them. Easing can cut a few metres inside a junction corner.
- **Kerbside lane.** Every 2.5 m the fit scans left for the first 2.5 m of ground that no same-level carriageway covers. That edge plus 2.4 m is the running lane. On decks, in tubes and where a wide road loses an outer lane, the running lane stays inside the hard edge. Inside left turns it moves toward the line, a median removes junction mouths, and lane changes are limited to 0.12 m per metre. On the Nathan Road corridor the lane stays at −7.3.
- **Progress.** Guidance, stop detection and the map follow the bus from where it last was (60 m back to 160 m ahead), because routes cross and repeat their own roads. After a reset it rejoins the line where the bus is on it and heading the right way.
- **Road edges.** The harbour and district roads are separate strips, and the lane may cut a junction corner or follow a merge onto the next one. Where a neighbouring strip sits a little above the vehicle's underside, the bus or any other [vehicle](VEHICLES.md) rides over its edge (up to 0.35 m) instead of stopping against it, and edges of up to about 1.5 cm do not make it hop at speed. At low speed it also rolls over a higher edge without leaving the road (checked at 4.5 cm). This applies to every road with a surface of its own (raised roads, hill roads and tunnels) and to the ground; walls, parapets and kerbs elsewhere still stop the bus.
- **Stops.** A bay sits 0.4 m nearer the kerb than the running lane. A shelter needs clear pavement 4.9 m beyond the bay centre; otherwise a flag pole stands beside the bay door. Sites must be clear of building footprints, scenery, carriageways and the two Kowloon Park entrances on Nathan Road, and a bay never lies across a pedestrian crossing, a signal's stop line or a [lane arrow](ROAD_POLISH.md#one-way-streets). Where the published position has no room, the bay moves up to 20 m along a straight stretch. Where nowhere has room for furniture and a full queue, a pole and its queue stand on the kerb edge; `--route-check` logs these.

Generated park and street objects keep out of a fixed table of reserved corridors, `SceneryStopReservations`, taken from stop sites of the earlier fictional services. The seeded scenery and the baked terrain masks depend on that placement, so changing routes moves no scenery. Walking passengers feed neither, so they keep out of the current stops only; route-side walks are generated for the route selected when the world is built.

## Map drawing

The live GPS draws the nearby part of the street network, including the Nathan Road model, with the bus facing up. The local map starts north-up, about 1.7 km wide. Both use the same road lines and bus pose. The HUD caches roads inside a padded area and clips each stroke to the current view. The service line follows the driving lane through each stop bay. Zooming around the cursor preserves the selected world position. Panning affects only the paused local view.

The menu screens prepare their preview map at startup. Neither the corner GPS nor **M** needs a texture of the entire region. **Shift+M** creates the regional overview on first use. Opening a guided Free Drive itinerary creates the guide and its small regional inset independently. These views render while the bus is paused.

After a frame finishes, the HUD keeps each map texture and releases the drawing commands for its road network. Returning to the same route reuses the preview. Changing the route redraws its background when the bounds change. If several selections arrive before the next frame, one canvas draws the latest selection. Resizing refreshes only the views already created.

The regional overview, inset and route preview simplify and cull their road backgrounds. Before allocating projected points, the HUD checks whether a polyline can reach the padded canvas. The bounds include every bend, so a road can start and end offscreen and still cross the map. Simplification joins existing points, preserves endpoints and keeps the visible linework within 0.35 physical output pixel of the original. The HUD draws the lines of each class as one polygon with soft edges, which goes when the drawing commands are released. Godot's own soft lines look the same, but the renderer keeps their memory for good. Route geometry, collision and driving physics use the original road data.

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
./run.command -- --ui-capture                         # evidence/ui/*.png: every screen and HUD state; native renderer only
./run.command --headless --fixed-fps 60 --single-threaded-scene -- --self-test  # includes --route-check and --vehicle-check after the harbour drives
```

`--route-data-check` reads only JSON, so it runs without the DVC binary assets. It asserts that each route matches its catalog length within 1%, that stops are in order and at least 59 m apart, that the lane stays on the kerb side, that progress follows the line every 5 m, that a lost bus rejoins the leg back without skipping ahead and cannot board a bay it has driven past, and that a simulation of the bus steering and pedals reaches every stop within 3.5 m of the lane and 3 m of each mark. It then drives the main page, lobby, config, stats board (with a trip file of its own), route list, briefing, free drive picker and a stand-in results screen through real input events: paging, filter chips, search in both languages, an empty result, that typing reaches no shortcut and that the vehicle keys and chips work only outside the search box.

`--route-check` also builds every route's stops and checks that highlighting a card builds none, that shelters stand under their own route's node, queues, map labels and walker clearance, restarts with R part way through a trip, paused, from the results kilometres away and after a completed service without rebuilding the world, checks that the buildings, scenery and roads around the start stream back in and that R after a guided drive in a taxi brings back the bus, exercises boarding, the menu, pause, results, free drive, a missed stop and an abandoned trip, checks that every drivable vehicle rides over a low road edge but not the same step elsewhere, that the bus does not hop at an edge of 2 or 16 mm at speed and that it takes its tilt from the road under both ends, then drives with the player's controller. It repeats the menu checks in the running game. Each drive must serve every stop with no contact, no red-light crossing and no lane departure over 3.5 m. On every physics step the service test checks all six tyres for a road or ground surface within 16 cm. A second ray 10 cm inboard covers a tyre straddling a seam. A missed wheel stops the test and reports the route, distance, street and wheel position. The 296M drive also checks that the speed badge stays at 70 km/h through the Po Hong Road fork.

## Limits

Lane positions come from road widths, which are authored outside Sha Tin District, not from surveyed lane markings. Only one direction of each route exists. There are no other buses, timetables or fares, and no traffic beyond the Nathan Road taxis. There are no walking pedestrians along 281, 81K and 296M, and few along 211 and 22D. Stop clearance does not test the Sha Tin and Sai Kung backdrop buildings, so check a new route's stops there by eye. The scripted test driver proves the routes can be driven cleanly; it is not a player benchmark.

## Verification

`--route-data-check` covers the data and the menu, `--route-check` adds the built world and the driven routes, and `--self-test` includes `--route-check` and `--vehicle-check`; [the commands are above](#reproduce-checks-and-views). On 23 December 2026 CI ran `--self-test --route=all` with the real assets: it drove all six routes to their termini and passed. That run was made before the last review fixes and before the 24 December menu and HUD redesign.

Pull requests run only the `core` self-test shard. Pushes to `main` and manual runs use all nine shards. The core job also checks the map guides, drives all six services and tests the vehicles with live harbour paging.
