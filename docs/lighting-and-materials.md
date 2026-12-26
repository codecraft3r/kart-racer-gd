# PAIN TAXI lighting and materials

The game uses Godot 4.6.3 .NET with the OpenGL Compatibility renderer. Both game scenes, the menu cab and the showroom use ACES. Gameplay keeps the original neon palettes, pixel presets and native-resolution HUD.

## Light and weather

The positive Z axis of `RaceSun` points toward the sun in each scene. `TaxiMode.ApplyShiftAtmosphere` publishes this direction and the weather index in `ptx_sky`. The disc, road glint, cab finish, buildings, trees and water read this direction through `assets/shader/daylight.gdshaderinc`. Changes to the sun angle also need a matching palm projection in `world/BoulevardLighting.cs`.

| Shift | Key energy | Shadow blur | City fog density | Exposure | Glow threshold |
| --- | ---: | ---: | ---: | ---: | ---: |
| Dusk | 0.76 | 1.45 | 0.0022 | 1.04 | 0.89 |
| Midnight | 0.56 | 1.60 | 0.0044 | 0.92 | 0.78 |
| Rain | 0.38 | 2.00 | 0.0070 | 0.90 | 0.78 |
| Lockdown | 0.70 | 1.45 | 0.0038 | 1.00 | 0.78 |

Vancouver scales fog density by 0.12 for the longer sight lines. The active renderer uses distance fog with sun scattering, filtered directional shadows, and a baked palm shadow that widens toward the crown. Flags and leaves use thin-sheet backlighting. These are real-time approximations of volumetric scattering, contact-hardening shadows and subsurface transport. See the [Godot renderer feature comparison](https://docs.godotengine.org/en/4.6/tutorials/rendering/renderers.html).

## Matsynth surface data

The game loads 13 baked tiles from `assets/shader/matsynth/`. Only the offline baker needs Rust. [Matsynth at 43de6b6](https://github.com/xirtus/Matsynth/tree/43de6b6ff9ce85756360b4a750c2d28e41ec39f0) is an unmodified [MPL-2.0 dependency](https://github.com/xirtus/Matsynth/blob/43de6b6ff9ce85756360b4a750c2d28e41ec39f0/LICENSE). Its presets include calibrations fitted to CC0 Poly Haven scans. No reference scans or Rust binaries are required at runtime.

From the repository root with Rust 1.95 or newer, regenerate the tiles and compare the saved pixels to a fresh bake with

```sh
cargo run --release --locked --manifest-path tools/matsynth/Cargo.toml
cargo run --release --locked --manifest-path tools/matsynth/Cargo.toml -- --check
```

On Windows with MinGW, use `cargo +stable-x86_64-pc-windows-gnu` in both commands if the default toolchain lacks Visual Studio C++ build tools. Check on the baking toolchain. Reimport in Godot after regeneration. Keep the matching PNG and `.import` files together. They use lossless linear data and mipmaps with automatic normal compression and alpha border correction disabled.

### Material assignments

`world/SurfaceDetail.cs` sets the tile and its inverse width once per material. Godot shares loaded resources. The seed is 1337. Bark, steel, clearcoat and canvas use 256 by 256 pixels. The other tiles use 512 by 512.

| Surface | Matsynth source | Mapping |
| --- | --- | --- |
| City streets and intersections | `worn_asphalt` | 2 m tile with coarse aggregate |
| Highway | `asphalt_01` | 2.08 m tile with fine aggregate, continuous across chunks |
| Vancouver streets | `asphalt_03` | 2.05 m tile with intermediate wear |
| Pavements and shoulders | `Concrete` | Broom finish over procedural slabs |
| City buildings and skyline | `white_stucco` | Wall coordinates and local tower grid, masked at windows |
| Vancouver buildings and service entrances | `worn_plaster_wall` | Dominant wall axis, horizontal projection on roofs |
| Sand, parkland and palms | `sand_01`, `grass_ground`, `tree_bark_03` | Ground projection or cylindrical trunk UVs |
| Boardwalk and piers | `Floorboard` | Weathered grain with ten 18 cm boards per tile |
| Barriers and repair bays | `BrushedSteel` | Longitudinal brushed finish under the luminous stripes |
| Cab options, previews and traffic | `Tile` glaze | The smooth coating response follows the body in local coordinates |
| Flags, tourist outfits and rider clothing | `canvas` | Material tags isolate fabric. The weave follows the undeformed mesh |

The road generator keeps each preset's finish and calibration, using Matsynth's asphalt binder with 12 to 22 mm aggregate. Tileable noise adds wear to height, colour and roughness. The baker cuts board joints into the height field before generating normals. Solid and cloth samples crossfade across the last 16 percent of the tile in each direction. The weave and clearcoat patterns are enlarged for readability at game scale.

### One linear lookup

| Channels | Contents |
| --- | --- |
| R, G | Normal components encoded around 0.5. The second axis follows increasing V, so a road projects along positive Z |
| B | Centred roughness variation with local relief and occlusion contributions |
| A | Relative linear albedo luminance multiplied by height-derived horizon occlusion. The neutral value is 0.75 |

`assets/shader/surface_detail.gdshaderinc` decodes this data in one texture lookup. Each shader uses the channels that fit its finish, retaining the original palette and cosmetic tints. Packing brightness and occlusion together means they cannot be adjusted independently at runtime. Unshaded surfaces use the result in their own lighting calculation. Rain fills pores, softens normals and flattens tonal variation. The existing water film, analytic roadway reflections and planar coast reflections are independent.

## Coast

`world/WaterReflection.cs` mirrors the active camera across the sea level. Layer 20 contains the scenery visible to that camera. Keep water, wet sand, the HUD and the full-screen grade out of this layer. The 320-pixel-wide viewport follows the window aspect ratio and is shared by the visible receivers. The mirror refreshes at approximately 30 Hz on steady runs and sooner on sharp turns or sudden camera movement. Surface waves run every frame.

The city uses the camera footprint, Vancouver indexes the shore in 32 m cells, and the highway follows the repeating marina. Fast mode and inland views use sky reflections. The harbor shader blends reflection with deep water using view angle. The sloping beach adds a wet film, foam and procedural sun caustics limited to the shallows at dusk. Reduced Motion freezes the water and pennant movement.

## Verification

After a C# change, run `pwsh -File tools/dev.ps1 build` once, then `pwsh -File tools/dev.ps1 test`. The focused set is `pwsh -File tools/dev.ps1 test -Smoke harbor_visual,vancouver_map,vancouver_route_scratch,waterfront_repeat,endless_road_play_path`. Run `tests/harbor_visual_smoke_test.gd` with a graphical Godot process as well to check the mirror binding, render layers and actual instance placement.
