# Wong Tai Sin countryside to Sha Tin

**Current free drive.** The [native direction check](MAP_REVIEW_FIXES.md#free-drive-directions) assigns the outward drive to `-TD_107937` and the return to `-TD_107936`. The approach boards, entry arrows, spawn and route guide use that same order. At Hung Mui Kuk Road the road profile eases into the climb over the first 12 m past the level apron. The 8.5% maximum grade and the deck and tunnel clearance checks still apply.

The countryside layer covers the ridge from the Wong Tai Sin foothills across Lion Rock and Tate’s Cairn to the Sha Tin valley. The playable bus connection follows Lung Cheung Road, both Lion Rock Tunnel bores and the Che Kung Miu Road roundabout in Tai Wai. Press **=** from route select or while stopped with the map closed. **M** shows the outward and return paths.

Bilingual advance boards and portal signs mark both approaches to Lion Rock Tunnel. Five authored residential blocks and a bilingual island marker identify the Tai Wai roundabout. These visual landmarks are excluded from the Lands Department building count. [Road signs and limits](MAP_REVIEW_FIXES.md#wayfinding)

## Government sources and game geometry

- The Lands Department iB1000 contours and ground spot heights, served by CEDD, supply 38,704 interpolated elevations on a 32 m grid. Another 7,788 elevations extend the visible northern ridge by 1,056 m beyond the playable terrain. The project stores the selected survey records and source receipts in the offline terrain archive. The game uses 80% of survey relief above 8 m HKPD, with authored transitions at the edge of the city, around road portals and at the far edge of the backdrop. [Contours](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/393) · [Ground spot heights](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/382) · [Terrain archive](../Data/sha-tin-terrain-survey.json.gz)
- The route adds 39 Transport Department sections and reuses three Lung Cheung Road sections. The signed round trip covers 8.08 km in the source data. The importer checks every sampled point of the retained alignment. Centreline alignments, directions and turns come from the TD archive. Widths, grades, bridge clearance and tunnel geometry are fitted to the game’s bus and retained city levels. [Road network and turn data](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2) · [KMB route 80 traffic notice](https://www.td.gov.hk/en/traffic_notices/index_id_87990.html) · [Source road extract](../Data/sha-tin-road-source.geojson)
- The speed badge follows the bus’s position in scheduled service and in every free drive. The game checks 555 TD speed-limit records against the modeled roads, including the 437 original side-road sections around Nathan Road. The records include 30 km/h on sections of Ki Lung Street and Bute Street, 70 km/h in both Lion Rock Tunnel bores and a section of Salisbury Road, and 80 km/h on parts of Lion Rock Tunnel Road. Roads without a different posting use the statutory 50 km/h default. The badge clears if the position is off a covered road, if overlapping roads cannot be distinguished, or if a limit remains unverified. About 47 m south of the Kowloon-bound tunnel exit remain unverified because an April works notice describes 70 km/h extending beyond the November archive’s recorded limit. [TD speed-limit archive](https://static.data.gov.hk/td/road-network-v2/SPEED_LIMIT.kmz) · [TD works notice](https://www.td.gov.hk/en/traffic_notices/index_id_86237.html) · [Compiled speed limits](../Data/sha-tin-speed-limits.json)
- The landscape includes the gazetted Lion Rock, Ma On Shan, Kam Shan and Shing Mun country park polygons, six AFCD hiking trails, and the surveyed Shing Mun River channel. The hiking ribbons follow the terrain. Tree placement is authored within park boundaries and clear of roads and trails. [Country park polygons](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/517) · [AFCD hiking trails](https://portal.csdi.gov.hk/csdi-webpage/dataset/afcd_rcd_1665568199103_4360) · [Hydrography](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer/408)
- Two surveyed reservoir polygons add 0.214 km² of water to the western hills. The Lands Department elevation samples inside their shores give water levels of 92 and 140 mPD, corresponding to 67.2 and 105.6 m in the game. The banks follow the recorded outlines, tree canopies clear the water, and the collision beds use an authored depth. [Hydrography records 1103515611 and 1103515610](../Data/sha-tin-landscape.json)

At Tate’s Cairn, 22 retained Lands Department building parts, including the Observatory’s weather station and the police post, stand on foundations fitted to the ridge. The vehicle route uses Lion Rock Tunnel. The Shatin Pass southwest exit retains the 5.5-tonne restriction recorded by TD. [District boundary dataset](https://portal.csdi.gov.hk/csdi-webpage/dataset/had_rcd_1634523272907_75218) · [Transport Department restrictions](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2)

## Rebuild and verify

Use the repository geodata environment for the Python checks. The optional TD archives replay the original road and turn records as well as the bundled extract.

```sh
python Tools/import_sha_tin_countryside.py --check
python Tools/import_sha_tin_landscape.py --check
python Tools/import_sha_tin_roads.py --check
python Tools/import_sha_tin_roads.py /path/to/CENTERLINE.kmz --turn-archive /path/to/TURN.kmz --check
python Tools/import_sha_tin_speed_limits.py --check
python Tools/import_sha_tin_speed_limits.py /path/to/SPEED_LIMIT.kmz --centerline /path/to/CENTERLINE.kmz --check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --sha-tin-check
./run.command -- --sha-tin-review
```

The focused Godot check drives both signed routes at the normal left-lane offset and probes pavement, headroom, speed-limit changes, building roofs and foundations. It also checks the river cross-section, reservoir elevations and collision beds, the map and the route shortcut. The native review writes views of the Wong Tai Sin ridge, Tate’s Cairn landmarks, Sha Tin valley and the south portal under `evidence/sha-tin-countryside-2026-12-02/`.
