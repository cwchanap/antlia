# Yau Tsim Mong, Kowloon City and Sham Shui Po

This package fills the gaps between the game's Kowloon and the government map in three districts: Yau Tsim Mong (with Tsim Sha Tsui), Kowloon City and Sham Shui Po. It adds the Transport Department (TD) centreline sections that the game did not already have, and the Lands Department buildings and recreation grounds there is room for beside the streets. What is left out is listed under [known limits](#known-limits). It has no new start points or guided circuits: drive into it from the streets the game already had.

| In the district tables | |
| --- | ---: |
| Road sections | 1,437 |
| Centreline length | 171.69 km |
| One-way / two-way sections | 1,153 / 284 |
| Bridge deck sections | 373 (74.85 km) |
| Tunnel sections | 19 (14.33 km) |
| Grade-separated crossings | 718 |
| Building parts | 261 |
| Park outlines | 145 |
| Planted trees | 2,358 |
| Bridge piers | 1,085 |

The [Hong Kong Island package](HONG_KONG_ISLAND.md) supplies the 40 shared sections around the Western Harbour Crossing. The Kowloon importer joins those sections at 17 points.

A section counts as already present when its route id is in the game, or 85% of its length lies within 6 m of a game road on the same TD level. The extract also follows a few roads out of the three districts, so that they lead somewhere: the Western Harbour Crossing to Connaught Road Central, Kwai Chung Road with Castle Peak Road, and Prince Edward Road East with Chuk Yuen Road.

## Sources

Map data © HKSAR Government, under the [CSDI terms](https://portal.csdi.gov.hk/csdi-webpage/doc/TNC) and [DATA.GOV.HK terms](https://data.gov.hk/en/terms-and-conditions). The extracts were retrieved on 25 December 2026 UTC. Their metadata keeps request URLs, times and response hashes. The importer refuses an extract whose SHA-256 differs from the pinned one.

| Extract | Content | SHA-256 |
| --- | --- | --- |
| [kowloon-districts-source.json](../Data/kowloon-districts-source.json) | [HAD district boundary](https://portal.csdi.gov.hk/server/rest/services/common/had_rcd_1634523272907_75218/MapServer/0), [TD centrelines](https://portal.csdi.gov.hk/server/rest/services/common/td_rcd_1638949160594_2844/FeatureServer/10) (1,480 sections), turns, access records and speed postings | `11d26ea115c8b3fcaa66d86edd67009c3164460db0a52f6d8a328c2d600925c0` |
| [kowloon-districts-building-source.json](../Data/kowloon-districts-building-source.json) | 366 active tower and podium records from the [Lands Department](https://portal.csdi.gov.hk/server/rest/services/common/landsd_rcd_1637211194312_35158/MapServer/0) | `a98543b91072350c9a66d1c6a3cc69c1d4c2ddbd1b194e4148242589e6adf09c` |
| [kowloon-districts-landscape-source.json](../Data/kowloon-districts-landscape-source.json) | 139 sites and 365 courts from CEDD basemap layers 409 and 397 | `754d40bb2f021884b5e64ebb0b3c42392d923adea864149fb69fa6f38cdd51fe` |

The TD route archives are the same edition that [Sha Tin](SHA_TIN_DISTRICT.md#sources) lists.

## Fitting a flat city

The older Kowloon streets lie on flat ground at height 0, so these roads are fitted around that ground rather than on terrain:

- Level roads lie 2 cm above the ground. Bridges and tunnels take their heights from the clearances they need.
- Where a road passes 4.5 m or more below a street, the street stays whole above it on a lid. Shallower than that, the two share one surface at street level.
- Where a road goes down through the ground, the table lists the opening to cut out of it and the retaining walls. A wall also guards the edge of a street that a cut takes away.
- Where a road runs through an existing building, the game cuts a passage through it, 9 m high so that the bus's chase camera stays under the ceiling. Below ground, and through older retaining walls, the passage takes only 5.2 m.
- A new ramp that would stand in the lanes of an older street is laid down on it, as far as grades allow, and the two meet at street level. Where that would put more than 100 m of flyover on the ground, the flyover stays up and its ramp stands in one lane of the older street instead, unless a bus route or a guided drive uses that lane or less than 2.6 m would be left to pass it. Where ramps beside or across one another would together leave less than 3.2 m, they are laid down at that spot. The Argyle Street flyovers instead stay up: their ramps come down between the two carriageways, over a 28 m turn from one to the other (TD_108032), which is therefore closed, left off the maps and without a lane arrow. Both carriageways keep at least 7 m. A road still keeps a bus's headroom over anything dug more than 25 cm below ground.
- The Lin Cheung Road ramp (TD_106822) meets West Kowloon Highway at deck level before climbing to a rounded crest. The [western drives](HONG_KONG_ISLAND.md#checks) take the double-decker over the ramp and measure the gap under each tyre against the 16 cm limit.
- A raised ramp has a barrier along every edge that no road joins, and its side reaches the ground until a bus fits under it.
- Two slip roads are drawn 4.6 m wide rather than 6.8 m, so that they keep clear of an older street's lane: a ramp onto Lin Cheung Road, and a fork from the sunk carriageway beside it. The Fat Kwong Street Flyover is drawn 6.4 m wide, so that a bus can pass it in Man Yue Street.

## Known limits

- Road heights, widths, tunnel depths and bridge structure are estimates or authored.
- Many flyovers are level junctions. The older city is one flat layer with little room for their ramps beside its streets. About 270 of the 840 places where TD has a road on a higher level cross another are level in the game, and 13.7 of the 75.6 km that TD places above ground lies at street level (24.3 km below 4 m).
- Ramps of the long flyovers stand in one lane of older streets over about 1.2 km, so a driver on the street steers around them.
- The Cheong Wan Road flyovers in Hung Hom and one East Kowloon Corridor ramp meet the roads they would pass over at street level, because they cannot clear them and still come down beside an older street.
- 105 of the 366 Lands Department records are not built. 96 lie mostly on the carriageway or 2.8 m footway that the game gives an older street, which leaves no piece of 30 m² or more, and two lie under new flyovers. The other seven stand on Kowloon Park's walk and gates, which the game keeps (the Hong Kong Scout Centre's two, Kowloon Mosque, Park Lane Shopper's Boulevard and three unnamed). The park's trees keep off the other buildings.
- Tunnels and underpasses that are too shallow to pass under a street run at street level there. Of the 20.6 km that TD places below ground, 2.6 km are at street level in the game, including the ends of ramps. The largest case is the west end of the Kai Tak Tunnel, where all four carriageways come up about 300 m early.
- Metropolis Drive inside the Hung Hom station podium (sections 104603 and 104639) and the ramp out of the Austin Road West underpass (260911) are left out, because the flat city cannot hold them.
- Trunk Road T2 and the Shing Fung Road underpass are left out: TD's data gives them no connection at either end.
- Beside some underpass mouths the cut takes part of the edge of an older street, so it is narrower there: up to about 2.6 m at Concorde Road and 2.5 m at Fat Kwong Street. A wall stands along the edge where the drop is more than 35 cm.
- Where roads are squeezed together they can overlap with a step of up to 36 cm. This includes the edge of a few older roads beside a new one, where the clearance checks allow a lip of up to 35 cm from a new road.
- A new street takes the place of park furniture that stood within 9 m of its centreline. Older street trees and walkers keep off its carriageway.
- Building fronts, trees and planting are authored. Turn and access restrictions are not enforced in free drive.

The game raises Jolt's body limit to 32,768 (`project.godot`) for the added road pieces.

## Rebuild

Use the Python environment from [the geodata requirements](../Tools/requirements-geodata.txt). Bake Sha Tin, Sai Kung and Hong Kong Island first, because these districts join their roads, and [Tsuen Wan](TSUEN_WAN_DISTRICT.md#rebuild) and the terrain after them. The importer works offline and takes about three minutes.

```sh
python Tools/import_kowloon_districts.py
```

Add `--check` to compare with the committed files without writing. `Tools/fetch_kowloon_survey.py --td-dir /path/to/archives` downloads the extracts again and needs a network. New extracts have new hashes, so review them and update the pinned values in `Tools/district_ground.py` before baking. `python Tools/test_districts.py` rebakes these tables from a clean copy, in the [full order](SHA_TIN_DISTRICT.md#rebuild), and compares them.

## Checks

```sh
./run.command --headless --fixed-fps 60 --single-threaded-scene -- --kowloon-districts-check
```

This checks the counts above, the joins with older streets, lane and body clearance, headroom at crossings and through building passages, that older streets over underpasses still have a floor, the tunnel bores and the openings in the city ground. The full `--self-test` runs it in the `shatin` shard.

Two older checks allow for these streets. Harbour bus clearance (`--harbour-clearance-check`) accepts a new ramp in one lane of an older street where a bus following the street can still get past it at one offset. The building roof check passes over a roof that a new street's passage reaches through.
