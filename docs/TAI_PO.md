# Tai Po District

On the Free drive screen, press **Alt+5** to **Alt+8** for a guided circuit. On a Mac, Alt is the Option key. **M** opens the local GPS, **Enter** shows the itinerary and **Shift+M** opens the regional map. Close the map and stop the bus before changing circuits.

| Key | Start | Turnaround and return | Round trip |
| --- | --- | --- | ---: |
| Alt+5 | Tai Po Market | Fu Heng by Nam Wan Road, back along Chung Nga Road | 4.53 km |
| Alt+6 | Tai Mei Tuk | Tai Po Centre by Ting Kok Road, back past the industrial estate | 17.12 km |
| Alt+7 | Tai Wo | Wo Hop Shek by Tai Po Road and Fanling Highway | 13.23 km |
| Alt+8 | Pak Shek Kok | Tai Po Market by Tolo Highway and Kwong Fuk Road | 11.90 km |

Distances follow the horizontal road centrelines. Lane offset and steering affect the odometer.

To explore without a guide, choose a Tai Po District place on the Free drive screen and press **Enter**.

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
| Planted trees | 23,817 |
| Bridge piers | 268 |

The crossovers of Sai Sha Road inside Tai Po District are in the [Sai Kung](SAI_KUNG.md) table, and the ramps at Tai Po Kau and Cheung Tai Road in the [Sha Tin](SHA_TIN_DISTRICT.md) table. They join two carriageways of those tables, so they are fitted with them.

The four circuits follow one-way directions, prohibited turns and bus access records, also on the older roads that they use. Free drive does not enforce turn or access restrictions. TD limits buses to 10 or 11 m on Lam Kam Road, on Ting Kok Road past Tai Mei Tuk and on Bride's Pool Road, so no circuit goes there.

## Sources

Map data © HKSAR Government, under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The extracts below were retrieved on 26 December 2026 and 2 January 2027 UTC. Their metadata keeps request URLs, times and response hashes. The importers refuse an extract whose SHA-256 differs from the pinned one.

| Extract | Content | SHA-256 |
| --- | --- | --- |
| [tai-po-source.json](../Data/tai-po-source.json) | [HAD district boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0), [TD centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10) (1,711 sections), speed postings on 181 sections. For these and the older roads: 5,331 prohibited turns, 807 prohibitions, 201 vehicle restrictions | `db53f2b99b85f05b453a719149ae91ce79af2a0e53d57c8ea34320527ba509be` |
| [tai-po-building-source.json](../Data/tai-po-building-source.json) | 14,907 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0) | `539e40fafe55a394421552d6d6ba68b0059aeff980da864be2fa439375debe65` |
| [tai-po-road-widths.json](../Data/tai-po-road-widths.json) | Width of the paved road, 6,134 values on 1,105 sections, measured on CEDD basemap layers 403 and 405 (roads and flyovers of the Lands Department's 1:1000 map) | `075a78f54d3c0ac8aed6797264b9cc566fd69c5b54df4e7b0b15ff13360ec4f7` |
| [tai-po-survey-source.json](../Data/tai-po-survey-source.json) | 2,119 spot heights on raised structures (CEDD basemap layer 382), and the tidal stretch of the Lam Tsuen River and the Tai Po River (layer 408) | `64f294562cee72a91f59ea6d5fae655b76c5258b08a57c40f323709e66ea824f` |

An audit on 2 January 2027 compared the game with the newest TD records: names, directions, speed limits, levels and junctions agree. TD had split or redrawn a few sections at two junctions, at Tai Po Kau and on Ting Kok Road, and opened no new road, so the extract stays as it is.

The terrain, the rest of the water and the coast come from the two extracts shared with Sha Tin, and the TD route archives are the same edition. See [Sha Tin sources](SHA_TIN_DISTRICT.md#sources).

## Roads

Paths use TD's travel order, in local metres. Speed limits come from TD postings (70 km/h 12.0 km, 80 km/h 2.9 km, 100 km/h 29.0 km) and default to 50 km/h (142.9 km).

The network joins Sha Tin District at 14 points and Sai Kung District at 26, at the heights of those roads. Heights are fitted as in [Sha Tin](SHA_TIN_DISTRICT.md#how-heights-are-fitted), up to 127.9 m in the game. As in [Tsuen Wan](TSUEN_WAN_DISTRICT.md#roads), Tolo Highway, Fanling Highway and Heung Yuen Wai Highway climb evenly on viaducts, and flyovers stand at the surveyed height of their decks. Of the 137 surveyed spots on those decks, 78% lie within 3 m of the game's road and none more than 7 m off. No section is steeper than 8.5%. Every flyover keeps its level: the lowest of the 73 crossings has 5.67 m of measured headroom.

Four viaducts at Fanling Highway and Heung Yuen Wai Highway stand over the edge of another road without a TD crossing. They are listed in `APART` in the importer, so the fit keeps the two apart instead of levelling them.

North of Tolo Highway the two halves of Tai Po Road come down side by side from a surveyed height of 15.2 mPD, one on a bridge and one on a slope. `DESCENTS` in the importer gives both the same even slope. The survey has the reclaimed shore below Tolo Highway lower than the flat ground of the game. The highway keeps to that ground there, 0.3 m above the sea.

### Widths and lanes

Widths come from the government's 1:1000 map, by the same rules and with the same lanes as in [Sha Tin](SHA_TIN_DISTRICT.md#widths-and-lanes). They run from 6 to 20.3 m. Tolo Highway keeps its four lanes each way from Sha Tin to the interchange at Tai Po, and has four again for 3 km beyond it, past Tai Wo.

74% of the 166 km that the map gives a width for lies within 1.5 m of it. The game's road is narrower than that on 28 km and wider on 15 km, mostly where a road widens for a junction, a bus stop or a slip road in the middle of a section.

| Lanes | One-way | Two-way |
| --- | ---: | ---: |
| 1 | 16.1 km | |
| 2 | 70.7 km | 68.5 km |
| 3 | 11.7 km | |
| 4 | 16.9 km | 2.9 km |

- 423 sections (8.2 km, most of them under 25 m long) have no measured part of the same road and keep 6.8 m (one-way) or 7.4 m (two-way).
- Hoi Ying Road takes one of its two measured mouths (`OWN_WIDTHS`), and the way off Fanling Highway at the edge of the map its own width (`NARROWED`).
- TD draws some wide carriageways, such as Tolo Highway beside its slip roads at Tai Po, as two lines side by side. They share the paving, with two lanes each.

## Terrain, water and buildings

The hills, water and coast are in the [terrain](SHA_TIN_DISTRICT.md#terrain) and [water and coast](SHA_TIN_DISTRICT.md#water-and-coast) tables shared with Sha Tin. The Lam Tsuen River and the Tai Po River run through the new town at the level of Tolo Harbour, up to where they are narrower than 18 m: about 2.2 km west of Yuen Shin Road and 0.7 km south of the place where they meet. Six streets cross them on bridges. Further up, the rivers are not drawn. Plover Cove Reservoir is drawn at 6.4 m, behind dams that follow the terrain cells.

Building footprints and base and top heights are surveyed. Trimming them around roads and water gives 14,924 parts from 14,902 of the 14,907 records. Building fronts are generated, not photographed. Parks, courts and tracks follow CEDD outlines. Planting and all tree positions are authored.

## Known limits

- Road heights are fitted to the terrain and to surveyed spots, and eased. Ordinary streets follow the lowered ground of the game, not their surveyed height.
- Fanling Highway stops at Wo Hop Shek, where the map ends. The hills run out at the edge. Lam Kam Road leads on to Route Twisk in [Tsuen Wan District](TSUEN_WAN_DISTRICT.md).
- The railway, footbridges and the paths on the Plover Cove dams are not drawn.
- Each road has one width between two junctions. Lanes, signs, glazing, bridge structure and planting are authored.

## Rebuild

`Tools/import_tai_po.py` bakes [tai-po.json](../Data/tai-po.json) and [tai-po-scenery.json](../Data/tai-po-scenery.json). It joins the finished Sha Tin and Sai Kung roads, so it runs after those importers and before the terrain. `Tools/measure_road_widths.py tai-po` measures the widths and `Tools/fetch_tai_po_survey.py` downloads the deck heights and the rivers; both need a network. See [the rebuild steps](SHA_TIN_DISTRICT.md#rebuild) for the order, the Python environment and the other download tool.

```sh
python Tools/import_tai_po.py --check
python Tools/test_districts.py
```

## Checks

The in-engine checks use Godot 4.6.2 .NET. Pass these arguments after `--`, for example `./run.command --headless --fixed-fps 60 --single-threaded-scene -- --tai-po-check`.

| User argument | What it checks |
| --- | --- |
| `--tai-po-check` | The counts and joins, grades, 389,446 lane and body samples with no missing pavement, obstruction or wall in a lane, 73 crossings (4.6 m of headroom required, 5.67 m measured), both rivers, former map edges, cab names and speed postings, and then every drive |
| `--tai-po-drives --circuit=tai_wo` | One circuit: `tai_po_market`, `tai_mei_tuk`, `tai_wo` or `pak_shek_kok` |
| `--sha-tin-check` | The shared terrain, coast and water bodies, Plover Cove included |
| `--map-guides-check` | All 36 starts, 61 guided drives and six services, map switching, restart and resume |
| `--tai-po-review` | Captures in `evidence/tai-po/` |

The drives use the same test driver and pass marks as [Sai Kung](SAI_KUNG.md#checks).

Run `./run.command --windowed --resolution 1440x900 -- --tai-po-review` on a display that fits the window. Compare the picker with the [36-place mockup](tuen-mun-picker/picker.html). The [24-place mockup](tai-po-picker/picker.html) and [screenshot](tai-po-picker/picker.png) show the earlier layout.
