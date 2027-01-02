# Tuen Mun District

On the Free drive screen, press **Alt+9**, **Alt+0**, **Alt+-** or **Alt+=** for a guided drive. On a Mac, Alt is the Option key. **M** opens the local GPS, **Enter** shows the itinerary and **Shift+M** opens the regional map. Close the map and stop the bus before changing drives.

| Key | Start | Turnaround | Along the way | Round trip |
| --- | --- | --- | --- | ---: |
| Alt+9 | Tuen Mun town centre | Siu Lam | Castle Peak Road along the coast by Castle Peak Bay and So Kwun Wat, home on Tuen Mun Road | 12.46 km |
| Alt+0 | Lam Tei | Hung Shui Kiu | Castle Peak Road by the light rail villages, then Tuen Mun Road to the town centre and back | 13.66 km |
| Alt+- | Tuen Mun Ferry Pier | Lung Kwu Tan | Lung Mun Road past the power station and the cement works, home by Lung Fu Road | 16.17 km |
| Alt+= | Chek Lap Kok Link, on Lung Mun Road | Hong Kong Port, on the boundary crossing island | The undersea tunnel, both ways, and the public roads of the island | 23.14 km |

Distances follow the horizontal road centrelines. Lane offset and steering affect the odometer.

To explore without a guide, choose a place on the last line of the Free drive screen and press **Enter**. The free drive menu follows the [picker mockup](tuen-mun-picker/picker.html) ([screenshot](tuen-mun-picker/picker.png)) and the regional map the [overview mockup](tuen-mun-picker/overview.html) ([screenshot](tuen-mun-picker/overview.png)).

## Driving in

From Tsuen Wan, take Tuen Mun Road or the coast road by Sham Tseng and Tsing Lung Tau to Siu Lam. The older roads of the game join the new ones there at 30 points.

## Coverage

The network covers Tuen Mun town with its flyovers, Tuen Mun Road, Castle Peak Road from Tai Lam to Hung Shui Kiu, the Gold Coast and So Kwun Wat, Lam Tei and the villages around it, Lung Mun Road, Lung Fu Road, Lung Kwu Tan, Nim Wan Road, the south end of Kong Sham Western Highway, and the Tuen Mun–Chek Lap Kok Tunnel.

It was audited against the Transport Department (TD) street centrelines inside the Home Affairs Department boundary. The game lacked 2,185 sections that touch the district. It now has all but five:

| Left out | TD sections | Why |
| --- | --- | --- |
| Bus lanes of Tuen Mun Road | 280863, 280864, 280865, 280883 | TD draws them as roads of their own on the same carriageway |
| The end of Nim Wan Road at Ha Pak Nai | 269727 | Only Yuen Long's roads lead to it |

The table also holds 107 connecting sections (16.8 km) beyond the boundary. They reach the first places where a bus may turn round: the public roads of the boundary crossing island, Ha Tsuen Interchange, Hung Tin Road and Hung Leong Road. The rest of Yuen Long and Lantau is not part of this district.

| In the district table | |
| --- | ---: |
| Road sections | 2,287 |
| Centreline length | 250.34 km |
| One-way / two-way sections | 1,381 / 906 |
| Bridge deck sections | 180 (33.83 km) |
| Tunnel sections | 4 (11.34 km) |
| Grade-separated crossings | 190 |
| Building parts | 10,262 |
| Park, court and beach outlines | 109 |
| Planted trees | 16,864 |
| Bridge piers | 760 |

The four drives follow one-way directions, prohibited turns and bus access records, also on the older roads that they use. Free drive does not enforce turn or access restrictions. 63 sections have no legal way out and back: dead ends, private roads and limits of the map. All are built, but no drive uses them.

## Sources

Map data © HKSAR Government, under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The extracts below were retrieved on 1 January 2027 UTC. Their metadata keeps request URLs, times and response hashes. The importers refuse an extract whose SHA-256 differs from the pinned one.

| Extract | Content | SHA-256 |
| --- | --- | --- |
| [tuen-mun-source.json](../Data/tuen-mun-source.json) | [HAD district boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0), [TD centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10) (2,287 sections), speed postings on 319 sections. For these and the older roads: 8,399 prohibited turns, 1,707 prohibitions, 556 vehicle restrictions | `9effe4baa0dc677c39b8a77fd3d7fe4bf01d33a4882dcf09fc5db910b9f8395a` |
| [tuen-mun-building-source.json](../Data/tuen-mun-building-source.json) | 10,245 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0) | `0f108bf82d58132d47161525dac247b816cefb0291f1fa0c83411e85c51b19cf` |
| [tuen-mun-elevation-source.json](../Data/tuen-mun-elevation-source.json) | 74,742 heights of the ground from CEDD basemap layers 393 (contours) and 382 (spot heights), and 1,473 spot heights on bridges and flyovers | `709756f237f262a075a756c9f521f6025c69445b1d3d43eb12c522c5d91580c0` |
| [tuen-mun-landscape-source.json](../Data/tuen-mun-landscape-source.json) | CEDD basemap layers 411 (the sea), 408 (the Tuen Mun River), 517 (country parks), 409 (101 sites and beaches) and 397 (423 sports courts) | `dee70430e9f1162bda92bcfdf257658e360aa5d773d0088c67be07d557392f84` |

The TD route archives are the [1 January 2027 edition](TSUEN_WAN_DISTRICT.md#sources) that Tsuen Wan District uses.

## Roads

Paths use TD's travel order, in local metres. Widths are authored: one-way sections are 6.8 m and two-way sections 7.4 m. Four short ramps and access roads are 5.5 to 5.8 m wide, because they part in height closer together than that. Three streets beside the Siu Hong flyover and the neck of the hairpin on So Kwun Wat Road move sideways by up to 1.7 m for the same reason. The last bend of Wu King Road at Wu Chui Road is eased, because a bus cannot follow TD's line there. Speed limits come from TD postings (30 km/h 0.2 km, 70 km/h 33.3 km, 80 km/h 42.6 km) and default to 50 km/h (174.2 km). The 30 km/h of the way off Tuen Mun Road near Tsing Hoi Circuit starts where it leaves the main road, not 100 m before.

Heights start from the terrain, as in [Sha Tin](SHA_TIN_DISTRICT.md#how-heights-are-fitted), and run from -34.2 m in the undersea tunnel to 57.8 m. As in [Tsuen Wan](TSUEN_WAN_DISTRICT.md#roads), motorways climb evenly on viaducts and flyovers stand at the surveyed height of their decks. No road is steeper than 8.5%. The lowest of the 190 crossings has 5.60 m of measured headroom.

### The undersea tunnel

Both tubes of the Tuen Mun–Chek Lap Kok Tunnel are lined over their 5.2 km. They dive from the shore at Lung Mun Road below the strait. The depth of the sea bed is authored: it falls away from the shore to 25 m below the water, and the road runs 7.2 m below it. The short tunnel on the boundary crossing island is lined too.

## Terrain, water and buildings

The shared [terrain grid](SHA_TIN_DISTRICT.md#terrain) grows 9.6 km to the west and holds Castle Peak, the hills by Lung Kwu Tan and Nim Wan, the plain of Lam Tei and the islands off north Lantau. The hills no longer fade to zero at the former edge of the map, so the ground around Siu Lam and at the western end of north Lantau now keeps its surveyed height. That moves 62 older road sections (13.7 km) by up to 3.3 m. East of Siu Lam the ground of the finished districts stays as it was.

The Tuen Mun River and its nullah run from San Hui to Castle Peak Bay at the level of the western waters (-2 m). Where the land meets the sea, a wall about 2 m high follows the surveyed shoreline, also along beaches.

Building footprints and base and top heights are surveyed, and the building fronts generated. Parks, courts and beaches follow CEDD outlines. Planting and all tree positions are authored.

## Known limits

- Road heights are fitted and eased, not surveyed. Hills at the edge of the map are lower than in reality.
- The roads end at Ha Tsuen, Hung Tin Road, Nim Wan and the boundary crossing island, where the map stops.
- A 12 m bus cannot follow the tightest turning circles and private access roads, such as Hang Kwai Street and the top of Yeung Tsing Road, without a wheel leaving the paving. No guided drive uses them.
- There are no traffic lights, light rail tracks, footbridges, new bus routes or traffic on the new roads.
- Road widths, lanes, signs, glazing, bridge structure and planting are authored.

## Rebuild

`Tools/import_tuen_mun.py` bakes [tuen-mun.json](../Data/tuen-mun.json) and its scenery. It joins the finished roads of Tsuen Wan, so it runs after that importer and before the terrain. See [the rebuild steps](SHA_TIN_DISTRICT.md#rebuild) for the order and the Python environment.

```sh
python Tools/import_tuen_mun.py --check
python Tools/test_districts.py
```

`Tools/fetch_tuen_mun_survey.py --td-dir /path/to/archives` downloads the four extracts again. It is the only tool for this district that needs a network. The Tsuen Wan importer and the terrain read these extracts too, so a new one means baking all of them. New extracts have new hashes, so review them and update the pinned values in `Tools/district_ground.py` before baking.

## Checks

The in-engine checks use Godot 4.6.2 .NET. Pass these arguments after `--`, for example `./run.command --headless --fixed-fps 60 --single-threaded-scene -- --tuen-mun-check`.

| User argument | What it checks |
| --- | --- |
| `--tuen-mun-check` | The counts and joins, grades, 399,702 lane and body samples with no missing pavement, obstruction or wall in a lane, 190 crossings (4.6 m of headroom required), the former map edge, the river and the sea, the lining of both undersea tubes, cab names and speed postings, and then every drive |
| `--tuen-mun-drives --circuit=tuen_mun` | One drive: `tuen_mun`, `lam_tei`, `ferry_pier` or `chek_lap_kok`. Scripted drives over the other roads: `tuen-mun-road`, `kong-sham`, `lung-fu-road`, `town`, `so-kwun-wat`, `nim-wan` or `villages` |
| `--sha-tin-check` | The shared terrain, coast and water bodies |
| `--map-guides-check` | All 36 starts, 61 guided drives and six services, map switching, restart and resume |
| `--tuen-mun-review` | Captures in `evidence/tuen-mun/` |

The full `--self-test` runs the first row in its `tuenmun` shard. The drives use the same test driver and pass marks as [Sai Kung](SAI_KUNG.md#checks).

Run `./run.command --windowed --resolution 1440x900 -- --tuen-mun-review` on a display that fits the window.
