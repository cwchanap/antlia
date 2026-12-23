# Drivable vehicles

Free drive and every guided drive can be driven in a bus, minibus, taxi or private car. The services H1, H2 and H3 are driven in the bus. A guided drive starts in cab view in the bus and in chase view in the others.

On **Choose a drive**, select Free drive and click a chip in the **Vehicle** row, or press **`[` / `]`**. The pick lasts until you close the game, including across a service restart. From the other cards and while driving, `[` / `]` still start the Beacon Hill drives.

| Vehicle | Length x width | Top speed | 0 to 50 km/h | Modes |
| --- | --- | --- | --- | --- |
| Bus | 10.55 x 2.48 m | 70 km/h | about 8 s | Services, free drive |
| Minibus | 7.0 x 2.0 m | 80 km/h | about 6 s | Free drive; services are planned |
| Taxi | 4.5 x 1.7 m | 150 km/h | about 5 s | Free drive; a taxi shift is planned |
| Private car | 4.7 x 1.8 m | 180 km/h | about 4 s | Free drive |

These are authored game values, not measurements of real vehicles.

## Handling

Each vehicle has its own collision box, wheelbase and cameras. The minibus, taxi and car steer less sharply as speed rises, which caps lateral acceleration at 5, 7 and 8 m/s² so that a fast car stays controllable with a keyboard. The bus accelerates and steers as it did before there was a choice. All four use the same kinematic model, with no suspension, drivetrain or weight transfer. Signals measure from the nose of the vehicle being driven.

## Placeholders

The minibus, taxi and private car have no art or sound of their own yet:

- Each is the ambient taxi model stretched to the vehicle's size. The minibus and car are repainted and have the roof sign cut off.
- Their wheels do not turn. They have no doors, passengers, blinds or cockpit, and the cab view is a right-hand driver's eye point with the model hidden.
- All use the bus engine recording at a different pitch. Only the bus has an air brake sound.

## Changing a vehicle

`Scripts/VehicleProfile.cs` is the table. To use a finished model, set `Model` to its GLB name in `Assets/Models/` and remove `Paint` and `TrimAbove`. The model is scaled to `Body`, and nodes named `Wheel_*` turn at `WheelRadius`. `EngineAudio` names the looping WAV in `Assets/Audio/`. Only the `bus` model is treated as a coach with doors, seats, blinds and a cockpit.

## Checks

```sh
./run.command --headless -- --vehicle-check   # also part of --self-test
./run.command -- --vehicle-capture            # PNGs in evidence/vehicles/
```

The check covers each vehicle's speed, braking and steering curves, the picker keys and chips, the collision box and model, a short drive without contact, the chase and cab cameras, stop-line distance, and the bus's doors, seats and blinds after switching back.
