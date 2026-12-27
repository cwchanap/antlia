# Wong Tai Sin countryside to Sha Tin

The [Sha Tin District expansion](SHA_TIN_DISTRICT.md) continues from Tai Wai along both banks of the Shing Mun River to Science Park and Wu Kai Sha. Press **Shift+9** or **F9** on the Free drive screen or while stopped with the map closed to start the complete district circuit.

**Lion Rock Tunnel drive.** The [native direction check](MAP_REVIEW_FIXES.md#free-drive-directions) assigns the outward drive to `-TD_107937` and the return to `-TD_107936`. The approach boards, entry arrows, spawn and route guide use that same order. At Hung Mui Kuk Road the road profile eases into the climb over the first 12 m past the level apron. The 8.5% maximum grade and the deck and tunnel clearance checks still apply.

**Shared ground and water.** The terrain surface, the water (river channel and reservoirs) and the country parks now come from one table for all three districts, described in [Sha Tin District](SHA_TIN_DISTRICT.md#terrain). The original Lion Rock survey grid is still an input to it. The baked ground differs from that grid where it is eased towards the city or cut for roads. The hiking trails and the Lion Rock roads stay in their own files.

The countryside layer covers the ridge from the Wong Tai Sin foothills across Lion Rock and Tate’s Cairn to the Sha Tin valley. The playable bus connection follows Lung Cheung Road, both Lion Rock Tunnel bores and the Che Kung Miu Road roundabout in Tai Wai. Press **=** on the Free drive screen or while stopped with the map closed. Press **M** then **Enter** to see the outward and return paths.

Bilingual advance boards and portal signs mark both approaches to Lion Rock Tunnel. A bilingual island marker identifies the Tai Wai roundabout. The surrounding buildings now use Lands Department footprints. [Road signs and limits](MAP_REVIEW_FIXES.md#wayfinding)

## Tai Wai Station to Sun Tin Wai

Press **comma** (`,`) on the Free drive screen or while stopped with the map closed. The drive starts on Che Kung Miu Road just off the Tai Wai roundabout. Take the station turn off Che Kung Miu Road and follow the platform lane beneath The Wai. Continue past Che Kung Temple, turn towards Chun Shek Estate and climb Sha Tin Tau Road to Sun Tin Wai Bus Terminus. The return descends to Che Kung Miu Road and rejoins the Tai Wai roundabout. **M** opens the nearby street map. Press **Enter** there for both directions or **Shift+M** for the regional overview. This is a free drive.

The [road extract](../Data/sun-tin-wai-road-source.geojson) contains 34 ground-level sections of the [Transport Department road network](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2), © HKSAR Government. The surveyed centrelines total 3.499 km. Following the two-way streets in both directions brings the new portion to 3.855 km over 39 traversals. Five existing roundabout sections complete a 3.98 km loop in the game. Horizontal totals in the README use the game's local projection.

The WGS84 lines are stored in [CSDI native order](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10) after comparing 101 points per section in each direction. The station exit continues east to avoid the prohibited direct turn from `TD_164490` to `TD_59920`. On the return, take the 32 m roundabout arc `TD_58561` to repeat the drive. The southern exit leads towards Lion Rock Tunnel and prohibits a U-turn from `TD_59507` to `TD_58562`. The entrances on `TD_164496` and `TD_164234` have franchised-bus exceptions. The reviewed speed archive has no special posting on the 34 sections, so the cab shows the default 50 km/h. The [KMB 87B inbound stop sequence](https://data.etabus.gov.hk/v1/transport/kmb/route-stop/87B/inbound/1) at stops 25–28 informed the corridor choice. The playable loop is fictional.

The [building extract](../Data/sun-tin-wai-building-source.geojson) contains 297 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0), © HKSAR Government. Fitting the buildings around streets and water and separating the interchange podium produces 306 parts from 295 records. Footprints and base-to-roof measurements guide the scenery. The importer seats 30 upper parts on podiums where the height datums match and more than 99% of the upper footprint overlaps the supporting part. The game supplies the road widths, fitted grades, platforms, podium clearance, signs, temple roofs and façade treatments. The importer places 647 trees clear of buildings, water and the carriageways. The extracts include retrieval times, URLs and checksums for the 13 December 2026 Pacific time snapshot. [CSDI conditions](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) · [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions)

### Driving the hill

At Chun Shek the two carriageways narrow along their inner edges. The road surface, edge paint and retaining wall follow the same divider. At the upper fork the through sections share one mesh edge across the entrance to the terminus.

The hill profile eases into the climb over 36 m beyond the level junctions. The two ends of a long bus can be on different slopes at the same time. On raised roads, hill roads and tunnels the controller measures the road 4.5 m ahead of and behind the bus centre to set its pitch. Where an end is off the road, it takes the ground there, as at the foot of a ramp, and otherwise carries on the slope between the other end and the middle. On city streets and hillsides both ends take the ground. Only on other surfaces does it use the contact normal. The bus still collides with the same road, building and scenery geometry.

## Government sources and game geometry

- The original grid holds 38,704 elevations interpolated from Lands Department iB1000 contours and spot heights, served by CEDD, on a 32 m grid, plus 7,788 along the northern ridge. The shared terrain keeps these samples as an input and uses 80% of relief above 8 m HKPD. [Contours](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/393) · [Ground spot heights](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/382) · [Terrain archive](../Data/sha-tin-terrain-survey.json.gz)
- The route adds 39 Transport Department sections and reuses three Lung Cheung Road sections. The signed round trip covers 8.08 km in the source data. The importer checks every sampled point of the retained alignment. Centreline alignments, directions and turns come from the TD archive. Widths, grades, bridge clearance and tunnel geometry are fitted to the game’s bus and retained city levels. [Road network and turn data](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2) · [KMB route 80 traffic notice](https://www.td.gov.hk/en/traffic_notices/index_id_87990.html) · [Source road extract](../Data/sha-tin-road-source.geojson)
- The speed badge follows the bus’s position in scheduled service and in every free drive. The game checks 555 TD speed-limit records against the modeled roads, including the 437 original side-road sections around Nathan Road. The records include 30 km/h on sections of Ki Lung Street and Bute Street, 70 km/h in both Lion Rock Tunnel bores and a section of Salisbury Road, and 80 km/h on parts of Lion Rock Tunnel Road. Roads without a different posting use the statutory 50 km/h default. The badge clears if the position is off a covered road, if overlapping roads cannot be distinguished, or if a limit remains unverified. About 47 m south of the Kowloon-bound tunnel exit remain unverified because an April works notice describes 70 km/h extending beyond the November archive’s recorded limit. [TD speed-limit archive](https://static.data.gov.hk/td/road-network-v2/SPEED_LIMIT.kmz) · [TD works notice](https://www.td.gov.hk/en/traffic_notices/index_id_86237.html) · [Compiled speed limits](../Data/sha-tin-speed-limits.json)
- The six AFCD hiking trails follow the terrain. Country parks, the Shing Mun River channel and the reservoirs moved to [district-landscape.json](../Data/district-landscape.json), with their sources in [Sha Tin District](SHA_TIN_DISTRICT.md#water-and-coast). Tree placement is authored. [AFCD hiking trails](https://portal.csdi.gov.hk/csdi-webpage/dataset/afcd_rcd_1665568199103_4360)
- Of the two western reservoirs shown before, 1103515611 stays at 67.2 m. 1103515610 now sits at 45.34 m, not 105.6 m, because the hills near Kowloon are eased down.

At Tate’s Cairn, retained Lands Department building parts, including the Observatory’s weather station and the police post, stand on foundations fitted to the ground. The hills now begin at the last streets of Kowloon, and 254 retained parts are seated on them in this way.

The vehicle route uses Lion Rock Tunnel. The Shatin Pass southwest exit retains the 5.5-tonne restriction recorded by TD. [District boundary dataset](https://portal.csdi.gov.hk/csdi-webpage/dataset/had_rcd_1634523272907_75218) · [Transport Department restrictions](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2)

## Rebuild and verify

Use the repository geodata environment for the Python checks. The optional TD archives replay the original road and turn records as well as the bundled extract.

```sh
python Tools/import_sha_tin_countryside.py --check
python Tools/import_sha_tin_landscape.py --check
python Tools/import_sha_tin_roads.py --check
python Tools/import_sha_tin_roads.py /path/to/CENTERLINE.kmz --turn-archive /path/to/TURN.kmz --check
python Tools/import_sha_tin_speed_limits.py --check
python Tools/import_district_terrain.py --check
python Tools/import_sha_tin_speed_limits.py /path/to/SPEED_LIMIT.kmz --centerline /path/to/CENTERLINE.kmz --check
python Tools/import_sun_tin_wai.py --check
python Tools/import_sun_tin_wai.py --td-dir /path/to/td-archives --check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --sun-tin-wai-check
./run.command -- --sun-tin-wai-review
./run.command --headless --disable-render-loop --fixed-fps 60 -- --sha-tin-check
./run.command -- --sha-tin-review
```

The Sun Tin Wai importer rebuilds [the runtime layout](../Data/sun-tin-wai.json) from the two offline extracts when run without `--check`. The optional directory holds the reviewed `TURN`, `PERMIT`, `PROHIBITION`, `VEHICLE_RESTRICTION` and `SPEED_LIMIT` KMZ files. The focused game check exercises the shortcut, map, eight cab readings, 41 interchange headroom probes and 33 full-body clearance probes. The test bus continues through the roundabout into the first section of the next lap. The native review writes images to `evidence/sun-tin-wai/`.

The focused check also compares the generated carriageway footprints and the shared fork edge. It drives the loop at the normal 60 Hz physics step. Each tick requires ground contact and road beneath all six wheel positions. The test measures from the local ground plane at each wheel to the road collider. It rejects gaps or penetration above 5 cm, vertical steps above 3 cm and pitch changes above 0.25° per tick. These are game tolerances for the rigid chassis. The `ANTILA_SUN_TIN_WAI_RIDE_OK` log entry reports the measured maxima.

The wider Sha Tin check includes the Sun Tin Wai loop, drives both signed tunnel routes at the normal left-lane offset and probes pavement, headroom, speed-limit changes, building roofs and foundations. It also checks the river cross-section, reservoir elevations and collision beds, the map and the route shortcut.

The native review writes views of the Wong Tai Sin ridge, Tate’s Cairn landmarks, Sha Tin valley and the south portal under `evidence/sha-tin-countryside-2026-12-02/`.
