# Sai Kung District

On the Free drive screen, press **F1** to **F4** or **Alt+1** to **Alt+4** for a guided circuit. **Shift+1** to **Shift+4** also start the first four. On a Mac, Alt is the Option key. **M** opens the local GPS, **Enter** shows the itinerary and **Shift+M** opens the regional map. Close the map and stop the bus before changing circuits.

| Key | Start | Turnaround and return | Round trip |
| --- | --- | --- | ---: |
| F1 or Shift+1 | Tseung Kwan O | Hang Hau, back via Po Shun Road | 4.60 km |
| F2 or Shift+2 | Hang Hau | Po Lam, back via Yan King Road and Po Ning Road | 3.48 km |
| F3 or Shift+3 | Tiu Keng Leng | LOHAS Park by the Cross Bay Link, back via Wan Po Road | 7.36 km |
| F4 or Shift+4 | Po Lam | Sau Mau Ping via Tsui Lam, back through Shun Lee and Po Lam Road | 11.48 km |
| Alt+1 | Sai Kung Town | Ma On Shan by Sai Sha Road | 23.19 km |
| Alt+2 | HKUST | Clear Water Bay by Tai Au Mun Road | 15.97 km |
| Alt+3 | Pak Tam Chung | Wong Shek by Pak Tam Road | 12.19 km |
| Alt+4 | Pak Sha Wan | Choi Hung by Hiram's Highway and Clear Water Bay Road | 20.83 km |

Distances follow the horizontal road centrelines. Lane offset and steering affect the odometer.

To explore without a guide, choose a place on the fourth or fifth line of the Free drive screen and press **Enter**. In this mode, **R** resets the bus to its starting lane. On a guided circuit, **R** returns to the selected scheduled service. **Tab** returns to selection in either mode.

## Driving in

Free drive reaches the district by road:

- From Choi Hung, take Lung Cheung Road and Clear Water Bay Road. Turn off onto Hiram's Highway for Pak Sha Wan and Sai Kung Town, or stay on Clear Water Bay Road for HKUST and Clear Water Bay. Alt+4 drives to Choi Hung and back this way.
- From Kwun Tong Road, take Lei Yue Mun Road and Tseung Kwan O Road through the Tseung Kwan O Tunnel.
- From Lei Yue Mun Road, take Cha Kwo Ling Road and the Lam Tin Interchange into the Tseung Kwan O - Lam Tin Tunnel.
- Over the hills, take New Clear Water Bay Road and Shun Ching Street into Shun Lee, then Shun On Road, Sau Mau Ping Road and Po Lam Road. F4 drives the eastern part of this way.
- From Sha Tin, follow Sai Sha Road out of Ma On Shan. Alt+1 drives this way.
- Shatin Pass Road now crosses the hill to Kwun Ping Road. It is a 6 m lane, steeper than buses use.

## Coverage

The network covers Sai Kung District: Tseung Kwan O with Hang Hau, Po Lam, Tiu Keng Leng and LOHAS Park, the Clear Water Bay peninsula and HKUST, Sai Kung Town and Pak Sha Wan, and the country roads to Pak Tam Chung, Wong Shek and High Island Reservoir. It also holds approaches outside the district boundary: Sai Sha Road through Tai Po District with its crossovers, the Kwun Tong side of the two tunnels, and Fei Ngo Shan and the hill lanes above Kowloon.

| In the district table | |
| --- | ---: |
| Road sections | 2,130 |
| Centreline length | 257.98 km |
| One-way / two-way sections | 1,424 / 706 |
| Bridge deck sections | 44 (13.27 km) |
| Tunnel sections | 11 (9.08 km) |
| Grade-separated crossings | 89 |
| Building parts | 15,551 |
| Park outlines | 93 |
| Planted trees | 39,131 |
| Bridge piers | 286 |

The 845 sections of the earlier Tseung Kwan O package are all here with the same lengths and widths. Some of their heights changed, because they are now fitted to the surveyed ground.

The eight circuits follow one-way directions, prohibited turns and bus access records, also on the retained roads that they use. Free drive does not enforce turn or access restrictions.

## Sources

Map data © HKSAR Government, under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The extracts below were retrieved on 23 and 26 December 2026 UTC. Their metadata keeps request URLs, times and response hashes. The importers refuse an extract whose SHA-256 differs from the pinned one.

| Extract | Content | SHA-256 |
| --- | --- | --- |
| [sai-kung-source.json](../Data/sai-kung-source.json) | [HAD district boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0), [TD centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10) (2,130 sections), speed postings on 187 sections. For these and the retained roads: 4,753 prohibited turns, 729 prohibitions, 173 vehicle restrictions | `f1a8e9e321d38098bdbc61380993fe89012e9c49be8f73de9f80842752532998` |
| [sai-kung-building-source.json](../Data/sai-kung-building-source.json) | 15,695 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0) | `87edefaa67fa2bfdcedb6784d7ed76aaed104dcd70f31d4509cba1c751b4c899` |

The terrain, water and coast come from the two extracts shared with Sha Tin, and the TD route archives are the same edition. See [Sha Tin sources](SHA_TIN_DISTRICT.md#sources).

## Roads

Paths use TD's travel order, in local metres. Widths are authored: two-way sections are 7.4 m, one-way sections 6.8 m, and the eight sections of hill lane above Kowloon (Fei Ngo Shan Road, Shatin Pass Road and Jat's Incline) 6 m. Lanes follow from the widths [as in Sha Tin](SHA_TIN_DISTRICT.md#widths-and-lanes): the one-way hill lanes have one, other one-way streets two. Speed limits come from TD postings (30 km/h 1.06 km, 70 km/h 26.8 km, 80 km/h 8.3 km) and default to 50 km/h (221.9 km).

Inner corners of junctions are paved as in [Sha Tin](SHA_TIN_DISTRICT.md). On 296M the inside wheels need extra space leaving Hong Sing Garden, turning from Yan King Road onto Po Fung Road, at either end of Po Hong Road and on both passes through Tong Ming Street. The game joins the asphalt where the rear wheels cut inside the links and moves the footways back. It extends the paved edge by 50 cm at the raised access road and at the turn onto Po Ning Road. The latter tapers back to the regular width over the first four metres. The district checks also test the join between the wheel paths at Tong Ming Street and the outside of the loop at Hong Sing Garden, where the ends of the bus swing beyond the tyres.

On this extra paving the speed badge uses the posted limit for the adjoining span when no regular lane matches. A change on another part of the road does not clear the badge. For example, the Tong Ming Street turn still has a 50 km/h limit before Po Hong Road changes to 70. An unknown limit, a change within that span or a conflict between faces leaves the badge blank.

The network joins the retained Kowloon roads at 6 points and Sha Tin District at 4, at the heights those roads already had.

Road heights are fitted as in [Sha Tin](SHA_TIN_DISTRICT.md#how-heights-are-fitted). No section is steeper than 8.5%, except hill lanes, which reach 15%. The sharpest crests, on LOHAS Park Road and where Shatin Pass Road meets Kwun Ping Road, leave up to 12 cm of air under a bus wheel. Heights run from -6.4 m to 424.2 m in the game.

## Tunnels

| Road | Length of sections | Lined |
| --- | ---: | ---: |
| Tseung Kwan O - Lam Tin Tunnel | 6.13 km | 5.69 km |
| Tseung Kwan O Tunnel | 1.73 km | 1.53 km |
| Tseung Lam Highway under Tong Yin Street | 0.76 km | 0.47 km |
| On Yu Road | 0.45 km | 0.39 km |

Each carriageway counts separately. In the Tseung Kwan O - Lam Tin Tunnel one bore runs from Lam Tin to Tseung Kwan O. The other runs towards Lam Tin and splits underground into two branches. Depths are authored, as in [Sha Tin](SHA_TIN_DISTRICT.md#tunnels).

## Terrain, water and buildings

The hills, water and coast are in the [terrain](SHA_TIN_DISTRICT.md#terrain) and [water and coast](SHA_TIN_DISTRICT.md#water-and-coast) tables shared with Sha Tin. High Island Reservoir is drawn at 43.2 m. Like the other reservoirs, its level comes from the game terrain, not from water records.

Building footprints and base and top heights are surveyed. The [Hong Kong Island](HONG_KONG_ISLAND.md) scenery now supplies the 164 Shau Kei Wan records visible across Lei Yue Mun. The Sai Kung importer also reserves the six Eastern Harbour Crossing links in Lam Tin before it fits buildings. It uses the road survey so the island importer can run afterwards. Trimming around the roads and water leaves 15,551 parts. The game generates the building fronts. Parks, courts and tracks follow CEDD outlines. Planting and all tree positions are authored.

The selector loads the street network and map outline. The first drive loads terrain and scenery, and the world streamer brings road collision, buildings, planting and lights in around the bus.

## Known limits

- Road heights are fitted to the terrain and eased. They are not surveyed.
- Roads run in deep cuttings in places. Tunnel linings show above the hill beside some mouths, up to 148 m in from the Lam Tin mouth (near x 6405, z -915) and 59 m in on On Yu Road (near x 7070, z -2840).
- The hill lanes are narrow and too steep for buses, in the game as in reality.
- The sea ends the district to the south and east, and the hills run out at the edge of the survey. [Tai Po](TAI_PO.md) carries on to the north.
- Road widths, lanes, signs, glazing, bridge structure and planting are authored.

## Rebuild

`Tools/import_sai_kung.py` bakes [sai-kung.json](../Data/sai-kung.json) and [sai-kung-scenery.json](../Data/sai-kung-scenery.json). It joins the finished Sha Tin roads, so it runs after the Sha Tin importer and before Tai Po and the terrain. See [the rebuild steps](SHA_TIN_DISTRICT.md#rebuild) for the order, the Python environment and the download tool.

```sh
python Tools/import_sai_kung.py --check
python Tools/test_districts.py
```

## Checks

The in-engine checks use Godot 4.6.2 .NET. Pass these arguments after `--`, for example `./run.command --headless --fixed-fps 60 --single-threaded-scene -- --sai-kung-check`.

| User argument | What it checks |
| --- | --- |
| `--sai-kung-check` | The counts and joins, grades, 413,085 lane and body samples with no missing pavement, obstruction or wall in a lane, 89 crossings (4.6 m of headroom required, 5.59 m measured), probes of the ramps, joins, former map edges, park over the highway bores, sea and High Island Reservoir, cab names and speed postings, and then every drive |
| `--sai-kung-drives --circuit=F1` | One drive. Use F1 to F4, `sai_kung_town`, `hkust`, `pak_tam_chung` or `pak_sha_wan` for the circuits, `westbound` or `links` for the Cross Bay Link and the town centre turns, and `tseung-kwan-o-tunnel`, `lam-tin`, `forks` or `on-yu` for the one-way runs |
| `--map-guides-check` | All 32 starts, 57 guided drives and six services, map switching, restart and resume |
| `--loading-check` | Cold launch, repeated input and a warm service switch |
| `--sha-tin-check`, `--route-check` and `--self-test` | The shared terrain and roads retain the older drives |
| `--sai-kung-review` | Captures in `evidence/sai-kung/` |

The bus drives itself (`Scripts/TestDriver.cs`). It keeps 1 m left of the centre line at up to 50 km/h. Before a bend it slows to a crawl and searches for a line that keeps every wheel on the paving and the body off the walls, so a bend that a bus cannot take shows up as a failure. Its map of the paving is checked first: it must cover every triangle of the district roads (`ANTILA_DISTRICT_PAVING_MAP_OK`).

A drive passes when it touches nothing and keeps all six wheels on road surfaces (the middle of a tyre may pass the edge by 10 cm, and on the painted streets of the older city the flat ground within the road counts), with at most 16 cm between a tyre and the surface, at most 3 cm while the body is off the floor and never off it for two physics steps of 1/30 s. A circuit also has to finish within 3 m of its start.

Run `./run.command --windowed --resolution 1440x900 -- --sai-kung-review` on a display that fits the window. Compare the picker with the [32-place mockup](tsuen-wan-district-picker/picker.html). The [20-place mockup](sai-kung-picker/picker.html) and [screenshot](sai-kung-picker/picker.png) show the earlier layout.
