# Sha Tin District

On the Free drive screen, press **Shift+9** or **F9** to take the double-decker from Tai Wai to Wu Kai Sha and back. The circuit crosses the Shing Mun River, passes Sha Tin town centre, follows the racecourse side of the valley to University Station and crosses to Ma On Shan. Return through Shek Mun along Tai Chung Kiu Road. **M** opens the local GPS, **Enter** shows the itinerary and **Shift+M** opens the regional map.

On a Mac, use **Shift+5** through **Shift+9** on the number row to avoid the system controls on the function keys.

| Key | Start | Turnaround | Out and back |
| --- | --- | --- | ---: |
| Shift+5 or F5 | Sha Tin Centre | Tai Wai via Tsuen Nam Road | 5.53 km |
| Shift+6 or F6 | Fo Tan | Sha Tin Wai via Fo Tan Road | 5.59 km |
| Shift+7 or F7 | University Station | Science Park | 3.72 km |
| Shift+8 or F8 | Ma On Shan | Shek Mun via Wu Kai Sha | 11.54 km |
| Shift+9 or F9 | Tai Wai | Wu Kai Sha via University Station | 23.27 km |

Distances follow the horizontal centreline. The bus takes the left lane and rounds corners, so its odometer will differ. The first four starts also appear on the **Free drive** screen. Select a place and press **Enter** to roam without a guide. **=** and **comma** still start the [Lion Rock Tunnel and Sun Tin Wai drives](SHA_TIN_COUNTRYSIDE.md).

## Coverage

The network covers all of Sha Tin District: both banks of the Shing Mun River, Tai Wai, Sha Tin Centre, Sha Tin Wai, Siu Lek Yuen, Shek Mun, Fo Tan, the racecourse, the university, Science Park, Ma On Shan, Wu Kai Sha, the hill roads and the long tunnels. It holds every Transport Department (TD) centreline section in the district that the game did not already have, except Shatin Pass Road (it is in the [Sai Kung](SAI_KUNG.md) table), plus reviewed sections that connect it to Kowloon through the Tsing Sha Highway (8), Tate's Cairn Tunnel (7) and the Shing Mun Tunnels (18).

| In the district table | |
| --- | ---: |
| Road sections | 2,999 |
| Centreline length | 320.42 km |
| One-way / two-way sections | 2,025 / 974 |
| Bridge deck sections, without the two of the Tai Wai Tunnel | 220 (36.75 km) |
| Tunnel sections | 12 (21.83 km) |
| Grade-separated crossings | 296 |
| Building parts | 8,250 |
| Park outlines | 97 |
| Planted trees | 24,565 |
| Bridge piers | 738 |

The importer counts 97 sections with no legal way out and back to the older streets: dead ends, private roads and limits of the map. All are built, but no circuit uses them. A few one-way roads end at the district edge, where their continuation is not in the game.

The [Sai Kung District](SAI_KUNG.md) table carries on from this one. It holds Shatin Pass Road above the city (TD sections 163844 and 163851, 1.19 km of their 3.03 km inside Sha Tin District), whose only ways out are on the Sai Kung side, and the roads that lead on from Ma On Shan along Sai Sha Road. The [Tai Po District](TAI_PO.md) table carries on to the north, and the [Tsuen Wan District](TSUEN_WAN_DISTRICT.md) tables to the west, from Cheung Pei Shan Road.

## Sources

Map data © HKSAR Government, under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The extracts below were retrieved on 23, 26 and 29 December 2026 UTC. Their metadata keeps request URLs, times and response hashes. The importers refuse an extract whose SHA-256 differs from the pinned one.

| Extract | Content | SHA-256 |
| --- | --- | --- |
| [sha-tin-district-source.json](../Data/sha-tin-district-source.json) | [HAD district boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0), [TD centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10) (2,999 sections), speed postings on 332 sections. For these and the retained roads: 4,121 prohibited turns, 628 prohibitions, 153 vehicle restrictions | `60ff0562573d7098ec13a18497a8aff31fb2fdc9668718a3d25062145411b936` |
| [sha-tin-district-building-source.json](../Data/sha-tin-district-building-source.json) | 8,239 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0) | `07993cc5418a9743f887629a9342e08fe11681852b2507de8d819b5e325f582d` |
| [sai-kung-source.json](../Data/sai-kung-source.json), [tai-po-source.json](../Data/tai-po-source.json), [tsuen-wan-district-source.json](../Data/tsuen-wan-district-source.json) | TD centrelines of the next districts. This bake keeps verges, buildings and trees off the roads that lead on | See [Sai Kung](SAI_KUNG.md#sources), [Tai Po](TAI_PO.md#sources) and [Tsuen Wan](TSUEN_WAN_DISTRICT.md#sources) |
| [district-elevation-source.json](../Data/district-elevation-source.json) | 457,229 height controls from CEDD basemap layers 393 (contours) and 382 (spot heights) | `1ac8e5d3e51124c52d00cc60158fc80dfc1839a653fde7bf55ad1217cad6c2e0` |
| [district-landscape-source.json](../Data/district-landscape-source.json) | CEDD basemap layers 408 and 411 (water), 517 (country parks), 409 (sites), 397 (sports), 402 (footbridges) | `bb0817269c64deb02a25a300d57810b6fb25f290e21bf176409374c43554206b` |
| [sha-tin-road-widths.json](../Data/sha-tin-road-widths.json) | Width of the paved road, 9,798 values on 2,006 sections, measured on CEDD basemap layers 403 and 405 (roads and flyovers of the Lands Department's 1:1000 map) | `0ecf607467fc9e876bea7936d1084dfe0437edc14745c07ed5df313bac9d99a2` |

The TD route archives of the same edition. Turns, access and speeds come from them, and the centrelines from the CSDI layer above:

| Archive | SHA-256 |
| --- | --- |
| CENTERLINE | `9f3dcc7cdfcb34a52950cd8aa2691f0a6190e9cb70789edf2731700d5537c921` |
| TURN | `4a807ef2565a8a6b06c0f4743a9aa7bb9c735f3cd7467d6bc77e779d3541881c` |
| PERMIT | `2dd9ad6db9a0b28169bb42b1a56384acb00fa8e9d6d294fc572ebd0f87b79a71` |
| PROHIBITION | `72116883dd5ffeca7eed9da4a8da4f2df62f735e0bf77b4bc3ec24a97c10b906` |
| VEHICLE_RESTRICTION | `36ca1d1554aa8c8bcd000e1190e4201962288eb097b7add21b4520af3d76c598` |
| SPEED_LIMIT | `cc70c0c4aa58cf01c050e7a0cf56a0c168d99103ff8ef03458f8c9bdd24ee3eb` |

The bake also reads retained data: the Lion Rock survey grid and roads, the Sun Tin Wai surveys, and the Kowloon and harbour road and building tables. [sha-tin-road-profiles.json](../Data/sha-tin-road-profiles.json) holds the 73 retained Tai Wai roads at the heights that the game gives them.

## Roads

Paths use TD's travel order, in local metres, simplified to 8 cm. Speed limits come from TD postings (30 km/h 0.34 km, 70 km/h 32.9 km, 80 km/h 54.1 km, 100 km/h 9.4 km) and default to 50 km/h (223.6 km). A posting drawn for one direction applies to both.

The bake checks each of the five circuits against one-way directions, prohibited turns and bus access records (4.6 m height, 11 m length, 24 t), also on the retained roads that they use. A limit on one direction of a retained road closes it both ways, because those roads do not keep TD's point order. Free drive does not enforce turn or access restrictions.

Where two level arms of a junction meet at 40 to 140 degrees, the game paves the inner corner out to a kerb radius of 6 m (less on a short arm, and with a notch left open where the corner is sharper than 60 degrees), an authored shape. It also paves the wedge that stays open on the outside of a bend where a road forks. Five tight turns in Sai Kung District also get up to 1.75 m of extra width where the bus swings out.

The edge of a deck more than 1 m up, and of any road close beside another with a drop between them, has a solid barrier, also where one road is split into two sections. It is open only on the side where another road joins or turns off at the same level, for the few metres next to the junction. Any other road on a hillside has only a kerb and a pavement, and the ground beside it can lie several metres lower. The barriers are authored, not surveyed.

The district meets the retained Tai Wai roads at 41 joins and the retained Kowloon streets at 8, at the heights those roads already had. Where a new road leaves an older street on a slope, the game seats the edge of its asphalt on that street.

### Widths and lanes

Widths come from the government's 1:1000 map. `Tools/measure_road_widths.py` measures the paved road across each centreline about every 25 m. Lines of one level that share the paving share its width. The importer then gives each section one width:

- A road takes the median between two junctions, or the usual width of the whole road where the two differ by no more than 2 m. It does not change its width at every bus bay.
- Carriageways side by side make room for each other. No road is under 6 m, and the widest is 20.4 m.
- Three sections take only their own part of a wider paving (`OWN_WIDTHS`): two of Science Park Road, which share one of 19.8 m with the ramp beside them, and Tate's Cairn Highway between the toll plaza and the tunnel.
- The tunnels, 659 other sections (17 km, most of them under 25 m long, with no measured part of the same road at their ends) and three reviewed sections keep 6.8 m (one-way) or 7.4 m (two-way). The 73 retained Tai Wai roads keep their authored 10 to 12 m.

73% of the 267 km that the map gives a width for lies within 1.5 m of it. The game's road is narrower than that on 49 km and wider on 22 km. Most of this is where a road widens for a junction, a bus stop or a slip road in the middle of a section. On Tsing Sha Highway it is also the Tai Wai Tunnel and the ramp beside it, which stay at 6.8 m.

| More than 1.5 m off the map | Measured | Narrower in the game | Wider in the game |
| --- | ---: | ---: | ---: |
| Slip roads and access roads without a name | 33.1 km | 6.3 km | 3.3 km |
| Tsing Sha Highway | 9.5 km | 4.0 km | 1.1 km |
| Tate's Cairn Highway | 13.7 km | 2.7 km | 1.6 km |
| Sai Sha Road | 10.0 km | 2.3 km | 1.7 km |
| Tai Po Road, Sha Tin | 8.3 km | 1.9 km | 1.1 km |
| Ma On Shan Road | 7.7 km | 2.1 km | 0.7 km |
| Sha Tin Road | 8.0 km | 1.7 km | 0.6 km |
| Lion Rock Tunnel Road | 5.8 km | 1.7 km | 0.5 km |
| Ma On Shan Bypass | 6.9 km | 0.9 km | 0.9 km |
| Tai Chung Kiu Road | 5.7 km | 1.0 km | 0.8 km |
| Sha Lek Highway | 5.6 km | 1.5 km | 0.3 km |
| All other roads | 152.8 km | 23.1 km | 10.0 km |

A road has one lane for each 4.2 m of width, rounded to the nearest, four at most. A two-way road has as many each way, two at most. The lane count is worked out from the width, not taken from surveyed markings:

| Lanes | One-way | Two-way |
| --- | ---: | ---: |
| 1 | 32.9 km | |
| 2 | 159.7 km | 60.6 km |
| 3 | 41.5 km | |
| 4 | 20.6 km | 5.1 km |

Tolo Highway has four lanes each way on 7.7 km of its 8.4 km, and three on the rest. Tai Chung Kiu Road has three on 5.5 km of its 5.8 km.

The game works out the edges from the widths (`Scripts/Main.DistrictLanes.cs`):

- Where the width changes, the wider road narrows towards the joint by 1 m for every 10 m. A slip road starts at the edge of the wider road that it leaves, and runs straight on until it reaches its own lanes.
- Where a road becomes wider or narrower, a lane line begins or ends in the gap between two dashes. An extra lane shorter than 18 m gets no line.
- An outer lane is missing beside a ramp that climbs or drops away, and inside a bend too tight for it. The road table keeps at least 3.4 m clear on both sides of every centreline.
- On one-way streets at ground level a set of arrows covers every lane. On 10 streets here and in Tai Po a lane or two go without, because a joint, a bend or a crossing road leaves no room there. Flyovers and tunnels have no arrows.
- Asphalt, lane lines, kerbs, walls, bus stops, direction signs, maps and guided drives follow the same edges. A guided drive starts in the left lane, and the test drives keep to the middle of it. Where that lane moves over, a test drive follows by 1 m in every 10 m.
- The speed badge goes by the lanes as painted: the road whose lane the vehicle is in sets the limit. Where the lanes of two roads overlap, as where Tsing Sha Highway runs into Tai Po Road, a vehicle stays on the road that it came in on until it leaves the lanes of that road, turns away or reaches its end.

Sha Tin's roads keep these widths up to the district boundary. [Tai Po](TAI_PO.md#widths-and-lanes) takes its widths from the same map, so Tolo Highway runs on with four lanes each way. Sai Kung's roads have authored widths.

## Tunnels

| Road | Length of sections | Lined |
| --- | ---: | ---: |
| Tate's Cairn Tunnel | 8.06 km | 7.82 km |
| Tsing Sha Highway | 8.05 km | 7.02 km |
| Shing Mun Tunnel | 5.34 km | 5.29 km |
| Ma On Shan Bypass | 0.39 km | 0.35 km |

Each carriageway counts separately. TD gives no depth. The bake runs each bore from portal to portal and dives under the ground as soon as the grade allows, aiming for 7.2 m from the ground down to the road.

The lining is 5.6 m high and begins where the road is 5.8 m below the ground. In front of it the road runs in an open cut, 148 m long at the south portal of Tate's Cairn Tunnel. Near the mouths the slope can be lower than the lining, and its concrete shows, up to 76 m from a mouth. Where the carriageway of another road runs into a lining from the side, as at the fork at the Sha Tin end of the Tsing Sha Highway, the side wall, its fittings, the outer shell and the portal pier are left out along that stretch. Seven more Tsing Sha Highway sections that TD marks as tunnels (0.77 km in all) have too little cover and are open roads in the game.

TD's elevation value puts Tsing Sha Highway above the roads at Tai Wai. In reality it passes through the hill there, in the Tai Wai Tunnel. The importer (`TUNNELS`) names the stretch between the portals on each carriageway, 0.5 km of a section that is a viaduct on both sides of the hill. The game lines 454 m of the southbound tube and 468 m of the northbound one. The hill is low, so the concrete shows above the slope along about 0.2 km of each tube: within 136 m of the mouths, and at one dip in the middle of the southbound tube. The slip road up to Tai Po Road climbs over the edge of the northbound tube at its north-east mouth. The tubes have two lanes, like the other tunnels.

Where a road goes down through the flat city ground, the road table lists the opening to cut out of that ground (6 openings, one around two islands that stay) and the lines of its retaining walls (11 walls). The faces of that ground are up to 3 km long. An edge that the next face does not share can show as a crack, so the game puts new corners only on the outlines. Where a ramp comes up through the ground, vehicles ride over its edge.

## How heights are fitted

Government centrelines have no heights. TD's elevation value only says which road is above another. The road heights are therefore estimates:

- Each road starts from the terrain. Game height is 80% of the surveyed height above 8 m HKPD, eased down to street level near the flat city.
- The fit keeps junctions level, also where a road of another district joins, shares cuttings and embankments, and aims for grades of 7.7%. Five sections at Hung Mui Kuk and the Lion Rock Tunnel interchange are steeper, because the older roads they meet are. No span in the table exceeds 8.5%.
- Crests and dips are rounded so that a bus has at most 10 cm of air under a wheel. This is measured over 7.3 m, a little more than the 6.85 m between its first and last axle. Carriageways that overlap lie within 3 cm of each other, and those that only share a shoulder within 10 cm.
- Where a ramp leaves a wide road, only the lanes next to the centrelines have to be level. The ramp may climb beside the outer ones, so that it does not lift the road.
- At crossings the fit aims for 6.25 m between road surfaces. The lowest of the 296 crossings in the table has 6.07 m.
- A road over water stays at least 2.4 m above it.
- Road heights run from -7.3 m to 314.0 m in the game.

## Cuttings and retaining walls

The ground stays at least 14 cm below a road out to 5 m beyond its edge. Above that, hills rise in a cutting of up to 1.1 m per metre. Below a road the ground may drop 6 m before an embankment (0.65 m per metre) fills it. Bridge decks and retained city streets raise no embankment.

Where one road runs close above another on a slope, the ground follows the lower road and the upper one is left on a vertical face. The tallest is about 27 m, on Tai Po Road at Sha Tin Heights (near x -250, z -8020). Beside 48 road sections the ground within 5 m of the edge is more than 10 m below the road.

## Terrain

One table, [district-terrain.json](../Data/district-terrain.json), covers Sha Tin, Sai Kung, Tai Po, Hong Kong Island, Tsuen Wan and Tuen Mun. It is a 32 m grid of 1,607 × 1,169 points from x -29,888 to 21,504 and z -25,344 to 12,032, with heights up to 758.5 m. The island survey extends the grid south of Victoria Harbour, and the [Tsuen Wan survey](TSUEN_WAN_DISTRICT.md#terrain-water-and-buildings) and the [Tuen Mun survey](TUEN_MUN.md#terrain-water-and-buildings) 12 km and 9.6 km to the west.

- Heights are interpolated from the contour and spot-height controls. A few spot heights that disagree sharply with their neighbours are dropped. The original Lion Rock grid is used as surveyed where it lies.
- The retained city is flat. The hills near Kowloon are eased down to street level. Along six climbing roads they rise with the road: Tai Po Road, Cheung Pei Shan Road, and four Sai Kung table roads above the city (Clear Water Bay Road beyond Choi Hung, Fei Ngo Shan Road, Shatin Pass Road and Jat's Incline).
- Small knolls cut off from the hills are removed. Retained streets cap the hills beside them.
- The hills run out over the last 900 m before the edge of the survey.
- Cells with no relief are left out and the flat city ground shows there.
- Where the district ground carries on past the flat city, the game leaves out the wall that closed the old map. 271 of the retained buildings now stand on the slope; five beside Lung Kui Road stand at street level, where that road cuts the foot of the hill.

## Water and coast

[district-landscape.json](../Data/district-landscape.json) holds the water, coast, 84 country park parts and 9 footbridges (the footbridges are in the Tseung Kwan O area).

There are 21 water bodies in 1,736 simple pieces. The sea, bays, Shing Mun River Channel and the rivers of Tai Po New Town are one body at 0.025 m. The sea west of the older city is another at -2 m, the level of Victoria Harbour in the game. The table lists the 19 reservoirs and their levels in the game.

| CEDD polygon | Level in the game |
| --- | ---: |
| 1100143493 | 147.32 m |
| 1101480801 | 43.2 m |
| 1103515611 | 67.2 m |
| 1103515610 | 45.34 m |
| 1103515607 | 153.19 m |
| 1106587835 (Plover Cove) | 6.4 m |
| 1106587836 | 73.78 m |
| 1105977639 | 1.17 m |
| 1108150963 | 75.42 m |
| 1104519715 | 131.03 m |
| 1104519716 | 83.20 m |
| 1104519720 | 59.20 m |
| 1104519707 | 116.80 m |
| 1104519712 | 24.11 m |
| 1104519709 | 117.06 m |
| 1104519711 | 43.45 m |
| 1104454153 (Tai Lam Chung) | 43.2 m |
| 1105977642 (Ho Pui) | 124.89 m |
| 1104401630 (above Discovery Bay) | 26.58 m |

Levels are taken from the game terrain, not from water records. Because the hills near Kowloon are eased, 1103515610 sits about 60 m lower than its surveyed ground would put it, and two other small reservoirs in the extract (1103515608 and 1103515609) are left out. Where a road passes below a reservoir's level, or the sea shares a terrain cell with it, the reservoir ends in a dam along the terrain cells. Islands under 400 m² are omitted.

The coast has 223 lines with 38,675 edges, 738 km in all, simplified to about 2 m. Lines along the edge of the survey are removed.

## Buildings, parks and trees

Footprints and base and top heights are surveyed. Trimming them around roads and water gives 8,250 parts from 8,216 of the 8,239 records; 463 parts sit on a supporting part and 22 on the retained Tai Wai Depot and Riverpark podiums. Building fronts are generated, not photographed. Roofs and windows are stylised.

Parks, playgrounds, courts and tracks follow CEDD outlines. Paths and planting inside them are authored. Country park boundaries are surveyed.

All tree positions are authored: along streets, in parks, on built-up banks and on the foothills outside the country parks. Trees are kept off carriageways, buildings and water. The game grows the country park woodland itself. Bridge piers are placed every 34 m under decks, clear of other roads. Some stand in the river.

## In the game

The selector loads the street network and map outline. The first drive loads the terrain and scenery. The world streamer brings road collision in around the bus, and building groups, planting, lights and pavement details around the camera.

Switching from a stopped service to a guided circuit starts a fresh trip. The GPS draws nearby parts of the route and shoreline.

The [façade shader](../Assets/Materials/sha_tin_facade.gdshader) draws windows, shopfronts and roof bands on a single wall face. The [street shader](../Assets/Materials/sha_tin_road.gdshader) draws lane markings on the road, leaving gaps at junctions.

## Known limits

- Road heights, tunnel depths and bridge structure are estimates or authored.
- Widths are one per section, and the lanes follow from them. Bays, hard shoulders and lanes that begin or end in the middle of a section are not drawn.
- The terrain has cuttings, embankments and vertical faces up to about 27 m beside some roads.
- Hills near flat Kowloon and at the edge of the survey are lower than in reality. Reservoir 1100143493 keeps its level beside them, so the slope below it drops 58 m within one 32 m cell (near x -3104, z -9632).
- Reservoir levels are approximate and some end in dams.
- Many private roads, driveways, signs and traffic rules are missing or not enforced.

## Rebuild

Use the Python environment from [the geodata requirements](../Tools/requirements-geodata.txt). The nine importers work offline. Run them in this order, because Sai Kung joins the finished Sha Tin roads, Tai Po joins both, the island connects to Sai Kung, Kowloon uses the island crossing profiles, Tsuen Wan joins Sha Tin, Tai Po and Kowloon, Tuen Mun joins Tsuen Wan, and the terrain is graded to all of these roads. If the Lion Rock or Sun Tin Wai roads changed, first run the game with `--headless -- --sha-tin-profiles-bake`; `--sha-tin-check` fails while that table is stale.

```sh
python Tools/import_sha_tin_district.py
python Tools/import_sai_kung.py
python Tools/import_tai_po.py
python Tools/import_hong_kong_island.py
python Tools/import_kowloon_districts.py
python Tools/import_tsuen_wan.py
python Tools/import_tuen_mun.py
python Tools/import_district_terrain.py
python Tools/import_sun_tin_wai.py
```

Add `--check` to any of them to compare with the committed files without writing. `python Tools/import_sun_tin_wai.py --td-dir /path/to/archives` also replays its TD records.

`Tools/fetch_district_survey.py --td-dir /path/to/archives` downloads the extracts again, `Tools/fetch_tai_po_survey.py` the deck heights and rivers of Tai Po, and `Tools/measure_road_widths.py` then measures the widths of both districts. All three need a network. New extracts have new hashes, so review them and update the pinned values in `Tools/district_ground.py` before baking.

## Checks

```sh
python Tools/test_districts.py
```

This takes a few minutes and needs no network or game. It rebuilds all 19 tables in a temporary folder and compares them byte for byte. It also checks circuits, joins, grades, crests and dips, level lanes, headroom, widths against the map, roads against the ground, tunnel cover, the terrain grid, water pieces, coast lines and scenery clearances.

The in-engine checks use Godot 4.6.2 .NET. Pass these arguments after `--`.

| User argument | What it checks |
| --- | --- |
| `--sha-tin-district-check` | The Wai's 42 m upper podium, the counts above, all 49 retained joins, grades, 675,434 lane and body samples, no gap beside the paving of a cut road, no wall between the edge lines, direction signs clear of every road, outer lanes that run on across every joint, 296 crossings (4.6 m of headroom required, 5.57 m measured), cab names and speed postings, the lined tunnel spans of both districts, retaining walls, wheels at each launch, five circuits and 16 one-way runs |
| `--sha-tin-district-drives --circuit=F9` | One circuit with its return. Use F5 to F9 for the circuits, or `bypass`, `tates-cairn`, `tsing-sha` (with the Tai Wai Tunnel), `shing-mun`, `tolo` (the outermost lanes of Tolo Highway) or `forks` for the one-way runs |
| `--sha-tin-check` | Terrain, water levels and beds, retained buildings on the slopes, the opened city edge, both Lion Rock directions, station headroom and the Sun Tin Wai loop |
| `--route-data-check` | The speed limit in every lane, also 80 cm to either side of its middle (2,754,624 places), lane lines that change only between two dashes, lane arrows, road directions and the bus routes, without the binary assets |
| `--map-guides-check` | All 36 starts, 61 guided drives and six services, map switching, restart and resume |
| `--route-check` | Switch from a running service to F9 after a missed stop, verify a fresh trip and drive KMB 281 to its terminus; `--route=all` drives every service |
| `--loading-check` | Cold launch, repeated input and a warm service switch |
| `--map-buffer-check` and `--gps-check` | Native map cache, rendering budget, resizing and labels |
| `--sha-tin-district-review` | Captures in `evidence/sha-tin-district/` |

Run `./run.command --windowed --resolution 1440x900 -- --sha-tin-district-review` on a display that fits the window. Compare the 36-place layout with the [picker mockup](tuen-mun-picker/picker.html). The [original 12-place mockup](sha-tin-picker/picker.html) and [screenshot](sha-tin-picker/picker.png) show the earlier layout.
