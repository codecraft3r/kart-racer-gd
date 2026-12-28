# PAIN TAXI cab meshes

The game loads the six compressed Godot meshes in `assets/coachworks`. Python runs only when editing the models. Use Python 3.10 or later and Godot 4.6 .NET. From the repository root, rebuild all six with

```powershell
python tools/coachworks/fleet.py --godot $Godot
```

Set `$Godot` to the console executable. Add one or more model names after the command for a partial bake. The order in `FLEET` matches the saved vehicle number.

| Option | Mesh | Fleet number |
| --- | --- | --- |
| 0 | neon | 07 |
| 1 | city | 12 |
| 2 | sport | 23 |
| 3 | future | 88 |
| 4 | luxury | 55 |
| 5 | crown | 61 |

## Mesh contract

- Model in metres with +Z forward and Y up. The compiler shifts ground level down by 0.21 m to match the kart origin. Keep the ride height, axle data and roof mount in sync.
- The intact body has one opaque surface. UV.x selects the material role and UV.y selects the part. A second index buffer drops distant details while keeping the same vertex data, material and damage state.
- Body group 0 stays attached. Groups 1 through 7 are the front and rear bumpers, hood, trunk, two doors and roof sign. Groups 8 through 11 are the front, back and side glass. Each group has a pivot and local mesh stored as metadata.
- Engine parts use groups 12 through 14. Tires use flags 15 through 17 with wheel material roles 9 through 11. Armor uses 18, 19 and 24. Groups 20 through 23 are the rolling wheels. Keep these IDs consistent in the generator, CabFinish.cs and coachwork.gdshader.
- Group 25 is the neon cabriolet's baked seated driver. The shader hides it while a handheld `DriverRig` is visible for Gun-Out, braking, Street Stance, return or knockdown, then restores it on Driving so the same driver is never shown twice.
- CabDamage accumulates impact stress and four dent amounts. The shader hides torn parts. CabDebris animates at most six pooled pieces per car. A fitted roof accessory has its own shared mesh and replaces the stock sign during a break.
- Engine, tire and armor upgrades cost 30, 70 and 130 Scrap per track. They stay with the selected cab in a local profile. Network sessions use stock stats. All peers must run the same build.

## Hinged doors

The door failure stages follow [Go3D's Component Based Car Destruction System](https://godotengine.org/asset-library/asset/1013) ([MIT notice](../../docs/third-party/go3d-car-damage.txt)). The Godot 4.6 implementation uses the game's existing C# impact and repair paths.

- Each side accumulates stress independently. At 50 the latch gives way. At 100 the hinge breaks and the door takes its current angle and angular velocity into the debris pool. A sufficiently hard impact can go straight to detachment.
- The generator stores the front seam as `door_mount` (absolute X, forward Z) on each model. The shader rotates the skin, inner lining, pull and mirror around that seam. The cab keeps its existing collision body. Loose doors do not collide independently.
- The host replicates the loose and missing panel masks, including on late join. Each peer animates the loose hinges locally using speed and cornering forces. Reduced Motion holds a loose door ajar. Repairs and vehicle changes clear both hinges.

## Verification

After rebuilding the project, exercise damage, upgrades and repairs with

```powershell
pwsh -File tools/dev.ps1 build
pwsh -File tools/dev.ps1 test -Smoke fleet_damage,fleet_collision,cab_upgrades,first_upgrade,panel_service
pwsh -File tools/test_multiplayer_local.ps1 -Godot $Godot
```

To inspect actual body panels, doors, undercarriage and viewing angles, render the staged downtown lookbook with

```powershell
& $Godot --path . --resolution 1280x720 --fixed-fps 60 --audio-driver Dummy --script res://tools/cab_lookbook.gd -- --fleet
```

The captures go under `artifacts/visual/captures/cabs`. Replace `--fleet` with `--park` to compare whole-scene draw counts for seven, three and zero visible cars in the same view.
