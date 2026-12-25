# Downtown Vancouver 1:1 map handoff

## What shipped

The game now boots through `ui/LoadingScreen.cs` into `res://downtown_vancouver.tscn`, a playable 1:1 metric representation of Downtown Vancouver with the existing procedural Art Deco city kit at native building widths and heights. The legacy `default_3d.tscn` remains available for the deterministic 36-test city grid and its gallery tools.

| Item | Result |
| --- | --- |
| Geographic source | OpenStreetMap contributors (ODbL 1.0), Nominatim relation 11674025, Downtown Vancouver polygon |
| Projection | Equirectangular local metric frame around lat 49.282975, lon -123.118070; +X east, +Z south |
| Land extent | 2,705.92 m east-west by 2,729.40 m north-south (the full Downtown bounds, treated as a stylised island) |
| Roads | 727 clipped OSM drivable ribbons, 3,053 graph nodes, 3,246 edges, 263 junctions |
| Buildings | 920 instances of the 12 native `CityBlockKit` variants at scale 1.0, placed behind real road frontage and outside parks/landmark reserves |
| Rooftops / street | 350 procedural roof props (including the new amber glass lantern), 1,493 palms, 1,426 lamps |
| Landmarks | 9 original meshes: Canada Place, Harbour Centre, Marine Building, BC Place, Rogers Arena, Science World, Central Library, Vancouver Art Gallery, Gastown Steam Clock |
| Repair bays | 3 drive-through RepairShop bays reserved in Downtown, Yaletown and Gastown/Chinatown blocks; procedural buildings leave clean openings |
| Sidewalk life | 40 animated PromenadeCrowd pairs spread by road length and separated at least 55 m across arterial sidewalks |
| Street identity | 12 world-space neon street blades: Burrard, Robson, W Georgia, Granville, W Hastings, Davie, Pacific Blvd, Cambie, Water, Expo Blvd, Main, W Pender |
| Spawn | Middle of Burrard Street, facing along the real street axis |
| Collision | One static ConcavePolygonShape3D containing building boxes and shoreline wall triangles (8,500 triangles) |

## Files

- `tools/build_vancouver_map.py` — deterministic OSM compiler. It clips roads to the boundary, dissolves the routing graph, subtracts parks/road corridors, samples native kit footprints, selects roof anchors and kerb furniture, triangulates land, and writes the compact JSON asset.
- `tools/geodata/` — cached OSM inputs (boundary, streets, parks/green). Runtime never fetches network data.
- `assets/maps/downtown_vancouver.json` — compiled offline map (~440 KB), no new runtime dependency.
- `world/VancouverMap.cs` — JSON loader, mesh builders for land and copyright-free street ribbons, A* route finder, collision-triangle builder.
- `world/VancouverLandmarks.cs` — original low-poly landmark meshes in one vertex-colour surface each.
- `assets/shader/vancouver_road.gdshader`, `vancouver_ground.gdshader`, `vancouver_water.gdshader` — OSM road ribbons with wet reflections/painted lane lines, world-space terrazzo paving, animated bay/False Creek water.
- `TrackBuilder.cs` — `UseVancouverMap` export and `BuildDowntownVancouver()`; routes `GetCoastalStart`, `FillStreetRoute`, nearest-intersection queries through the OSM graph.
- `ui/StreetRadar.cs` — draws the real nearby road geometry when the Vancouver map is active; legacy grid radar stays unchanged.
- `modes/TaxiMode.cs` — destination-distance bands scale for the larger open world; fog density scales down to preserve long-range visibility.
- `downtown_vancouver.tscn` — shipped gameplay scene (copy of `default_3d.tscn` with `UseVancouverMap = true`).
- `tools/vancouver_gallery.gd`, `tools/vancouver_probe.gd`, `tests/vancouver_map_smoke_test.gd` — real renders, geometry probe and structural/A* checks.

## Smart open-world implementation

1. **Offline compilation.** All geometry classification happens once in Python. The shipped JSON stores projected coordinates, not network responses.
2. **Native models, true scale.** Each procedural building remains one of the 12 existing meshes at scale 1.0; widths/heights are not stretched to fake OSM footprints. Placements are rejected if a footprint intersects the road/sidewalk corridor, a park, a landmark reserve, or another building.
3. **Spatial LOD.** Buildings and palms are grouped into 384 m cells. Detailed chunks are submitted as per-variant MultiMeshes with a 420 m visibility range. A matching cell of twelve-triangle pastel proxy boxes becomes visible at 420 m, so the whole 2.7 km skyline is present in aerials while the near camera only processes its current cell and edge neighbours. Roof props stay in six full-map batches because the 350-prop vertex cost is tiny.
4. **One collision shape.** All 920 building boxes and the shoreline walls merge into a single static concave shape; there are no per-building physics nodes.
5. **Graph routing.** `BuildStreetRoute` / `FillStreetRoute` use A* on the dissolved OSM road network. Multiple nearby start nodes avoid U-turns when leaving mid-block. The 263 degree>=3 junctions supply pickups, destinations, weapon drops and radar targets.
6. **No network or new engine upgrade.** Godot 4.6.3 gl_compatibility, C# runtime, existing fonts/materials.

## Visible tuning already completed after first render

- Corrected road triangle winding (Godot front faces), restored normal-based top mask and culling for the wet ribbon shader.
- Brightened ground/sidewalk and road emission so the world is legible under the midnight/indigo grade without losing dark asphalt or neon restraint.
- Softened sky cloud mip/frequency and contrast; reduced midnight cloud turbulence.
- Added amber vertex-alpha grade for lower window panes in `CityBlockKit` + `facade_finish.gdshader`; strengthened amber hotel entrance washes and added side shopfront/mural rhythm.
- Added a sixth rooftop prop: an original bronze/glass amber skylight lantern, eight instances in the legacy city and available to Vancouver roof placements.

## Performance evidence (1280x720, gl_compatibility, visual-worst six rivals)

| State | Avg FPS | Frame p95 | GPU avg | Render CPU | Draw calls | Nodes | Alloc B/s |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Original fixed legacy city (pre-wave) | 59.83 | 17.67 ms | 7.14 ms | 3.78 ms | 237 | 1,497 | 20,737 |
| Vancouver first pass (global batches, no LOD) | 16.77 | 156.5 ms | 46.02 ms | 20.01 ms | 170 | — | 107,949 |
| Vancouver with 512 m chunks + global proxy | 35.86 | 44.99 ms | 13.10 ms | 9.50 ms | 182 | — | 131,760 |
| Vancouver final: 384 m cells, matched far proxies, chunked lights + pit bays + crowds + street blades | **59.50** | **18.36 ms** | **8.47 ms** | **4.67 ms** | **202** | **1,581** | 713,435 |

The final Vancouver scene stays inside the existing structural budgets (visual-worst node ceiling 1,650). Remaining managed allocations are dominated by route-query arrays for six rivals and the radar; they are small in absolute frame time but a future optimisation could reuse A* scratch arrays.

An additional trial enabling `VisibilityRangeFadeMode.Self` on the LOD chunks raised draw calls from 167 to 179 and GPU time from 7.46 ms to 8.62 ms while the 420 m swap was already hidden by fog. That trial was reverted; keep the plain range cutoffs for the shipping budget.

## Verification

- `dotnet build kart_racer.sln --no-restore --nologo --warnaserror` → 0 warnings/errors.
- `tests/vancouver_map_smoke_test.gd` → all PASS (bundled data, land/road/water surfaces, 12 native kit batches totaling 920 buildings, all 350 props, 263 intersections, extents, 9 landmarks, one concave collision shape, Burrard spawn, A* route endpoint and non-shortcut path).
- `tools/vancouver_gallery.gd --shift=1` renders the whole island, Burrard spawn, downtown avenue, Canada Place, Harbour Centre, BC Place, Science World and Gastown.
- `tools/visual_drive_tour.gd --map=vancouver --shift=1` drives the real cab from Burrard spawn through launch/cruise frames; minimap plots real road geometry.
- Rendered perf: `perf-vancouver12` (59.50 fps, numbers above). The consecutive no-crowd control run (`perf-nocrowd`) measured 59.20 fps / 20.68 ms p95 / 8.74 ms GPU / 199 draws, confirming the 40 animated sidewalk pairs are effectively draw-neutral and the extra draw budget comes from the final pit-bay meshes. Earlier trimmed runs reached 60.10 fps.
- Full `tests/*smoke_test.gd` sweep: **37/37 exit 0**, zero FAIL/SCRIPT ERROR lines; the new `vancouver_map_smoke_test.gd` contributes 27 PASS checks.
- Legacy `tools/city_gallery.gd --shift=2 --pose=all` still renders the 76-building grid city, airship and promenade with no shader warnings.

Final rendered evidence lives under `C:\Users\Windows\Documents\Codex\2026-12-22\pain-taxi-round2\vancouver-ship-final\` (Burrard spawn, whole-island proxy overview, sunset overview, Canada Place, Harbour Centre, BC Place, Science World, Gastown Steam Clock, pit bay) and `\van-drive-night\02-cruise.png` (moving night drive). Performance JSON is under `\perf-vancouver12\`; the full test log summary is at `C:\Users\Windows\Documents\Codex\2026-12-21\pain-taxi-round2\suite\summary.txt`.

## Known gaps / honest boundaries

- The Nominatim Downtown polygon is an administrative boundary. Rendering it as an island surrounded by water is a deliberate stylisation; east/west edges are land cuts, not literal coast on all sides. Stanley Park itself is west of this relation and is not part of the playable island.
- Building heights/widths intentionally stay with the existing kit. The map is 1:1 in horizontal geographic layout and road/landmark coordinates; it is not a survey-accurate recreation of every tower height or footprint.
- Road widths use OSM lane tags plus class defaults, and lane lines/crosswalks/signals are simplified. Only drivable OSM highway classes are included; alleys/service lanes and footpaths are omitted.
- Vancouver uses its own nine landmark meshes and three reserved repair bays instead of the legacy grid's floating neon labels and drive-through taxi depot gantry. Solo/opening starts on Burrard Street; multiplayer/rival slots fan symmetrically along the same carriageway heading with 2.45 m spacing.
- Landmarks are stylised toy-set proportions; Canada Place is placed at the cruise-terminal attraction way, not the address centroid returned by Nominatim.
