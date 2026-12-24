# Kowloon infill

Start these guided drives from the Free drive screen or while stopped. Press **M** for nearby streets, then **Enter** for the route and its direction arrows. **Shift+M** opens the Hong Kong overview. After closing the map, press **R** to return to the selected service.

| Key | Drive | Distance | Added roads |
| --- | --- | ---: | ---: |
| **8** | West Kowloon Station approach via Canton Road, Wui Cheung Road and Wui Man Road to Jordan Road | 0.70 km | 7 |
| **9** | Wong Tai Sin to the Tsz Wan Shan North frontage via Diamond Hill and Wan Wah Street | 1.92 km | 1 |
| **0** | Kai Tak to Kowloon Bay via Shing Kai Road, Kai Shing Street, Kai Wah Street and the commercial streets near MegaBox | 2.91 km | 99 |
| **-** | Choi Hung to Choi Wan and Choi Ha Road via New Clear Water Bay Road | 3.29 km | 27 |

The West Kowloon drive opens the station's east frontage on ground already in the map. The approach follows the signed inbound traffic pattern through Wui Cheung Road and the bus-only lane on Wui Man Road. [Transport Department station access](https://www.td.gov.hk/en/transport_in_hong_kong/land_based_cross_boundary_transport/access_to_hong_kong_west_kowloon_station/) · [Selected West Kowloon roads](../Tools/west_kowloon_gap_roads.py)

The Tsz Wan Shan drive passes the public layby at the North transport interchange and finishes about 70 m west on Tsz Wan Shan Road. The added westbound Lung Cheung Road section closes a separate 527 m gap between two existing sections. Lands Department elevation samples rise from roughly 26 mPD in Wong Tai Sin to 122–125 mPD at the North terminus. The driving surface uses the prototype's flat grade through this area. The covered terminal interior still needs openings in the existing building geometry. [Transport Department layby route](https://h2-app-rr.hkemobility.gov.hk/ris_page/get_gmb_detail.php?lang=EN&route_id=2003504) · [Official minibus route geometry](https://data.gov.hk/en-data/dataset/hk-td-sm_7-real-time-arrival-data-of-gmb/resource/3b1e2d12-548e-4942-a940-13012a9aab45) · [Official terminus plan](https://www.taco.gov.hk/t/tc_chi/legislation/files/C034_TszWanShanNorthBT.pdf) · [Selected Tsz Wan Shan roads](../Tools/tsz_wan_shan_roads.py)

The Kai Tak entrance ties into the existing Shing Kai Road network and reaches Wang Kwong Road, Sheung Yuet Road, Wang Chiu Road, Hoi Bun Road and the connections back to Kwun Tong Road. The independent signed return across the commercial area starts on Kwun Tong Road, about 72 m from the outward finish. Named building records include MegaBox and Enterprise Square Five. [Transport Department Kai Tak traffic notice](https://www.td.gov.hk/en/traffic_notices/index_id_89925.html) · [Kowloon Bay bus routeing](https://www.td.gov.hk/en/traffic_notices/index_id_84438.html) · [Selected commercial roads](../Tools/kowloon_bay_roads.py) · [Commercial building extract](../Data/kowloon-bay-buildings-source.geojson)

The residential drive uses New Clear Water Bay Road, Choi Hing Road, Choi Wing Road, Choi Ha Road and Choi Wan Road. Surveyed ground levels along the approach range from around 7 to 46 mPD. The release keeps the existing flat driving surface. The Transport Department archive records a public-light-bus restriction on one signed section. The simulated vehicle is a 10.7 m double-decker. [Selected upper Kwun Tong roads](../Tools/kwun_tong_north_roads.py) · [Residential building extract](../Data/upper-kwun-tong-buildings-source.geojson)

## Government data and game geometry

The compiler appends 134 level-zero Transport Department centreline sections and four signed itineraries. It keeps the previous 7,718 sections, 22 drives, shorelines and terrain inventory, and triangulates the added carriageways on the existing playable ground. Carriageway widths and lane markings are authored for the game. The two Lands Department extracts yield 807 modeled building parts from 637 records, fitted around existing footprints, road shoulders and public space. The 92 existing public spaces keep their geometry. [Road Network 2nd Generation](https://data.gov.hk/en-data/dataset/hk-td-tis_15-road-network-v2) · [Lands Department Buildings](https://data.gov.hk/en-data/dataset/hk-landsd-openmap-landsd-building)

The 19 November 2026 WGS84 centreline archive SHA-256 is `ebdc7052bbd07fbc3f6f068012ba8354e62c9f3c21c080d6cd43f334b1169adf`. The TURN archive SHA-256 is `b6911192e9cfc9c719ec317d3a5c2a7e6db01fc27d751af952546203ac7a9bc4`.

The checked northwest itineraries use existing mapped roads to bypass three prohibited turns in the original route snapshots. **B** covers 5.573 km to Kwai Chung, **U** covers 3.644 km to Tsuen Wan, and **O** covers 8.386 km to Sham Tseng. The launches and destinations match the original drives. Press **Shift+M** to see the active itinerary on the Hong Kong overview. The infill compiler publishes the signed itinerary file alongside its historical harbour snapshot and checks both during replay. [Transport Department TURN archive](https://static.data.gov.hk/td/road-network-v2/TURN.kmz) · [Signed northwest routes](../Data/northwest-drive-routes.json)

**N** follows a 3.495 km legal-direction route from Sham Shui Po through Cheung Sha Wan to Lai Chi Kok, keeping both original endpoints. The compiler compares the retained centreline samples with the Transport Department’s native vertex order for all 46 sections before checking one-way directions and turns. [Native direction survey](../Data/northwest-drive-road-directions.json)

The infill HUD shows the bus's measured speed and displays the speed limit for its current road when covered by the reviewed data. Parts of the Choi Wan drive carry a 70 km/h limit. [Transport Department speed-limit archive](https://static.data.gov.hk/td/road-network-v2/SPEED_LIMIT.kmz)

## Rebuild and verify

Run the rebuild from this checkout with the pinned centreline and turn archives. To replay the upgrade in an isolated copy, seed its three `cross-harbour` data files and `east-kowloon-open-spaces.json` from the Town Centre predecessor at `f234b9d`. Keep this release's tools and Lands Department source extracts in that copy. Compile the buildings before refreshing recreation metadata. [Town Centre rebuild](KWUN_TONG_EXPANSION.md#rebuild-the-town-centre-edition)

```sh
.venv-geodata/bin/python Tools/import_kowloon_infill.py /path/to/CENTERLINE.kmz --turn-archive /path/to/TURN.kmz
.venv-geodata/bin/python Tools/import_buildings.py --kowloon-infill kowloon-bay-buildings-source.geojson upper-kwun-tong-buildings-source.geojson
.venv-geodata/bin/python Tools/import_east_open_spaces.py
.venv-geodata/bin/python Tools/import_wong_tai_sin_relief.py
.venv-geodata/bin/python Tools/import_kowloon_infill.py /path/to/CENTERLINE.kmz --turn-archive /path/to/TURN.kmz --check
.venv-geodata/bin/python Tools/check_kowloon_infill_turn_clearance.py
```

Run the harbour exporter through Blender MCP using the Town Centre workflow. Run `Tools/model_government_buildings.py` in the same way with `KOWLOON_INFILL=True` to export the new building source asset and editable scene. Then pack the building chunks, reimport and bake the terrain masks.

```sh
python3 Tools/split_building_chunks.py
./run.command --headless --editor --import --quit
./run.command --headless -- --bake-terrain
./run.command --headless --editor --import --quit
./run.command --headless --disable-render-loop --fixed-fps 60 -- --kowloon-infill-check
./run.command --headless --disable-render-loop --fixed-fps 60 -- --northwest-drive-routes-check
./run.command --headless -- --terrain-mask-check
python3 Tools/export_runtime_harbour.py --check
python3 Tools/split_building_chunks.py --check
```

The official replay checked 11,085 turn records. Godot accepted all four shortcuts, checked 231 lane-support points and 138 full bus-envelope positions, then drove all four itineraries without contacts. Separate half-metre swept-footprint checks found a paved turning line around the Choi Ha Road bend and both Hoi Bun Road bends. The in-game guide shows the signed road centrelines. The review captures and check logs are in `evidence/kowloon-infill-review-2026-12-01/`.

Data © HKSAR Government / Transport Department / Lands Department / Civil Engineering and Development Department / Leisure and Cultural Services Department. [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions) · [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC)
