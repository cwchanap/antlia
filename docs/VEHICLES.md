# Drivable vehicles

Free drive and every guided drive can be driven in a bus, minibus, taxi or private car. The [bus route services](ROUTES.md) are always driven in the bus. A guided drive starts in cab view in the bus and in chase view in the others.

On the **Free drive** screen, click one of the four vehicle drawings (each with its name and top speed), or press **`[` / `]`**. The pick lasts until you close the game, including across a service restart. `[` / `]` start the Beacon Hill drives only from a drive while stopped; on the route list they do nothing. While the route search box has focus they are typed as text.

| Vehicle | Length x width | Top speed | 0 to 50 km/h | Modes |
| --- | --- | --- | --- | --- |
| Bus | 10.55 x 2.48 m | 70 km/h | about 8 s | Services, free drive |
| Minibus | 7.0 x 2.0 m | 80 km/h | about 6 s | Free drive; services are planned |
| Taxi | 4.5 x 1.7 m | 150 km/h | about 5 s | Free drive; a taxi shift is planned |
| Private car | 4.7 x 1.8 m | 180 km/h | about 4 s | Free drive |

These are authored game values, not measurements of real vehicles.

## Handling

Each vehicle has its own collision box, wheelbase and cameras. The minibus, taxi and car steer less sharply as speed rises, which caps lateral acceleration at 5, 7 and 8 m/s² so that a fast car stays controllable with a keyboard. The bus accelerates and steers as it did before there was a choice. All four use the same kinematic model, with no suspension, drivetrain or weight transfer. Signals measure from the nose of the vehicle being driven, and all four [ride over a low road edge](ROUTES.md#how-a-route-is-laid-out) instead of stopping against it.

## Placeholders

The minibus, taxi and private car have no 3D model or sound of their own yet:

- Each is the ambient taxi model stretched to the vehicle's size. The minibus and car are repainted and have the roof sign cut off.
- Their wheels do not turn. They have no doors, passengers, blinds or cockpit, and the cab view is a right-hand driver's eye point with the model hidden.
- All use the bus engine recording at a different pitch. Only the bus has an air brake sound.

## Changing a vehicle

`Scripts/VehicleProfile.cs` is the table. `EngineAudio` names the looping WAV in `Assets/Audio/`. The menus and HUD draw each vehicle from `Assets/Icons/vehicles/`, made for this project; `UiKit.Art` picks the file.

The three stand-ins are marked `Placeholder`. Only those are stretched to `Body`, repainted with `Paint` and cut down by `TrimAbove`. A finished model is loaded at its own size, as the bus is, so deliver it as a GLB in `Assets/Models/`:

- in metres, built to the profile's `Body` size, which stays the collision box and places the nose for signals;
- standing on the ground at the origin, centred on it, nose towards -Z (Godot axes);
- with turning wheels as separate `Wheel_*` nodes whose origins are on their axles. They turn about X at `WheelRadius`.

Then set `Model` to the GLB's name and remove `Placeholder`, `Paint` and `TrimAbove`. Nothing rescales or trims it, so mirrors may stick out past `Body`.

Two flags turn on features, and only the bus sets them:

- `Doors` allows **E** and animates the model's `Door_*` mesh nodes like the bus's plug doors: 18 cm out towards -X, then 55 cm along Z (backwards if the name contains `_L`, otherwise forwards).
- `Cockpit` shows the fitted cab interior, which is built to the bus's dimensions, and starts guided drives in cab view.

The blinds, seats, lamps and air brake sound belong to the `bus` model.

## Checks

```sh
./run.command --headless -- --vehicle-check   # also part of --self-test
./run.command -- --vehicle-capture            # PNGs in evidence/vehicles/
```

The check covers each vehicle's speed, braking and steering curves, the picker keys and tiles, the collision box and model (a placeholder must fill its box), a short drive without contact, the chase and cab cameras, stop-line distance, and the bus's doors, seats and blinds after switching back. The route checks add the picker on the Free drive screen (`--route-data-check`, which needs no binary assets) and drive each vehicle over a low road edge (`--route-check`).

It also drives the private car at full throttle down the Ma On Shan Bypass, which climbs 44 m at up to 7.7% to a crest and drops again. On every physics tick the car must be on the floor, free of contact, within 2.5 m of the centreline and no more than 7 m further from the chase camera than at rest. It must get within 4 km/h of its 180 km/h top speed.
