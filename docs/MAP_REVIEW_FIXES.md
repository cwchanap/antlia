# Map corrections after the 11 December 2026 review

The reviewed base is `1bdb3dfd`. At that revision the expansion had 8,527 road sections and 693.20 km of horizontal centrelines. That includes 7,852 base sections, 636 sections in 22 Kowloon areas and 39 Sha Tin additions. Parallel carriageways count separately. The detailed Nathan Road map contributes another 437 side-road sections. That edition loaded 43,242 government-derived building parts. The subsequent [Sun Tin Wai extension](SHA_TIN_COUNTRYSIDE.md#tai-wai-station-to-sun-tin-wai) adds a thirtieth free drive, 34 road sections and 299 building parts.

## Free-drive directions

The 29 free-drive shortcuts now use the travel order from the Transport Department’s native centreline survey. The KMZ used for modelling serializes the surveyed one-way lines in the opposite order. The game keeps the model coordinates, fits, land masks and original package hashes. It resolves the signed section lists before placing the bus, route arrows, signs and guide pins.

**T** still starts in Hung Hom. It crosses to Hong Kong Island using the tube containing `-ID_06075`. The return uses `-ID_010882`. **=** still starts on Lung Cheung Road. It uses `-TD_107937` to Tai Wai and `-TD_107936` back to Kowloon. At Hung Mui Kuk Road the climb eases in over 12 m beyond the level intersection to keep the rear of the bus grounded.

The [shortcut table](../README.md#play) lists the new endpoints. The coastal drives connect from Sham Tseng through Tsuen Wan and Kwai Chung to Mei Foo. The eastern drives connect from Diamond Hill through Wong Tai Sin and Kowloon City to Hung Hom. **6** returns from Ngau Tau Kok via Hoi Yuen Road. **0** begins on Lai Yip Street. The Central and Sham Shui Po itineraries also bypass restricted turns.

The [compressed survey](../Data/drive-direction-survey.json.gz) contains 1,887 native centreline records, the CSDI query URLs, timestamps, response hashes, the TURN archive digest and 744 turn records whose members are in the survey. The importer compares 101 positions per section in both orders. It requires a unique match within 40 cm, except for the changed Jordan Valley alignment `TD_284885`, which has a 3.1 m bound. It checks 1,353 one-way and 534 two-way sections against source identifiers and direction codes. This is a snapshot for a bus simulator. It cannot establish current traffic rules.

[The compiler](../Tools/import_drive_directions.py) checks the paths against restrictions for franchised buses, treating applicable time-limited bans as active. It rejects unknown or mixed travel directions, open joins and prohibited turns on playable drives. Local road coverage can stop at a restricted junction. Splitting the 161 coverage paths there gives 219 arms. Together with 26 harbour drives, the Kwun Tong return and two Sha Tin paths, the [runtime file](../Data/drive-directions.json) contains 248 paths for 190 source sequences. The compiler also checks the Stonecutters and Kwun Tong approach joins.

The runtime file also gives the legal direction of each of the 8,527 sections in the three older road packages and of the 437 side streets around Nathan Road: `1` along its stored points, `-1` against them, `0` both ways. The compiler reads it from the travel direction in the retained TD extracts. Their one-way lines run against the traffic, which it verifies on the surveyed one-way sections above. Yip Shing Street (`TD_60060`) became one-way on 9 November 2026, after the extract, and is entered by hand. The later packages carry the direction of their own sections. Together they cover all 16,878 sections, 12,033 of them one-way. The [lane arrows, traffic lights and maps](ROAD_POLISH.md#one-way-streets) read the same directions as the guided drives.

The bus services do not use these drives: the route importer follows the survey's legal travel directions itself. See [bus routes](ROUTES.md#route-data).

Run these commands from the project root with the project’s Python geodata dependencies. Omit `--check` on the first command to regenerate the runtime file from the saved survey.

```sh
python3 Tools/import_drive_directions.py --check
python3 Tools/test_drive_directions.py
```

## West Kowloon

**L** starts on Yen Chow Street in Sham Shui Po. The 6.545 km drive passes through Tai Kok Tsui and the waterfront before finishing on the Austin Road West ramp. It reverses the October itinerary's endpoints. Using the original direction would take the bus against the signed carriageway on several sections, including the ramp.

The approach uses Yee Kuk Street and Kweilin Street to avoid restricted turn 411. L and N now follow the same direction on Lai Chi Kok Road sections `TD_272324` and `TD_107090`. [The signed path](../Data/west-drive-route.json) replaces slot 6 after loading the original runtime and the Kowloon road elevations. The preserved base data still describes the October itinerary.

Direction and turn data © HKSAR Government / Transport Department, [Road Network (2nd Generation)](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2) and [CSDI native centreline layer](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10). The [saved EPSG 2326 survey](../Data/west-drive-road-directions.json) includes the query, retrieval time, response and checksums. [CSDI conditions](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) · [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions)

The separate L and N source check uses a 5 cm tolerance except for three Museum Drive curves with small differences between releases, where it uses 40 cm. The west-drive check also verifies the compiled direction file. The optional archive check compares the L itinerary against 11,038 turn records.

The Austin ramp and through drive share their eastbound approach. The northbound Lin Cheung turn also starts from this ramp. The eastern approach stops before turn restriction 141617. The game drives each approach with the standard steering controller. The warning about the missing surface crossing only applies near the eastern end of `TD_105591` while facing east on the surface.

Run the first command offline with the project's geodata dependencies. The second also checks the reviewed [TURN.kmz](https://static.data.gov.hk/td/road-network-v2/TURN.kmz) and its SHA-256 digest. Remove `--check` from the second command to rebuild the route.

```sh
python3 Tools/import_west_drive.py --check
python3 Tools/import_west_drive.py --check --turn-archive /path/to/TURN.kmz
```

## Gloucester Road

The descending ramp `ID_024648` overlapped the bus in the left lane of `ID_015818`. An authored lateral taper moves the deck, soffit, sides, paint and matching path points up to 0.85 m away from the lower road before the game builds collision. Both ends and the nominal road width are preserved. A painted line on the lower road marks the merge.

The straight driving tests use the stock bus from the original review positions. All three Gloucester positions must travel at least 33 m in 378 physics frames. The three Kai Tak Bridge Road positions must travel at least 54 m in 480 frames. A collision or loss of pavement support fails the test.

The clearance scan groups interior road samples by map tile so they can share loaded buildings. It checks the centre and lane offsets on ordinary sections, the signed lanes on modeled decks and the centre of the one-lane fork. The bus follows a 10.55 m chord across joined sections. At a dip, its rigid body spans the front and rear supports. The initial screen extends from the underside of the stock body to 4.65 m. Each hit gets a second check with the stock body alone.

At Austin Road West, the inside corner of the trench and its adjoining floor seams move 1.8 m along the eastern arm. At Hammer Hill and Lung Cheung Road the low ramp edges meet the adjacent pavement before climbing clear of the bus. The matching deck, fascia, paint, road points and collision geometry follow the same adjustment. The original ground footprint stays in the terrain atlas.

At Fung Mo Street the 3 m single-lane ramp `TD_103954` moves up to 0.75 m outward so the turning bus roof clears the adjacent `TD_103731` deck. The taper preserves both endpoints. On **P**, the moving test sets up for the tight turn at Chi Kiang Street in the outer lane of the one-way approach. Both changes use the standard bus body and collision rules.

On route 1 the bus crossed a gap at the Fung Mo Street fork. The west edge of `TD_102579` moves out 0.85 m. On route 211 both legs use the Ma Chai Hang roundabout. Six short deck sections there gain 1.15 m on each side within 19 m of the centre, tapering to zero by 34 m. The sides, soffit and collision surface follow the new edges together. Lane markings and centrelines stay in place. The government road check samples six additional wheel positions across the two sites.

The clearance log counts headroom margins, low pavement contacts and obstructions separately. The test checks the original pose even at turns and merges. A pavement contact must come from a known floor or its matching side and clear within 12 cm. A wall or ramp intrusion fails. The moving checks cover the northbound Lin Cheung turn, K51, all three lateral positions at Hammer Hill, the Lung Cheung split, the Sham Mong ramp and the Fung Mo approach.

The scan covers retained harbour roads. Sha Tin has its own road and chassis tests. Sampled poses cannot prove continuous clearance on every possible driving line.

## Route guides

The corner GPS follows the bus and rotates with its heading. The amber arrow shows the bus, the compass points north and the header names the current street. Up to two cross streets are labelled when there is room. The larger map numbers the stops. On both maps, a short line connects a close stop marker to its bay so the bus arrow stays visible.

The local map legend names each dashed path. At Beacon Hill this identifies the local carriageway or lookout detour. On the Stonecutters Island drive it distinguishes Lai Po Road from the shipyards. Both GPS views show the [Nam Cheong Street and Tai Po Road bridges](SHAM_SHUI_PO_DISTRICT.md#so-uk-and-tai-po-crossings) with a light deck over the lower roads.

**M** pauses driving and opens the north-up street map at the bus. Drag or press the arrows to move the map, zoom with the wheel or **+ / −**, and press **Home** or click **Recenter** to return to the bus. **Enter** switches between this view and the itinerary on a scheduled or guided drive. **Shift+M** opens the optional regional overview with the list of shortcuts. **M** or **Esc** closes the map and restores the pause state.

On the full itinerary, endpoints within 12 cm in the world share a pin. **J** closes at its start. **I** ends 56.24 m from its start, so two numbered pins with leaders identify the separate positions even at low zoom. The service map pairs numbered markers with a stop list. A short line moves a covered number clear of the bus.

## Wayfinding

The Lion Rock Tunnel portals carry bilingual names and lane arrows. The approach boards indicate Tai Wai northbound and Kowloon southbound. The Che Kung Miu Road roundabout has an island marker and five nearby residential blocks. These are authored landmarks outside the surveyed building inventory. An advance sign and a board inside the Austin underpass point left to Lin Cheung Road north and straight ahead to Austin Road West. Another board identifies Nam Cheong Street before the crest.

In free drive, nearby messages explain three [limits on through travel](KOWLOON_AREA.md). The direct eastbound Austin crossing from Nga Cheung Road and the westbound K50 exit are incomplete. The Shatin Pass through-road has a 5.5-tonne exit restriction. These messages describe the playable map.

## Focused checks

Run with Godot 4.6.2 .NET after building and importing the project. Pass each flag after the Godot argument separator, for example `./run.command --headless -- --map-guides-check`.

| Flag | Coverage |
| --- | --- |
| `--west-drive-check` | L drive, lane and body probes |
| `--northwest-drive-routes-check` | N, B, U and O launches, traces and drives |
| `--harbour-clearance-check` | Gloucester and Kai Tak approaches, retained-road scan and eight moving junction and ramp checks |
| `--navigation-review` | Native screenshots of the drive picker, GPS, guided drives and a bus route stop approach with the 3D scene in `evidence/navigation/` |
| `--gps-check` | Native HUD pixel checks on a plain background. Covers the one-way arrows and five bridge crossings on both maps, guided route legends, a bus route stop at 27 m, 22 m and the stop itself, and the itinerary before and after abandoning service. Saves images in `evidence/navigation/gps/`. |
| `--map-guides-check` | All 20 route-free starts, all 43 guided shortcuts and every bus route, launch position and heading, GPS controls, itinerary, overview, pause and resume, marker spacing and the Austin warning |
| `--route-check` | Bus route data, stops, menu flow and driving ([routes](ROUTES.md)) |
| `--sha-tin-check` | Terrain, building supports, landmark clearance, both tunnel drives and chassis |
| `--kwun-tong-check` | Outward and return paths and switching to the tunnel guide |
| `--map-check` | Six grade-separated crossings, carriageway, coastline and roof checks |
| `--harbour-data-check` | Preserved runtime against the original 28 shared data fields |
| `--map-buffer-check` | Native renderer map geometry and 2× resizing. Omit `--headless`. |

Local test logs and rendered views for the direction changes are in `evidence/map-directions-1bdb3dfd/`.

## Verification on 11 December 2026

The clean Godot 4.6.2 .NET self-test passed 75 physical road drives, all 22 Kowloon areas and the three scheduled services. The clearance scan reported 499,327 poses, 10 margin-only detections, 38 low pavement contacts and zero obstructions. Separate tests checked every map shortcut, all 25,994 guide vertices and 72 native terrain-edge samples.

The historical diagnostic set includes deliberate wrong-way runs. It improved from 16 to 22 passes out of 24. The centre and right offsets of the old southbound Lin Cheung movement still touch a wall. That movement runs against the surveyed direction and is absent from the current guides. The northbound turn from the western ramp passed without a fitted steering line.

The government’s current centreline download has a different checksum from the original modelling archive. The northwest comparison used the retained features and December turn records. The original archive checksums remain in place.
