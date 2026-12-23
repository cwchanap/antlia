# Tseung Kwan O and Hang Hau

At **Choose a drive**, select the Free drive card and press **F1** or **Shift+1** to leave Po Yap Road under the turquoise 將軍澳 footbridge. Follow the coast to Chiu Shun Road, turn onto Ngan O Road and return from Hang Hau via Po Ning Road and Po Shun Road. For a shorter loop, press **F2** to start under the orange 坑口 sign on Sheung Ning Road.

| Shortcut | Start | Destination and return | Round trip |
| --- | --- | --- | ---: |
| F1 or Shift+1 | Tseung Kwan O | Hang Hau, back via Po Shun Road | 4.60 km |
| F2 or Shift+2 | Hang Hau | Po Lam, back via Yan King Road and Po Ning Road | 3.48 km |
| F3 or Shift+3 | Tiu Keng Leng | LOHAS Park via Cross Bay Link, back via Wan Po Road | 7.36 km |
| F4 or Shift+4 | Po Lam | Sau Mau Ping via Tsui Lam, back through Shun Lee and Po Lam Road | 11.48 km |

Distances follow the horizontal road centrelines. Lane offset and steering affect the odometer. Press **M** for streets, then **Enter** for the outward and return legs. **Shift+M** opens the regional map. Close the map and stop the bus before changing circuits.

To explore without a guide, press **Space**, choose any of the four places on the bottom row and press **Enter**. In this mode, **R** resets the bus to its starting lane. On a guided circuit, **R** returns to the selected scheduled service. **Tab** returns to selection in either mode.

## Driving in from Kowloon

From Choi Hung, follow Lung Cheung Road onto Clear Water Bay Road and New Clear Water Bay Road. Take Shun Ching Street into Shun Lee, then use Shun Lee Tsuen Road, Shun King Street and Lee On Road to reach Shun On Road.

At the end of Shun On Road, turn **left** onto Sau Mau Ping Road. Follow Po Lam Road over the hill. To visit both town centres without changing buses, stay in free drive and use **M** to follow these streets.

1. Turn right onto Po Lam Road South, then left onto Haven of Hope Road. Turn right onto Ling Hong Road and join Po Shun Road.
2. Go around the roundabout at Po Ning Road to take Po Shun Road south. Continue onto Po Yap Road and look for the turquoise Tseung Kwan O sign.
3. Take Wan Po Road and Chiu Shun Road to Ngan O Road. Continue via Pui Shing Road onto Sheung Ning Road in Hang Hau.
4. To return, take Po Ning Road towards Po Lam Road North. Follow Po Fung Road to Po Hong Road, then head through Tsui Lam and Sau Mau Ping. The Shun Lee Tsuen Road flyovers lead back to New Clear Water Bay Road.

## Scope and limits

This first part of Sai Kung District covers the new town and the approach from Kowloon. The 845 additional road sections cover 86.9 km, including both carriageways where the survey records them separately. Of those, 633 are one-way and 212 are two-way. The new network meets the existing one at the Shun On Road junction. Use the F4 loop to see the connection in both directions.

The game includes the covered approach to Cross Bay Link, the tied arch over Junk Bay and the road to LOHAS Park. Sai Kung Town, the outer peninsula and the long tunnels into other districts remain outside this expansion.

The route checker found a round trip through each section in at least one direction. Some two-way streets lead to a one-way junction with no onward turn from that direction. The four guided circuits follow the surveyed directions and turns. In free drive the game does not enforce every turn restriction.

The expansion uses the same world, GPS, road streaming and offline import pipeline as [Sha Tin](SHA_TIN_DISTRICT.md). The menu reads street and shoreline data. The first drive adds terrain, pavement, parks, buildings and planting. The game loads nearby groups around the camera and bus and reuses the existing materials and audio.

## Source data

Map data © Hong Kong SAR Government, retrieved 19 December 2026 UTC under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The offline extracts retain source URLs, survey coordinates and hashes.

- The [road extract](../Data/tseung-kwan-o-source.json) uses the [Home Affairs Department boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0) and [Transport Department centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10). Sau Mau Ping Road and Po Lam Road provide the approach outside the boundary. The importer checks the signed itineraries and reachability against travel directions, 357 prohibited turns and the selected bus access records. It also checks 84 speed events on 62 sections. The F4 return uses 19 existing Kowloon sections in the game’s point order.
- The [building extract](../Data/tseung-kwan-o-building-source.json) uses 5,193 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0). Trimming outlines around roads and water gives 5,208 fitted parts.
- The [elevation extract](../Data/tseung-kwan-o-elevation-source.json) uses 85,959 controls from [CEDD basemap](https://ginfo.cedd.gov.hk/server/rest/services/Basemap/MapServer) layers 393 and 382. The eastern 32 m grid blends into the existing terrain.
- The [landscape extract](../Data/tseung-kwan-o-landscape.json) uses the same basemap for the coast (411), country parks (517), 56 public space outlines (409), 296 sports outlines (397) and nine footbridges (402). The map drops straight clipping edges. The water model omits small islands.

Road widths, grades, lane paint, tunnel interiors, bridge structure, signs, glazing and planting are stylised. Short paved shoulders give the rear wheels room at tight turns while keeping the surveyed road centrelines. The slope eases through the hairpin on Po Lam Road South so the long bus can follow the bend. The park above Tseung Lam Highway stays at the surface, with openings cut along the concrete walls at each portal. The entrance signs and the itineraries are authored for this prototype.

## Rebuild

From the repository root use the [geodata environment](../Tools/requirements-geodata.txt). The first command regenerates [roads and guides](../Data/tseung-kwan-o.json) and [scenery](../Data/tseung-kwan-o-scenery.json) from the four pinned extracts and the retained Kowloon connections. The other commands verify the results offline.

```sh
python Tools/import_tseung_kwan_o.py
python Tools/import_tseung_kwan_o.py --check
python Tools/test_tseung_kwan_o.py
python Tools/test_sha_tin_district.py
```

To replay the source checks, add `--td-dir /path/to/archives` to the import check with the pinned CENTERLINE, TURN, PERMIT, PROHIBITION, VEHICLE_RESTRICTION and SPEED_LIMIT KMZ files. Gameplay needs no network or Python.

## End-to-end acceptance

Use one desktop platform with Godot 4.6.2 .NET. Pass each check to the project launcher after `--`. For example, run `./run.command --headless --fixed-fps 60 --single-threaded-scene -- --tseung-kwan-o-check` for the road and driving checks.

| Check | Expected result |
| --- | --- |
| Desktop MCP | Click Free drive and Tseung Kwan O. Shift+1 starts on Po Yap Road. Accelerate, open M and Enter, and verify the complete route to Hang Hau and back. Return to selection, preview Hang Hau, launch F2 and verify Sheung Ning Road, camera switching and the regional overview. |
| Selector and visual parity | Compare the 16-place grid, selected location, plan view, heading, launch button and shortcut against the [interactive HTML mockup](tseung-kwan-o-picker/picker.html) and its 1440 × 900 screenshots. The four new places occupy the last row. The bilingual signs, route captions and bridge deck stay visible in the native captures. |
| `--tseung-kwan-o-check` | One retained junction, 155,176 lane and body samples with no missing pavement or obstruction, eight crossings with at least 4.6 m clearance, an open road through the old boundary, grade support on the four Shun Lee ramps, ground over both highway bores and beside their portals, Junk Bay water and bed, 50/70/80 km/h postings and 24 supported starting wheels. |
| Physical replays in the same check | All six wheels stay over road surfaces, with at most 16 cm between the tyre contact point and the surface at every physics tick. All four circuits finish within 3 m of their starting lanes. The circuits, westbound bridge and two turns linking the town centres to Po Lam finish without contact. |
| `--loading-check` and `--map-guides-check` | Po Lam loads from a cold menu, repeated input preserves the choice and a second service reuses the world. All 16 free starts, 39 guided drives and six services retain their maps and controls. |
| `--map-check`, `--map-buffer-check` and `--gps-check` | The map fits its labels and markers. Native GPS renders the itinerary and stop approaches. Maps refresh at twice the presentation size within the 512 MiB render buffer budget. |
| `--sha-tin-check`, `--sha-tin-district-check`, `--route-check` and `--self-test` | The shared terrain and roads retain the older drives. `--route-check` drives KMB 281 to its terminus. The full suite drives both districts, including the retained Shun Lee ramp and all four new circuits, and exits successfully. |

Use `--tseung-kwan-o-drives --circuit=F2` to replay one circuit. The other filters are F1, F3, F4, westbound and links. The links check drives the turns from Haven of Hope Road onto Ling Hong Road and from Po Fung Road onto Po Hong Road.

Run `./run.command --windowed --resolution 1440x900 -- --tseung-kwan-o-review` on a display for 34 selector, cab, itinerary, sign, underpass, bridge, hillside and aerial views. The review writes PNGs to `evidence/tseung-kwan-o/`. For comparison, open the HTML mockup at 1440 × 900 and use the arrow keys to cycle through the four previews. The reference captures are saved locally as `mock-F1.png` through `mock-F4.png`.
