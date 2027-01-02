# Tsuen Wan District

On the Free drive screen, press **Alt+Shift+7** to **Alt+Shift+0** for a guided drive. On a Mac, Alt is the Option key. **M** opens the local GPS, **Enter** shows the itinerary and **Shift+M** opens the regional map. Close the map and stop the bus before changing drives.

| Key | Start | Turnaround | Along the way | Round trip |
| --- | --- | --- | --- | ---: |
| Alt+Shift+7 | Route Twisk, above Tsuen Wan | Shek Kong, at Lam Kam Road | Over the shoulder of Tai Mo Shan, back through Tsuen Kam Interchange | 23.44 km |
| Alt+Shift+8 | Tai Lam Tunnel, at Ting Kau | Pat Heung | Both tubes of the tunnel, then Tuen Mun Road and Tsuen Wan Road to Tai Chung Road and back | 20.96 km |
| Alt+Shift+9 | Tsing Lung Tau | Tai Chung Road in Tsuen Wan, by Siu Lam and Tuen Mun Road | Home along the coast: Hoi On Road, Ting Kau and Sham Tseng | 22.81 km |
| Alt+Shift+0 | Sunny Bay | Sham Tseng | Magic Road, then the Kap Shui Mun, Tsing Ma and Ting Kau bridges, both ways | 28.25 km |

Distances follow the horizontal road centrelines. Lane offset and steering affect the odometer.

To explore without a guide, choose a Tsuen Wan District place on the Free drive screen and press **Enter**. The free drive menu follows the [picker mockup](tsuen-wan-district-picker/picker.html) ([screenshot](tsuen-wan-district-picker/picker.png)) and the regional map the [overview mockup](tsuen-wan-district-picker/overview.html) ([screenshot](tsuen-wan-district-picker/overview.png)). Both screens have since gained [Tuen Mun District](TUEN_MUN.md), which keeps the mockups of the current layout.

## Driving in

- From Kowloon and Kwai Chung, take Tsuen Wan Road, Castle Peak Road or Kwai Chung Road into the town, or Cheung Pei Shan Road along the foot of the hills.
- From Sha Tin, take the Shing Mun Tunnels to Cheung Pei Shan Road. From Tai Po, take Lam Kam Road to the top of Lam Tsuen and turn onto Route Twisk.

## Coverage

The network covers Tsuen Wan town with its flyovers and underpasses, Lo Wai and Shing Mun Road, Route Twisk, the coast by Ting Kau, Sham Tseng and Tsing Lung Tau, Tuen Mun Road, the Tai Lam Tunnel, Ma Wan, and north-east Lantau: Sunny Bay, Penny's Bay and North Lantau Highway with Cheung Tung Road beside it.

It was audited against the Transport Department (TD) street centrelines inside the Home Affairs Department boundary. 1,789 sections (235 km) touch the district, and the game lacked 902 of them (168 km). It now has all but 15:

| Left out | TD sections | Why |
| --- | --- | --- |
| Lower deck of the Tsing Ma and Kap Shui Mun bridges, with its ramps | 7502, 7634, 8144, 8465, 8474, 8801, 8802, 8813, 9148, 9152 | It opens to traffic only in strong winds |
| Bus lane of Tuen Mun Road | 280865, 280883 | TD draws it as a road of its own on the same carriageway |
| Two links of the roundabout at Ting Kau (37 m) and a dead end inside it | 110624, 110627, 117677 | Its west side already stands 4 m above its east side in the game, which leaves no room for them |

The tables also hold 156 connecting sections beyond the boundary and, at Sham Tseng, an 11 m corner that TD folds into the end of the neighbouring section. The connecting sections join the two bridges by North West Tsing Yi Interchange and the north coast of Tsing Yi, close Tsuen Tsing Interchange, carry Route Twisk on to Lam Kam Road, and reach the first places where a bus may turn round: Siu Lam, Pat Heung and Siu Ho Wan. The towns of Tsing Yi and Kwai Chung, and Tung Chung are not part of this district. [Tuen Mun District](TUEN_MUN.md) goes on from Siu Lam.

Two tables hold the district. Roads on hills, islands and bridges are fitted to the terrain. Streets that lie on the flat ground of the [older town](TSUEN_WAN_EXPANSION.md) from end to end are fitted into it, as in [Kowloon](KOWLOON_DISTRICTS.md#fitting-a-flat-city).

| In the district tables | Hills, coast and bridges | Flat town |
| --- | ---: | ---: |
| Road sections | 715 | 329 |
| Centreline length | 147.50 km | 34.61 km |
| One-way / two-way sections | 500 / 215 | 223 / 106 |
| Bridge deck sections | 121 (37.34 km) | 58 (14.88 km) |
| Tunnel sections | 2 (7.12 km) | none |
| Grade-separated crossings | 109 | 118 |
| Building parts | 2,030 | 7 |
| Park and beach outlines | 18 | 48 |
| Planted trees | 16,416 | 735 |
| Bridge piers | 804 | 308 |

The four drives follow one-way directions, prohibited turns and bus access records, also on the older roads that they use. Route Twisk has a 10 m length limit from which TD's own table exempts franchised buses, so its drive follows KMB 51. Free drive does not enforce turn or access restrictions.

55 sections (3.3 km) have no legal way out and back to the older streets: dead ends, private roads and limits of the map. All are built, but no drive uses them.

## Sources

Map data © HKSAR Government, under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The extracts below were retrieved on 1 January 2027 UTC. Their metadata keeps request URLs, times and response hashes. The importers refuse an extract whose SHA-256 differs from the pinned one.

| Extract | Content | SHA-256 |
| --- | --- | --- |
| [tsuen-wan-district-source.json](../Data/tsuen-wan-district-source.json) | [HAD district boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0), [TD centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10) (1,048 sections), speed postings on 280 sections. For these and the older roads: 7,537 prohibited turns, 1,607 prohibitions, 449 vehicle restrictions | `deebb320148d3206bf49cbf28dfbc2e9968d1f0bee5a2a55d287cafea927903d` |
| [tsuen-wan-district-building-source.json](../Data/tsuen-wan-district-building-source.json) | 2,046 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0) | `99f77815a9bd46cb55fcf0c5f8554f08a3a2fd25522138e62e3204405278afcd` |
| [tsuen-wan-district-elevation-source.json](../Data/tsuen-wan-district-elevation-source.json) | 136,294 heights of the ground from CEDD basemap layers 393 (contours) and 382 (spot heights), and 4,345 spot heights on bridges and flyovers | `3abdf0440daca40bfdeb262d13fd661f07ae48918d8f71b7886064f52cc0ee1f` |
| [tsuen-wan-district-landscape-source.json](../Data/tsuen-wan-district-landscape-source.json) | CEDD basemap layers 411 and 408 (sea and reservoirs), 517 (country parks), 409 (69 sites and beaches) and 397 (246 sports courts) | `c410a3b48c709089b4e608384b29dacec6971832e0b8ad6eadc925c2d9a25422` |

The TD route archives are newer than the edition that the other districts were made from, which stays as it is:

| Archive | SHA-256 |
| --- | --- |
| CENTERLINE | `5a3e5cdb0b760efc5d37e850a6d960fe1576b3b4f8e006bf60de0f05eade0d48` |
| TURN | `d70baa9a65b5d3f33207dffd5e6d7bb46a505e191f351d2e4e95aff2639d7c06` |
| PERMIT | `2747a0e415b7b3a613180b8c85148a04c9b0b456b08eb718ef9c7a7b709212ac` |
| PROHIBITION | `d196109551abb39f0a1dbb4d6d0fb42eb0565f1cda73fa03ff5c8be862369342` |
| VEHICLE_RESTRICTION | `c0331e613fc13818f79ad450a684ee638754c4d2d9693ba91edff9b213372fab` |
| SPEED_LIMIT | `a018a5c4c5f91e4632f578186fa3381af561289e49f2968a026009e89dd2bac4` |

Files named `tsuen-wan-*` without `district` or `town` belong to the older flat town.

## Roads

Paths use TD's travel order, in local metres. Widths are authored: one-way sections are 6.8 m and two-way sections 7.4 m, or 6 m on 37 sections of hill lanes. Speed limits come from TD postings (30 km/h 0.4 km, 70 km/h 36.0 km, 80 km/h 48.5 km, 110 km/h 14.9 km) and default to 50 km/h (82.3 km).

Heights start from the terrain, as in [Sha Tin](SHA_TIN_DISTRICT.md#how-heights-are-fitted), and run from -6.2 m to 398.4 m. Three things differ here:

- **Motorways climb evenly.** The game lowers the hills towards the flat town and the shore. Tuen Mun Road, Tsuen Wan Road, Lantau Link and the roads to them keep the even slope of the surveyed road instead, and stand on viaducts where the ground below them drops away.
- **Flyovers in the town stand at the surveyed height of their decks**, above the flat ground.
- **Steep lanes.** 24 sections of Lo Wai Road, Shing Mun Road, Fu Yung Shan Road, Tai Mo Shan Road, Hilltop Road and the lanes beside them climb at up to 15%. Every other road stays within 8.5%.

The lowest of the 227 crossings has 5.56 m of measured headroom. The network joins the older streets at 175 points, Sha Tin District at 8 and Tai Po District at the top of Route Twisk.

### The three bridges

The Tsing Ma, Kap Shui Mun and Ting Kau bridges stand on their real spans: the towers are where the Lands Department maps them, and they reach their surveyed or published height. The deck carries the road heights of the survey across the water. Cables, hangers, stays and girders are authored from the published layout of each bridge. They are not a structural model, and the railway inside the decks is not drawn.

### Tunnel and underpasses

Both tubes of the Tai Lam Tunnel are lined over their 3.56 km and fall by about 40 m from Ting Kau to Pat Heung. In the town, Cheung Pei Shan Road, Wo Yi Hop Lane, Shek Wai Kok Road and Wing Shun Street dive under the streets above them through openings in the flat ground.

## Terrain, water and buildings

The shared [terrain grid](SHA_TIN_DISTRICT.md#terrain) grows 12 km to the west and holds Tai Mo Shan (758.5 m in the game), the Tai Lam hills, Tsing Yi, Ma Wan and north-east Lantau. Ground heights of the finished districts do not change. The flat ground of the old town stays, and the hills rise behind its last streets. 3,967 of the older buildings of Tsuen Wan, Ting Kau and Sham Tseng now stand on the slope instead of at street level.

Victoria Harbour's western waters, Rambler Channel, the Kap Shui Mun and the sea off Lantau lie at the level of the harbour (-2 m). Three reservoirs are new: Tai Lam Chung (43.2 m), Ho Pui (124.9 m) and the one above Discovery Bay (26.6 m). Where the land meets the sea, a wall about 2 m high follows the surveyed shoreline, also along beaches.

Building footprints and base and top heights are surveyed, and the building fronts generated. 67 new sections run through an older building. There the game cuts a [passage](KOWLOON_DISTRICTS.md#fitting-a-flat-city) through it. Parks, courts and beaches follow CEDD outlines. Planting and all tree positions are authored.

## Known limits

- Road heights are fitted and eased, not surveyed. Hills near the old town and at the edge of the map are lower than in reality.
- Tsing Yi has its hills and the roads to the bridges, but no town. The older streets of Kwai Chung are as they were.
- The roads end at Pat Heung and Siu Ho Wan, where the map stops.
- 21 of the 248 places where TD puts a flyover over another road are level in the game, because the older street beside them leaves no room for the ramp: on the Sha Tsui Road flyovers at Pak Tin Par Street (2), Tsuen Tsing Interchange (3), Tsuen Wan Road at Kwai Hei Street (2), Texaco Road at Yeung Uk Road (4), Texaco Road North at Shek Wai Kok Road (4), Texaco Road Flyover at Castle Peak Road (4) and Wo Yi Hop Interchange (2).
- The theme park on Penny's Bay is not drawn. Its public roads are.
- There are no traffic lights, railway tracks, footbridges, new bus routes or traffic on the new roads.
- Road widths, lanes, signs, glazing, bridge structure and planting are authored.

## Rebuild

`Tools/import_tsuen_wan.py` bakes both pairs of tables: [tsuen-wan-district.json](../Data/tsuen-wan-district.json) and [tsuen-wan-town.json](../Data/tsuen-wan-town.json), each with its scenery. It joins the finished Sha Tin, Tai Po and Kowloon roads, so it runs after those importers and before the terrain. See [the rebuild steps](SHA_TIN_DISTRICT.md#rebuild) for the order and the Python environment.

```sh
python Tools/import_tsuen_wan.py --check
python Tools/test_districts.py
```

`Tools/fetch_tsuen_wan_survey.py --td-dir /path/to/archives` downloads the four extracts again. It is the only tool for this district that needs a network. New extracts have new hashes, so review them and update the pinned values in `Tools/district_ground.py` before baking.

## Checks

The in-engine checks use Godot 4.6.2 .NET. Pass these arguments after `--`, for example `./run.command --headless --fixed-fps 60 --single-threaded-scene -- --tsuen-wan-district-check`.

| User argument | What it checks |
| --- | --- |
| `--tsuen-wan-district-check` | The counts and joins, grades, 284,928 lane and body samples with no missing pavement, obstruction or wall in a lane (the older buildings included), 227 crossings (4.6 m of headroom required), the former map edge, the sea and the reservoirs, the bridges clear of every lane, the lining of the tunnel, cab names and speed postings, the 3,967 older buildings on the slope, and then every drive |
| `--tsuen-wan-district-drives --circuit=route_twisk` | One drive: `route_twisk`, `tai_lam`, `tsing_lung_tau` or `sunny_bay`. Scripted drives over the other roads: `tsing-yi`, `cheung-pei-shan`, `tsuen-wan-road`, `town`, `wo-yi-hop`, `hillside`, `ma-wan`, `sunny-bay` or `tuen-mun-road` |
| `--sha-tin-check` | The shared terrain, coast and water bodies |
| `--map-guides-check` | All 36 starts, 61 guided drives and six services, map switching, restart and resume |
| `--tsuen-wan-district-review` | Captures in `evidence/tsuen-wan-district/` |

The full `--self-test` runs the first row in its `tsuenwan` shard. The drives use the same test driver and pass marks as [Sai Kung](SAI_KUNG.md#checks).

Run `./run.command --windowed --resolution 1440x900 -- --tsuen-wan-district-review` on a display that fits the window.
