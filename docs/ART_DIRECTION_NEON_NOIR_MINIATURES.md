# Neon Noir Miniatures — PAIN TAXI art direction

This is the working style guide for the current visual pass. It describes the target
look, the ownership boundaries used by the parallel agents, and the reusable techniques
that future passes should preserve.

## Visual thesis

PAIN TAXI is a low-poly miniature of a neon-lit Art Deco waterfront at dusk. The
silhouette stays readable like an arcade toy set. Material depth comes from layered
color, selective emission and small procedural surface cues rather than dense meshes or
photorealistic textures.

- **Dusk** is apricot and vermilion on the horizon, violet through the cloud banks and
  midnight blue overhead. The opening straight looks toward the low sun.
- **Midnight** lowers the key light and leans the shadows toward deep indigo. Cyan and
  magenta mark shop edges and curb seams. Amber windows remain the human warmth in the
  frame.
- **Rain** cools and thickens the distance, produces broader puddles and keeps dry tire
  lanes readable. Reflections break into vertical neon strokes.
- **Lockdown** shifts the accents toward crimson while keeping the road and the taxi
  legible. Red is reserved for urgency, not as a general ambient color.

The contrast rule is simple: **indigo and ink carry the large areas, cream and amber
carry the places people would gather, and cyan/magenta are the sharp selected edges.**
Neon should never turn a full facade into a white slab.

## Shared material language

| Surface | Read | Technique in this repository |
| --- | --- | --- |
| City blocks and hotels | pastel stucco, stepped Art Deco massing, warm glass, thin neon trim | procedural vertex-coloured meshes in world/, one shared assets/shader/facade_finish.gdshader, one MultiMesh batch per variant |
| Wet road | dark aggregate, glossy puddle pockets, dry tire lanes and broken mirrored color | assets/shader/wet_surface.gdshaderinc on top of a baked 512² street-light map from world/BoulevardLighting.cs |
| Sidewalk and plaza | cool damp stone with restrained lamp pools and inlaid seams | assets/shader/sidewalk.gdshader, atmosphere weather hook |
| Taxi | glossy painted panels, sweeping horizon reflections, chrome, cool glass and crisp lamp roles | assets/shader/coachwork.gdshader using baked UV role IDs, contact glow in cab_contact.gdshader, topper in cab_sign.gdshader |
| Sky and distance | layered painted clouds, a low sun or moon, violet/indigo fog | assets/shader/dusk.gdshader plus atmosphere grading in modes/TaxiMode.cs |
| Post framing | soft highlight shoulder, restrained grain/dither, cool shadow grade and vignette | assets/shader/retropostprocessing.gdshader; pixel size remains a user setting |

## Geometry conventions

- Studio geometry is authored at native metres around a local origin. City kit variants
  are single-surface vertex-coloured meshes. Do not add per-building nodes or materials
  for fine trim.
- world/KitBrush.cs writes explicit outward normals for walls, boxes and prisms. The
  facade shader uses those normals for a fixed cool key/fill and a wet grazing sheen.
  Keep new primitive helpers consistent with that contract.
- City kit floor plates stay inside their existing collision footprints. Taller variants
  step inward above a broad podium. CityBlockKit.TiersFor, TierSpec, AddTerrace and
  RoofFor are the source of truth for massing and rooftop-prop anchors.
- Coastal hero hotels and beach props normally keep one unshaded surface per variant.
  Signage is built from geometry (the 5x7 pixel glyphs in CityBlockKit) so it remains
  crisp without font atlas dependencies.
- Animated ambience should use vertex shaders, MultiMeshes or visibility ranges before
  adding per-frame C# loops or nodes. Reduced-motion settings must freeze decorative
  motion while gameplay and readability remain intact.

## Performance budgets and evidence

The six-rival compatibility-renderer baseline immediately before the current wave was:

- 59.83 fps average at 1280x720, 16.68 ms mean frame time, 17.67 ms p95.
- 7.14 ms average reported GPU time, 3.78 ms render CPU.
- 237 average draw calls, 2044 rendered objects, 1497 nodes.
- About 20.7 KB/s managed allocation in the steady-state benchmark.

The city conversion replaced dozens of imported scene nodes with 12 kit MultiMeshes plus
5 rooftop-prop MultiMeshes while preserving the same 76 building and 36 prop counts.
New effects should be measured against this baseline under matching resolution, weather,
seed and rival counts. Do not compare captures taken while another heavy render is running.

## Owned verification tools

- tools/coastal_gallery.gd: fixed cameras for all four shift atmospheres, including
  rear and front taxi views.
- tools/city_gallery.gd: aerial, block, street and coastal chase views of the city.
- tools/kit_studio.gd: staged studio views for every city kit and rooftop-prop mesh.
- tools/city_probe.gd: counts batch instances, verifies roof anchors and checks
  collider overlap.
- tests/road_generation_smoke_test.gd, tests/harbor_visual_smoke_test.gd,
  tests/ui_shell_smoke_test.gd, plus the full tests/*smoke_test.gd suite.
- perf/PerfBenchmark.cs: real rendered benchmark with six rivals.

## Working rules for agents

Workers get a separate git worktree and an exclusive file list. Keep shared integration
files with the orchestrator. A worker may run builds/tests in its own tree; the parent
inspects the diff, cherry-picks only owned files, rebuilds, captures the integrated game
and compares against the baseline. No new runtime dependency is accepted unless it is
already in the repository and gl_compatibility-safe.


## Downtown Vancouver open-world extension

The shipped gameplay scene is now downtown_vancouver.tscn. It keeps the visual
language above and applies it to a 1:1 metric street and shoreline layout
compiled from OpenStreetMap. The 12 native CityBlockKit variants remain at
scale 1.0, so building widths and heights stay consistent with the art bible.

- Use tools/build_vancouver_map.py and tools/geodata for the reproducible map
  compile. Treat assets/maps/downtown_vancouver.json as the source of truth for
  roads, graph junctions, placements, landmark coordinates and repair bays.
- Godot measures a MultiMesh visibility range against its AABB. The Vancouver
  map therefore pairs each 384 m cell of detailed CityBlock batches with a
  matching cheap proxy-box cell, swapping both at 420 m. Do not apply a global
  far proxy to near-detailed instances or the proxy boxes appear in the
  foreground.
- VisibilityRangeFadeMode.Self was rejected in measurement: it cost twelve
  extra draws and about 1.2 ms GPU while the swap sat beyond the fog.
- Keep the OSM road ribbon triangles front-facing in Godot winding. The wet
  vancouver_road shader shares wet_surface.gdshaderinc and the baked
  BoulevardLighting map; its normal-based top mask requires unflipped normals.
- Amber window bases in CityBlockKit carry vertex alpha below 1.0. KitBrush
  preserves that alpha and facade_finish turns it into a warm pane lift. Every
  other trim stays at alpha 1.0 so stucco does not glow.
- Dusk cloud sampling uses a softer mip and broader spatial scale so clouds sit
  behind the skyline/HUD as painted bands instead of noisy marbling.
- A RepairShop expects its local +Z driveway to extend outward from the road.
  The Vancouver compiler reserves a clear corridor in the building footprints
  and stores road_offset; GroundLift 0.032 keeps the pit lane above the terrain
  mesh. Stop bays belong on mid-block roads away from junction wedges.
- OpenStreetMap attribution appears in the credits and handoff: (c) OpenStreetMap
  contributors, ODbL 1.0.
