# Traffic lights

Fourteen authored junctions provide 48 incoming approaches and 96 signal heads, each approach with a kerbside signal and a far-side repeater. Placements follow the bundled government road alignment. Stop lines and crossing boundary studs replace the old zebra paint at the controlled Haiphong, Cameron and Jordan junctions.

| Area | Controlled junctions |
| --- | --- |
| Nathan Road | Peking, Mody, Carnarvon, Haiphong / Humphreys, Cameron, Granville, Kimberley, Hillwood, Austin, Jordan |
| Canton Road | Haiphong, Austin / Austin Road West |
| Chatham Road South | Granville, Mody |

The expansion adds nine junctions and 31 approaches. Named-road projection reuses `RoadMap.NearestStreet`; approaches beyond the H1 endpoint use the full physical road centreline so the Jordan signals are not clamped to the service-route end.

Signal poles use the nearest clear kerb location around their intended position, checking the combined road footprint and building lots and keeping at least three metres between poles. This keeps repeaters out of lanes at skewed crossings and split carriageways. The in-engine check also verifies all 96 poles clear the road and building collision bodies.

The signal model was created through Blender MCP with `Tools/model_traffic_signal.py`. `Art/traffic-signal.blend` retains the editable isolated scene; `Assets/Models/traffic-signal.glb` contains only its 11 meshes (about 100 KB), with three separately controlled lenses, a pale backing border and open sun hoods. Existing Blender scenes are preserved.

The player brakes manually. The HUD shows the next applicable signal within 95 m, with distance measured from the front of the bus. Crossing a red or red-and-amber stop line triggers a warning and increments the completion summary. Resets do not count as movement. Amber crossings are not penalized. Ambient vehicles stop with their front bumper 1.2 m behind the line and resume on green. Obstacle and occupied-loop checks also apply. Pause, map and service completion freeze the signal clock with traffic.

Red-and-amber continues to mean stop; green allows proceeding only when the junction is clear. This follows the [Transport Department's Road Users' Code](https://www.td.gov.hk/en/road_safety/road_users_code/index/chapter_5_for_all_drivers/traffic_light_junctions_/?print=1). [Amber means stop unless already too close to stop safely](https://www.info.gov.hk/gia/general/201101/05/P201101050114.htm).

These are prototype placements and timings, not surveyed signal installations or live traffic data. Each junction repeats a 54-second cycle, with authored offsets stored beside each junction in `Scripts/Main.Signals.cs`:

| Cycle seconds | Main road | Cross road |
| --- | --- | --- |
| 0–24 | Green | Red |
| 24–27 | Amber | Red |
| 27–29 | Red | Red |
| 29–31 | Red | Red + amber |
| 31–47 | Red | Green |
| 47–50 | Red | Amber |
| 50–52 | Red | Red |
| 52–54 | Red + amber | Red |

Turning drivers must yield to oncoming traffic. There are no protected turn arrows, pedestrian phases, demand sensors or cross-street AI vehicles.

## Nathan Road traffic

The H1 corridor carries 30 vehicles. Each southbound lane carries ten vehicles, with cruising speeds of 6.5 m/s near the kerb and 8 m/s in the inner lane. Ten more travel north at up to 7.5 m/s in the inner lane, leaving the kerb lane open for bus stops. Each lane has a staggered mix of all five types.

| Vehicle | Count | Collision length | Appearance |
| --- | ---: | ---: | --- |
| Private car | 9 | 4.45 m | Six paint colours, raked rear screen and six-spoke wheels |
| Taxi | 7 | 4.50 m | Red body, taller silver roof, taxi lamp and bilingual door lettering |
| Cargo van | 6 | 5.25 m | Three paint colours, express livery, ribbed roof and split doors with hinges and reflectors |
| Minibus | 5 | 6.95 m | Cream body, red or green roof, bilingual route 8 boards and folding kerbside doors |
| Double-decker | 3 | 10.85 m | Kowloon side panels, H1 Jordan northbound and S1 Star Ferry southbound |

`Scripts/Main.TrafficModels.cs` builds the two sedan profiles, van and minibus in Godot. The ambient double-decker uses the original bus GLB with extra glazing, wipers, lights, grilles and wheel trim attached only to traffic instances. The player's bus is unchanged. Each body style and paint combination shares a single vertex-coloured detail surface. Small lettering has a shorter visibility range than route boards.

The window tint is a fixed colour gradient. Wheels, lamps and doors are static details. Registration numbers, liveries and route boards are fictional scenery. Ambient buses stay in their lanes and do not board passengers.

`Scripts/Main.Traffic.cs` uses each vehicle's half-length to measure the distance from its nose to the signal. The gap between vehicle centres accounts for both half-lengths, 1.5 m of bumper clearance and one second of travel at speed. Each vehicle follows the same leader across the loop boundary. Godot collision checks also cover the player's bus and obstacles. Stops at signals and obstacles can be abrupt.

At bends, vehicles use the same road direction for their heading and lateral offset. `RoadMap.Forward` samples the centreline 2 m ahead and 2 m behind. This keeps vehicles moving forward as they cross the joins between 5 m road segments. Previously the lane offset could jump backwards at a join, so a stopped bus behind a vehicle could block it from pulling away.

## Traffic benchmark

The comparison uses the streamed H1 scene after the rebase onto `f09410c4`. The player bus stays at the 22 m start. The seven taxis use the original spawn points, model and movement loop from that revision. Both 30-vehicle fleets use the corrected lane offsets, identical spawn points and the same movement rules. Only their models differ.

| Fleet | Median movement (ms) | p95 movement (ms) | Median draw calls | Median primitives | Median frame (ms) | p95 frame (ms) | FPS |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Original 7 taxis | 0.0620 | 0.0908 | 3,867 | 2,793,363 | 1,870.5 | 2,096.6 | 0.536 |
| 30 vehicles before polish | 0.2517 | 0.3770 | 4,116 | 2,867,388 | 1,905.8 | 2,095.1 | 0.526 |
| 30 detailed vehicles | 0.2524 | 0.3407 | 4,076 | 2,946,801 | 1,856.4 | 1,991.5 | 0.543 |

Moving 30 detailed vehicles took 0.190 ms more per tick at the median than moving seven taxis. That puts the detailed fleet at 1.51% of a 16.67 ms tick. Its 99th percentile was 0.446 ms, with one outlier at 16.69 ms. At the same vehicle count, median whole-scene draw calls fell by 0.97% and primitives rose by 2.77% with the detailed models.

Godot 4.6.2 .NET Debug ran on Linux with a four-core AMD EPYC 9V74 CPU quota. The headless run measured 10,800 movement updates per fleet across three rounds at 60 Hz after six seconds of warm-up per round. Movement includes collision tests and signal queries. It excludes updating the signals themselves and the rest of the physics step.

The 1280 × 800 cab test used Mesa llvmpipe software rendering with GL Compatibility. Each fleet contributed 30 measured frames in three rounds of rotating order. Each block skipped three warm-up frames. FPS uses the reciprocal of the mean elapsed time between completed draws. These short CPU-rendered runs cannot establish hardware GPU performance, stutter during driving or the impact of streaming new districts.

The [local report](../evidence/traffic-benchmark-rebased/report.html) includes the cab views and movement traces. The ignored `evidence/traffic-benchmark-rebased/` directory also holds raw timings, engine logs, methodology and a rerun script.

## Reproduce checks and views

```sh
./run.command --headless -- --self-test
./run.command --headless -- --signal-check
./run.command --headless -- --route-check --route=H1
./run.command -- --signal-capture
```

`--signal-check` checks one tick of movement across every interior 5 m join in each traffic lane. It also places a stationary bus 30 cm behind a car at Granville and verifies that the car pulls away. A successful run prints `ANTILA_TRAFFIC_MOTION_OK`.

A separate ten-minute run at 60 Hz tracked all 30 vehicles and counted backward movements over 1 mm along the previous heading, excluding loop resets. The count fell from 720 to zero. The largest forward step fell from 0.908 m to 0.144 m. Vehicles pulled away in all three close-following tests with gaps of 9, 10 and 30 cm. The before and after traces are in `evidence/review-trace.log`, `evidence/review-brake.log` and `evidence/traffic-fix-trace.log`. See `evidence/traffic-fix-signals.log` and `evidence/traffic-fix-h1.log` for the signal and route checks.

The fleet detail review uses the Godot close-ups in `evidence/traffic-detail/` and the street views in `evidence/before-nathan-traffic.png` and `evidence/nathan-traffic.png`. The street view comes from `--signal-capture`. The separate close-ups use a temporary studio scene with the same traffic models. See `evidence/polish-build.log`, `evidence/polish-final-h1.log` and `evidence/polish-capture.log` for the build, drive and street capture logs.

The existing in-engine check verifies all 48 approaches are aligned with roads, selected correctly from their incoming lanes, and extend to Canton, Chatham and Jordan. It also covers the full cycle and transition boundaries, nonconflicting greens, front-bumper red/red-and-amber crossings, opposite-lane and reset rejection, lit-lens materials, the fleet mix in each lane, double-decker stops in both directions, a minibus queuing behind a double-decker, spacing across the loop and pause/map/completion freeze. The physical route driver obeys the signals; the Granville right-turn check also waits for a gap in all three through lanes before entering. The existing road-clearance, audio, service and side-street checks remain enabled.

`evidence/traffic-expansion-test.log` records the expanded driving checks; `evidence/traffic-placement-check.log` records the focused signal, pole-clearance, audio and pause/traffic regression checks after the final pole-spacing adjustment. `evidence/traffic-expansion-capture.log` and `signal-red.png`, `signal-red-amber.png`, `signal-green.png`, `signal-amber.png` and `signal-junction.png` show actual Godot renders. The additional `signal-peking.png`, `signal-canton.png`, `signal-chatham.png` and `signal-jordan.png` show the expanded coverage. Capture mode holds a fixed bus pose and signal clock to compare the four aspects. It also saves the starting traffic on Nathan Road in `evidence/nathan-traffic.png`.

Initial five-junction pass verified on 12 September 2026: C# built with zero warnings/errors; signal checks and all 3,110 road-clearance queries passed. The bus drove 366 m west via Haiphong and 790 m east via Granville, then completed the 1.08 km service with 26 passengers, no new contacts and no red-light crossings. All four aspects and the repeaters were inspected in rendered cab/street views.

Expanded coverage verified on 12 September 2026: the complete 1.08 km service and both side-street drives passed with no new contacts or red-light crossings. All 48 approach directions, 96 pole clearances, signal phases, taxi stops/restarts and pause states passed. The final C# build had zero warnings/errors.

Short-run shutdown initially failed inside Godot 4.6.2 C# instance-binding finalization. Automated exits now collect temporary managed resource wrappers and wait for their finalizers while the engine is still alive, before requesting shutdown. The focused check and final rendered capture both passed and exited cleanly after this change.

The renderer draws each signal head and pole within 450 m of the camera. All signal timers, lamp updates, crossing checks and traffic decisions continue at every distance. The HUD still shows signals within 95 m.
