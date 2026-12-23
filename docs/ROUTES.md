# Bus routes and trip results

**Scheduled alignments.** H2 and H3 follow their harbour drives in the legal direction of travel recorded in the Transport Department centreline survey, the same [surveyed directions](MAP_REVIEW_FIXES.md#free-drive-directions) the free drives use. Before December 2026 they used the older archived point order, which ran parts of both services against one-way traffic. OpenStreetMap one-way data served only as a review cross-check; none of it is bundled or read by the game. H2 starts 1,250 m along drive 7: the earlier part of that drive runs the same Yen Chow Street sections in both directions, and the nearest-point lookup behind guidance and stops cannot tell the two passes apart. Legal direction is all this establishes. The services, their stops and passenger totals remain fictional. The original direction audit covers 29 shortcuts and their branches. The [Sun Tin Wai drive](SHA_TIN_COUNTRYSIDE.md), [five Sha Tin District circuits](SHA_TIN_DISTRICT.md) and [four Tseung Kwan O circuits](TSEUNG_KWAN_O.md) have separate direction and turn checks.

The game opens on the drive selection screen. Pick a service, read its briefing, drive it stop by stop and finish at its terminus. A results screen then reports the trip. The fourth card starts Free drive. Pick Tsim Sha Tsui, Mong Kok, Hung Hom, Wan Chai, Kai Tak, Tsuen Wan, Sham Tseng, Tai Wai, Sha Tin Centre, Fo Tan, University Station, Ma On Shan, Tseung Kwan O, Hang Hau, Tiu Keng Leng or Po Lam. The last four starts have guided circuits on **F1–F4**. The Sha Tin circuits use **F5–F9**. **Shift+1** through **Shift+9** work on keyboards where the function keys control other features. The starting positions use Nathan Road and the existing directed drive approaches. A route-free bus has no scheduled stops, passengers or scoring. The guided drives are still available through their shortcuts.

On a fresh launch the selector displays map data. Browsing a briefing, changing the camera or switching starting points leaves the 3D world unloaded. Confirm a service or starting point, or use a guided shortcut, to [load the first drive](STARTUP_PERFORMANCE.md#first-drive-loading). Input during the transition cannot change the selected drive. The same scene serves subsequent selections.

Press **M** during a service to see the nearby streets, the bus and the next stop. Press **Enter** on that map to see the complete stop list and route. The itinerary marks the next stop with **NEXT** until the service ends or you abandon it with **Tab**. **Shift+M** switches to the Hong Kong overview. The bus stays paused while either map is open. [Map controls and tests](MAP_REVIEW_FIXES.md#route-guides)

All three services are fictional. Route numbers, stop names, stop placements and waiting passengers are authored prototype data, not published bus routes, timetables or surveyed bus stops. Stop names reference a nearby street in the bundled Transport Department centreline data.

## Services

| Route | Name | Length | Stops | Passengers | Geometry |
| --- | --- | --- | --- | --- | --- |
| H1 | Tsim Sha Tsui → Jordan | 1.15 km | 3 | 26 | The original Nathan Road corridor in `Data/nathan-road.json`, lane −7.3, signals and taxis |
| H2 | Sham Shui Po → Mong Kok → Jordan | 3.28 km | 8 | 60 | Harbour drive 7 from 1,250 m (Cheung Sha Wan Road) joined to drive 5 (Nathan Road south) |
| H3 | Tsim Sha Tsui East → Wan Chai | 5.02 km | 4 | 33 | Harbour drive 0 (Salisbury Road, Hong Chong Road, the Cross-Harbour Tunnel) and the first 1,290 m of drive 1 (the Wan Chai loop to Hung Hing Road) |

`Data/routes.json` holds the table. A leg is either `{"nathan": lane}` (the H1 corridor and its stops) or `{"drive": n, "from": metres, "to": metres}` (a government-derived drive from `Data/cross-harbour-runtime.json`, followed in its surveyed direction and optionally cut from the first point at or after `from` through the first point past `to`). Each leg must have a valid, non-empty cut and start where the previous one ends, or loading throws. The runtime file projects canonical `Data/cross-harbour.json`; stop distances are metres along the joined route.

The table and lane fitting load before decorative scenery. H2 and H3 share a temporary carriageway index for lane fitting and pedestrian placement. The game releases it after placing the route walkers. The Wong Tai Sin geometry check rebuilds and releases it separately.

Generated park and street objects keep out of a fixed table of reserved corridors, `SceneryStopReservations`, taken from the stop sites used before the services moved to the legal directions. The seeded scenery and the baked terrain masks depend on that placement: letting them follow the live stop list moved kiosks, whose paving pads are baked into the harbour mask. Moving a service stop therefore moves no scenery, and a new stop has to be chosen where the scenery already leaves room. `CheckRoutes` fails if any decorative object or walking path reaches into a current stop corridor. Walking passengers feed neither the scenery sequence nor the masks, so they keep out of the current corridors only. Actual stops are constructed after the buildings and scenery. The 19 October Mong Kok check caught a generated detail occupying Wong Chuk Street's shelter area; [the scenery follow-up](MONG_KOK_OPEN_SPACES.md) records the fix and driving evidence.

Each stop takes a shelter where the pavement allows one and a flag pole otherwise.

| H2 stop | Chinese | Distance | Furniture | Passengers |
| --- | --- | --- | --- | --- |
| Cheung Sha Wan Road | 長沙灣道 | 125 m | pole | 8 |
| Wong Chuk Street | 黃竹街 | 560 m | shelter | 7 |
| Prince Edward | 太子 | 1,095 m | pole | 5 |
| Mong Kok Road | 旺角道 | 1,541 m | shelter | 10 |
| Nelson Street | 奶路臣街 | 1,815 m | shelter | 12 |
| Waterloo Road | 窩打老道 | 2,471 m | shelter | 9 |
| Gascoigne Road | 加士居道 | 2,860 m | shelter | 3 |
| Saigon Street (terminus) | 西貢街 | 3,166 m | shelter | 6 |

| H3 stop | Chinese | Distance | Furniture | Passengers |
| --- | --- | --- | --- | --- |
| Hong Chong Road | 康莊道 | 165 m | shelter | 9 |
| Tunnel Interchange | 紅隧轉車站 | 1,425 m | shelter | 14 |
| Marsh Road | 馬師道 | 4,725 m | shelter | 4 |
| Hung Hing Road (terminus) | 鴻興道 | 4,945 m | shelter | 6 |

Tunnel Interchange sits on the toll-plaza approach, which the centreline data names Cross Harbour Tunnel, to stand near the real interchange beside the Kowloon toll plaza. The route loops back there past Hong Chong Road, so the first stop is early on the northbound leg: the route-selector map needs H3's stop pins about 158 m apart to keep them legible (`CheckServiceMarkerSpacing`, run by `--map-guides-check`).

## Playing a route

| Screen | Keys |
| --- | --- |
| Route select | Use Up / Down or click a card. Keys 1–3 select a service and Enter opens its briefing. The [guided shortcuts](../README.md#play) start immediately. |
| Free drive | Space on the menu or click the card. Left / Right or a click selects a start. Enter or the start button launches. R resets to that start. Tab returns to the previously selected service. |
| Briefing | Enter starts, C picks chase or cab view, Escape returns. |
| Driving | Tab ends the route early. R restarts the same route. Escape pauses. |
| Results | R drives the route again, Enter or Tab returns to route select. |

Pull into the green bay, stop with the bus aligned to the road and press E. After four seconds of boarding, press E again. The parking brake releases when the sliding doors finish closing. A stop left more than 30 m behind counts as missed so the trip can go on; the terminus can never be missed. Serving the terminus ends the trip. A banner warns of each junction turn on the route from 220 m ahead.

The HUD distinguishes passengers aboard from the total carried. Up to four figures represent each stop’s full headcount. At each served stop after the first, the earliest party still on the bus leaves through the middle door. Each new party crosses the front step and takes a seat with the same outfit. Closing the doors early restores the original queue and seats. The counts change only at the end of the four seconds. Missed stops have no exchange. The terminus keeps its authored boarding total and ends the trip with the final load on board.

The results screen shows journey time, distance actually driven, average speed, stops served and missed, passengers boarded, bay accuracy (the mean distance from the bus centre to the stop mark when boarding finished), contacts, red-light crossings and speeding, with a per-stop table. The table's ARRIVED time is when the doors first opened in that bay, not when boarding finished. Signals and taxis exist only on the original Nathan Road and Tsim Sha Tsui junctions, so H2 and H3 have no signals or traffic.

## Overspeed

The bus pulls toward a 70 km/h top speed, the legal cap for a bus in Hong Kong regardless of the posting (Road Traffic Ordinance s.40(5)). `BusController.IntegrateSpeed` keeps the bus's acceleration curve unchanged below the old ~52 km/h ceiling, then tapers to a slower rate up to 70 km/h, so every existing drive (capped well under 52 km/h by its scripted throttle) behaves exactly as before. The [other vehicles](VEHICLES.md) have higher top speeds and get the same warning.

`Overspeed.Step` is a pure function, tested directly like `IntegrateSpeed`: it takes the current speed, the posted limit (`PostedRoadLimit`, the same value behind the HUD's limit badge) and the physics time step, and returns the new state. More than 3 km/h over the posted limit starts an excursion; the HUD warns — red speed digits, a glowing limit badge and an "OVER THE LIMIT" banner naming the limit and street — once that has held for a full second, in every mode. The event is counted at that moment and stays one event until the bus is back at the limit. An unposted stretch never starts an excursion; one already in progress is held, and ends if the bus slows to the last known limit. The oncoming-lane and map-limit notices take the banner's place when they apply. The results screen's SPEEDING stat is the trip's event count and largest excess, reset to zero by a restart like the other trip counters.

## How the new routes are laid out

The harbour roads are government centrelines given authored widths: 12 m on the ground, 6 or 12 m on decks, and 7.3 m between the tube ledges. Bus lanes are fitted from those widths, not from surveyed lane markings.

- **Reference line.** Centrelines jog several metres through junctions. H2 and H3 run on a line averaged over ±8 m with its normal taken from a 20 m chord, so a large lane offset does not jump at a jog. H1 keeps RoadMap's exact 5 m stations.
- **Kerbside lane.** Every 2.5 m the fit scans left for the first 2.5 m of ground that no same-level carriageway covers. That edge plus 2.4 m is the running lane. Painted gaps under 2.5 m between twin carriageways are crossed: a harbour street lamp needs 2.6 m, so none stands in a narrower gap. Nathan Road north of Jordan is two parallel centrelines in the data. Southbound, the kerb is on the outer side, so H2 stays about 4 m left of its own centreline there. H2 has no junction turn prompts; H3 has five.
- **Hard edges.** In a tube the lane is the left lane (−1.85 m), and on a deck it keeps 1.55 m inside the edge, for a bus length either side so the body is inside before a portal.
- **Smoothing.** A ±25 m median removes junction mouths, inside-turn offsets are capped to leave an 11 m turning radius, and lane changes are limited to 0.12 m per metre, always resolved toward the line.
- **Stops.** A bay sits 0.4 m nearer the kerb than the running lane. A shelter needs clear pavement 4.9 m beyond the bay centre; where Mong Kok pavements are narrower, a flag pole stands beside the bay door and the queue waits 3.3 m out. Sites must be clear of building footprints, harbour scenery and other carriageways. Scenery does not yield to a moved stop, so the site has to fit around it.

`--stop-survey` prints the fitted lane every 25 m and every 5 m stretch that is straight, at ground level, steady in lane and has pavement for a shelter (S) or a pole (P). Stops are chosen from that output, then checked against the stop spacing, map-pin spacing and scenery-clearance assertions.

## Map drawing

The live GPS draws the nearby part of the street network, including the Nathan Road model, with the bus facing up. The local map starts north-up, about 1.7 km wide. Both use the same road lines and bus pose. The HUD caches roads inside a padded area and clips each stroke to the current view. The service line follows the driving lane through each stop bay. Zooming around the cursor preserves the selected world position. Panning affects only the paused local view.

The route selector prepares its preview at startup. Neither the corner GPS nor **M** needs a texture of the entire region. **Shift+M** creates the regional overview on first use. Opening a guided Free Drive itinerary creates the guide and its small regional inset independently. These views render while the bus is paused.

After a frame finishes, the HUD keeps each map texture and releases the drawing commands for its road network. Returning to the same route reuses the preview. Changing the route redraws its background when the bounds change. If several selections arrive before the next frame, one canvas draws the latest selection. Resizing refreshes only the views already created.

The regional overview, inset and route preview simplify and cull their road backgrounds. Before allocating projected points, the HUD checks whether a polyline can reach the padded canvas. The bounds include every bend, so a road can start and end offscreen and still cross the map. Simplification joins existing points, preserves endpoints and keeps the visible linework within 0.35 physical output pixel of the original. The HUD groups lines of the same class into `DrawMultiline` calls. Route geometry, collision and driving physics use the original road data.

The native `--map-buffer-check` exercises the local map, regional overview and guided itinerary. It checks the number of active views, reads back the cached pixels after the drawing commands are gone, switches routes twice before drawing and tests a resize to 2880 × 1800. See [Free Drive measurements](STARTUP_PERFORMANCE.md#free-drive-return-test) for the memory results.

## Reproduce checks and views

```sh
./run.command --headless -- --map-guides-check       # 16 free drive starts, GPS controls, 39 guided drives and three services
./run.command -- --navigation-review                 # drive picker, GPS, zoom, route guide and stop screenshots
./run.command -- --gps-check                         # native GPS stop, bridge, legend and itinerary pixel checks
./run.command --headless -- --loading-check          # cold previews, Po Lam first load, repeated input and H2 reuse
./run.command --headless -- --route-check            # data, menu flow, missed stop, abandoned trip, then H1, H2 and H3 driven
./run.command --headless -- --route-check --route=H2 # the same, driving only H2
./run.command --headless -- --stop-survey            # candidate stop sites and fitted lanes for H2 and H3
./run.command -- --map-buffer-check                  # native renderer only; HUD geometry, buffers and 2x resize refresh
./run.command -- --route-capture                     # evidence/routes/*.png: menu, briefing, staged bays, tube, H2/H3 maps, free-drive map, H1 results
./run.command --headless --fixed-fps 60 --single-threaded-scene -- --self-test  # includes --route-check after the harbour drives
```

`--route-check` asserts the route table (three services, H1 identical to Nathan Road, lengths 3,283 m and 5,019 m, 8 stops / 60 passengers with two flag poles on H2, 4 stops / 33 passengers with four shelters on H3, no junction turns on H2 and five on H3, the fitted lane at five distances on each of H2 and H3, all twelve of their stop centres, every 5 m of each service resolving back to its own distance, at most nine stops per service because the results table lists nine rows, scenery and walking paths clear of every stop corridor, and stop labels on the expanded map that stay inside it, clear of district names). It steps the menu with the same input actions as play, starts a free drive from route select and from H3 to check that no service shows on the blinds or map, skips a stop to prove the missed-stop rule, abandons H2 with Tab, then drives every route with the player's controller. A scripted driver steers by pure pursuit, brakes for bends, bays and red signals, and opens the doors at each bay. Each drive must serve every stop with no contact, no red-light crossing and no lane departure over 3.5 m, finish at the terminus, and stop within 3 m of every mark. Each logged arrival must come more than 3.5 s before that stop's boarding finished. H3 must descend below −30 m in the tube.

`--route-capture` stages the bus at bays for its stills; only `results-h1.png` follows a driven trip.

## Limits

Lane positions come from authored road widths, not surveyed lane markings. A service moves toward its line before tight left turns. There are no other buses, timetables, fares or traffic on H2 and H3. The scripted test driver proves the routes can be driven cleanly; it is not a player benchmark.

## Verification — 17 October 2026

Runs used Godot 4.6.2 .NET on Linux in a cloud container. Captures used Xvfb with Mesa llvmpipe software rendering at 1440×900.

- Build: **0 warnings / 0 errors**.
- `--self-test` exits 0 with `ANTILA_SELF_TEST_OK`. That covers the existing road, building, footpath, audio, HUD, signal and harbour-drive checks, then `--route-check`, then the original H1 service. The route drives were:
  - H1: 1,078 m in 267 s of trip time, 3 stops, 26 passengers.
  - H2: 3,752 m in 553 s, 8 stops, 60 passengers.
  - H3: 3,373 m in 432 s, 4 stops, 33 passengers, below −30 m in the tube.

  None of the drives had a contact or a red-light crossing. The scripted driver brakes to halt about 2 m short of each mark, so every bay offset reads 2.0 m. Trip times are the game clock under the check's time scale, not a benchmark.
- That suite ran before the destination-blind overlays were added. With the overlays in place, the driven H1 trip in `--route-capture` also completed. `--route-check` was then repeated on the final build and exited 0. It gave the same distances, stops and passengers, with no contacts, no red-light crossings and no engine errors logged.
- `--restart-check --fixed-fps 60` exits 0 with `ANTILA_RESTART_CHECKS_OK`. All seven reloads keep 4,912 building meshes and 2,456 collision shapes, with no engine errors. An earlier run without `--fixed-fps`, made while a capture run was also using the machine, logged 72 `Handle is not initialized` errors. They came while government buildings were instanced on the second reload. That is the intermittent Godot/.NET handle issue described under [Restart cleanup](ISLAND_EXPANSION.md#restart-cleanup--22-september-2026), at the same call site. The building instancing code is unchanged here, and one clean rerun does not prove the issue gone.
- `--route-capture` saved eight images in `evidence/routes/`, and all eight were inspected. `evidence/` is git-ignored, so they are not committed. Three show route select, the briefing and the results after a driven H1 trip. The other five are staged:
  - the Waterloo Road pole stop
  - Mong Kok from the cab
  - Yu Chau Street
  - the Tunnel Interchange shelter
  - the tube from the cab

## Review follow-up — 17 October 2026

- **Expanded-map legend.** On the M map, H2's eight stop labels started at y=600 and ran down into the footer lines at y=759 and y=784. The same column holds the Yau Ma Tei, Jordan, Tsim Sha Tsui East and tunnel names. The labels already crossed the last two, and ending the list above the footer made them cross all four. Stop labels now list the terminus first in the clear north-east corner of the map, with leader lines to each stop. District names get a panel-coloured backing so those lines pass behind them. `--route-check` asserts that every route's labels stay inside the map and clear of the district names and of each other. `--route-capture` adds `h2-map.png` and `h3-map.png`.
- **Capture boarding.** `--route-capture` is not a self-test launch, so `_Process` advanced the service as well as the scripted driver, and each stop in `results-h1.png` boarded in about 2 s instead of 4 s. The capture now sets `SelfTest`, as `--capture` already did.
- `--route-check` passes with the new label assertion, again driving H1, H2 and H3 with every stop served. `--route-capture` exits 0, and its H2 map, H3 map and H1 results were inspected. Build: **0 warnings / 0 errors**.
- **Free drive presentation.** Starting a free drive used to keep the last previewed service on the bus blinds and on the map. The front blind now reads NOT IN SERVICE and the rear one is blank. Free drive shows nearby streets without a service line or stops. Guided shortcuts draw the selected itinerary. `--route-check` covers both entry points, and `--route-capture` saves `free-drive-map.png`.
- **Arrival times.** The results table's ARRIVED time was logged when boarding finished, at least 4 s after the bus reached the bay. It is now logged when the doors first open in the bay. `--route-check` requires each arrival to come more than 3.5 s before that stop's boarding finishes.
- On the second round, `--route-check` passed with the same drives as above, every stop served. `--route-capture` exits 0 with eleven images. `free-drive-map.png` and `results-h1.png` were inspected: the free-drive map has no route, and the H1 terminus arrives at 03:38 in a 03:42 journey. Build: **0 warnings / 0 errors**.

## Eastern map integration — 21 October 2026

The sourced Hong Chong Road branch `TD_105213` passes through H3's earlier 435 m waiting area. The in-engine stop survey confirms that location cannot hold either a shelter or a pole. The fictional Hong Chong Road stop moves 90 m along the same route to 525 m, within the surveyed 510–540 m stretch of straight, steady, supported kerb with shelter clearance. Route alignments, all other stops and the 33-passenger total stay the same. The full service check is retained as the regression; evidence is in `evidence/east-kowloon-expansion-2026-10-21/`.


## Replay startup residency — 7 November 2026

A replay loads detailed buildings around the remembered service's start from the first bus reset. Previously H2/H3 replay briefly loaded the H1 area before resetting to the selected service; evicting those intermediate chunks could flush renderer work during scene construction. The later `BeginRoute` still owns the fresh trip, passengers, audio, blinds and camera mode. See the [startup-memory follow-up](STARTUP_PERFORMANCE.md#renderer-allocations-during-construction--7-november-2026) for the native driving/reload evidence.

## Verification — 22 December 2026

Pull request CI ran commit `e6c5cdb` with Godot 4.6.2 .NET, headless on Linux, and passed. It built with **0 warnings / 0 errors** and ran `--map-guides-check`, a temporary stop survey, `--terrain-mask-check` and `--route-check`.

- H2 measured 3,283 m, with no junction turns. The drive covered 3,115 m in 466 s: 8 stops, 60 passengers.
- H3 measured 5,019 m, with five junction turns. The drive covered 4,925 m in 646 s: 4 stops, 33 passengers.
- H1 was unchanged: 1,078 m in 226 s, 3 stops, 26 passengers. No drive had a contact or a red-light crossing. Times are the game clock, not a benchmark.
- All three terrain masks matched their committed data, and the retained harbour scenery counts stayed at 1,553 trees, 5,385 lamps, 544 pedestrians and 138 kiosks.
- Walker coverage, sampled every 5 m at ground level: H2 621 of 629 samples within 40 m of a walking path, longest gap 25 m. H3 271 of 486, longest gap **445 m**. The coverage rule is asserted for H2 only, so H3 has a long stretch with no walkers nearby.

After that run, Hong Chong Road moved from 460 m to 165 m and Tunnel Interchange from 1,140 m to 1,425 m, and the measured values became permanent assertions. CI then ran commit `351b4a8` with the full `--self-test` as well as `--map-guides-check` and `--route-check`, and everything passed: the same drive distances, passenger counts and walker coverage (coverage stops at the last stop, which did not move), unchanged terrain masks, and no stop, scenery or walker clearance failures at the new sites.

Walkers then stopped avoiding the retired stop sites. The same checks and the full `--self-test` passed on commit `2814058`: 11 more outer walking paths (2,893 in total), H2 coverage up to 623 of 629, H1 and H3 coverage unchanged, and unchanged drives and terrain masks.
