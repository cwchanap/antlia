# Tai Po District

On the Free drive screen, press **Alt+5** to **Alt+8** for a guided circuit. On a Mac, Alt is the Option key. **M** opens the local GPS, **Enter** shows the itinerary and **Shift+M** opens the regional map. Close the map and stop the bus before changing circuits.

| Key | Start | Turnaround and return | Round trip |
| --- | --- | --- | ---: |
| Alt+5 | Tai Po Market | Fu Heng by Nam Wan Road, back along Chung Nga Road | 4.53 km |
| Alt+6 | Tai Mei Tuk | Tai Po Centre by Ting Kok Road, back past the industrial estate | 17.12 km |
| Alt+7 | Tai Wo | Wo Hop Shek by Tai Po Road and Fanling Highway | 13.23 km |
| Alt+8 | Pak Shek Kok | Tai Po Market by Tolo Highway and Kwong Fuk Road | 11.90 km |

Distances follow the horizontal road centrelines. Lane offset and steering affect the odometer.

To explore without a guide, choose a place on the last line of the Free drive screen and press **Enter**.

## Driving in

- From Sha Tin, take Tolo Highway or Tai Po Road north from the university, or Chong San Road through Science Park into Pak Shek Kok.
- From Sai Kung, take Pak Tam Road and turn off for Hoi Ha. Sai Sha Road crosses the district between Ma On Shan and Sai Kung.

## Coverage

The network covers Tai Po New Town with Tai Wo, Fu Heng and the industrial estate, Pak Shek Kok, Tai Po Kau, the Lam Tsuen valley up Lam Kam Road, Fanling Highway and Tolo Highway, Ting Kok Road to Tai Mei Tuk, Bride's Pool Road along Plover Cove Reservoir, and Hoi Ha Road.

It was audited against the Transport Department (TD) street centrelines inside the Home Affairs Department boundary: 1,810 sections (221 km) touch the district, and the game had 87 of them. It now has all but two. The two bores of Lung Shan Tunnel (TD sections 263002 and 263009) are left out, because they run almost wholly through North District. The table also holds 14 connecting sections beyond the boundary, at the Wo Hop Shek interchange, where the Fanling Highway circuit turns round.

| In the district table | |
| --- | ---: |
| Road sections | 1,711 |
| Centreline length | 186.83 km |
| One-way / two-way sections | 934 / 777 |
| Bridge deck sections | 76 (12.84 km) |
| Grade-separated crossings | 73 |
| Building parts | 14,924 |
| Park outlines | 99 |
| Planted trees | 23,800 |
| Bridge piers | 304 |

The crossovers of Sai Sha Road inside Tai Po District are in the [Sai Kung](SAI_KUNG.md) table, and the ramps at Tai Po Kau and Cheung Tai Road in the [Sha Tin](SHA_TIN_DISTRICT.md) table. They join two carriageways of those tables, so they are fitted with them.

The four circuits follow one-way directions, prohibited turns and bus access records, also on the older roads that they use. Free drive does not enforce turn or access restrictions. TD limits buses to 10 or 11 m on Lam Kam Road, on Ting Kok Road past Tai Mei Tuk and on Bride's Pool Road, so no circuit goes there.

## Sources

Map data © HKSAR Government, under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The extracts below were retrieved on 26 December 2026 UTC. Their metadata keeps request URLs, times and response hashes. The importers refuse an extract whose SHA-256 differs from the pinned one.

| Extract | Content | SHA-256 |
| --- | --- | --- |
| [tai-po-source.json](../Data/tai-po-source.json) | [HAD district boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0), [TD centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10) (1,711 sections), speed postings on 181 sections. For these and the older roads: 5,331 prohibited turns, 807 prohibitions, 201 vehicle restrictions | `db53f2b99b85f05b453a719149ae91ce79af2a0e53d57c8ea34320527ba509be` |
| [tai-po-building-source.json](../Data/tai-po-building-source.json) | 14,907 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0) | `539e40fafe55a394421552d6d6ba68b0059aeff980da864be2fa439375debe65` |

The terrain, water and coast come from the two extracts shared with Sha Tin, and the TD route archives are the same edition. See [Sha Tin sources](SHA_TIN_DISTRICT.md#sources).

## Roads

Paths use TD's travel order, in local metres. Widths are authored: two-way sections are 7.4 m and one-way sections 6.8 m. Speed limits come from TD postings (70 km/h 12.0 km, 80 km/h 2.9 km, 100 km/h 29.0 km) and default to 50 km/h (142.9 km).

The network joins Sha Tin District at 14 points and Sai Kung District at 26, at the heights of those roads. Heights are fitted as in [Sha Tin](SHA_TIN_DISTRICT.md#how-heights-are-fitted), up to 127.9 m in the game. No section is steeper than 8.5%. Every flyover keeps its level: the lowest of the 73 crossings has 5.60 m of measured headroom.

Four viaducts at Fanling Highway and Heung Yuen Wai Highway stand over the edge of another road without a TD crossing. They are listed in `APART` in the importer, so the fit keeps the two apart instead of levelling them.

## Terrain, water and buildings

The hills, water and coast are in the [terrain](SHA_TIN_DISTRICT.md#terrain) and [water and coast](SHA_TIN_DISTRICT.md#water-and-coast) tables shared with Sha Tin. Plover Cove Reservoir is drawn at 6.4 m, behind dams that follow the terrain cells.

Building footprints and base and top heights are surveyed. Trimming them around roads and water gives 14,924 parts from 14,902 of the 14,907 records. Building fronts are generated, not photographed. Parks, courts and tracks follow CEDD outlines. Planting and all tree positions are authored.

## Known limits

- Road heights are fitted to the terrain and eased. They are not surveyed.
- Fanling Highway stops at Wo Hop Shek, where the map ends. The hills run out at the edge. Lam Kam Road leads on to Route Twisk in [Tsuen Wan District](TSUEN_WAN_DISTRICT.md).
- The railway, footbridges and the paths on the Plover Cove dams are not drawn.
- Road widths, lanes, signs, glazing, bridge structure and planting are authored.

## Rebuild

`Tools/import_tai_po.py` bakes [tai-po.json](../Data/tai-po.json) and [tai-po-scenery.json](../Data/tai-po-scenery.json). It joins the finished Sha Tin and Sai Kung roads, so it runs after those importers and before the terrain. See [the rebuild steps](SHA_TIN_DISTRICT.md#rebuild) for the order, the Python environment and the download tool.

```sh
python Tools/import_tai_po.py --check
python Tools/test_districts.py
```

## Checks

The in-engine checks use Godot 4.6.2 .NET. Pass these arguments after `--`, for example `./run.command --headless --fixed-fps 60 --single-threaded-scene -- --tai-po-check`.

| User argument | What it checks |
| --- | --- |
| `--tai-po-check` | The counts and joins, grades, 303,878 lane and body samples with no missing pavement, obstruction or wall in a lane, 73 crossings (4.6 m of headroom required), former map edges, cab names and speed postings, and then every drive |
| `--tai-po-drives --circuit=tai_wo` | One circuit: `tai_po_market`, `tai_mei_tuk`, `tai_wo` or `pak_shek_kok` |
| `--sha-tin-check` | The shared terrain, coast and water bodies, Plover Cove included |
| `--map-guides-check` | All 32 starts, 57 guided drives and six services, map switching, restart and resume |
| `--tai-po-review` | Captures in `evidence/tai-po/` |

The drives use the same test driver and pass marks as [Sai Kung](SAI_KUNG.md#checks).

Run `./run.command --windowed --resolution 1440x900 -- --tai-po-review` on a display that fits the window. Compare the picker with the [32-place mockup](tsuen-wan-district-picker/picker.html). The [24-place mockup](tai-po-picker/picker.html) and [screenshot](tai-po-picker/picker.png) show the earlier layout.
