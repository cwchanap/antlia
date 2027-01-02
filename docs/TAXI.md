# Taxi shifts

A shift is five fares. Passengers wait at one of the 36 free drive starting points and ask to be driven to another. There is no route to follow and no time limit.

## Playing a shift

Choose **Start**, **Taxi**, pick the starting point where the first passenger waits, and press **Start shift** or **Enter**.

1. The yellow **PICK UP** card shows how far the passenger is and which way. Stop beside them and press **E**. They walk to the taxi, which is held until they are in.
2. The card turns green and reads **DROP OFF**. The meter runs in the corner. Drive there, stop and press **E**.
3. The fare is settled as the door opens. The next passenger waits at the nearest other starting point, at least 800 m away, so there is a short unpaid drive to them.

A stop counts within 14 m of the starting point, facing either way. The arrow on the card points straight at the target, not along the roads, so a fare across water (the harbour or Tolo Harbour) needs the **M** map to find the way round. The target is also pinned on the corner GPS and the local map (at the edge when further away) and on the **Shift+M** overview.

The fifth drop-off ends the shift with its results. **Tab** or **End shift** on the pause menu ends it early and reports the completed fares. **R** starts a new shift from the same starting point. The guided drive shortcuts are off during a shift.

## Fares and tips

The meter uses the [Hong Kong urban taxi fare](https://www.info.gov.hk/gia/general/202407/13/P2024071200504.htm) from 14 July 2024, by distance actually driven with the passenger aboard: HK$29 for the first 2 km, then HK$2.10 for each 200 m until the fare reaches HK$102.50 and HK$1.40 for each 200 m after that. Waiting time, tunnel tolls and surcharges are left out.

A ride with no speeding, contact or red light earns a 10% tip.

A destination is at least 800 m away in a straight line. It is one of up to four places within 6 km, or of the two nearest where a place is remote, and never back to where the previous passenger got out.

The results screen shows the money earned and fares completed, with one station per fare. Picking a station shows that fare's places, meter, tip, time, distance and offences. **S** opens the [stats board](ROUTES.md#stats-board) on its Taxi tab. Each fare is saved there as it is paid, so ending the shift early keeps the fares already paid.

## Code

`Scripts/Main.Taxi.cs` holds the shift: the fare record (`TaxiFare`), the meter, destinations, pick-up and drop-off. `Scripts/Hud.Taxi.cs` draws the starting point picker, the fare card, the meter and the map pin. A shift is an off-service drive in the taxi profile (see [vehicles](VEHICLES.md)), so it uses the same streaming, camera and trip counters as free drive.

The passenger is one of the street pedestrian figures. The taxi itself is still a [placeholder model](VEHICLES.md#placeholders) with no doors or sounds of its own.

## Checks

```sh
./run.command --headless --fixed-fps 60 -- --taxi-check   # also part of --self-test
./run.command -- --ui-capture                             # includes the taxi screens, evidence/ui/taxi*.png
```

The check covers the fare table, tips and destinations, then plays a shift in the engine: the menu, the passenger at the kerb, pick-up, a physical drive with the meter running, a refused drop-off while moving, the fare record, the lost tip after speeding, all five fares, the results, the saved fares, restart, early end and leaving for a bus service. The taxi is moved to each pick-up and drop-off, and longer distances are added to the odometer rather than driven.
