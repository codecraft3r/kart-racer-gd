# OpenCities Vancouver compact assets

Generated for PAIN TAXI (Godot 4.6.3 C#/GL Compatibility) and now loaded by the shipped Vancouver scene through `world/OpenCitiesVancouver.cs`; see `FINAL_REPORT.md` and `REGRESSION.md` for integration and verification.

## Source
- Repo: https://github.com/william-wei-zhu/opencities
- Commit: 2972f76
- Path: places/ca/vancouver
- Code license: MIT (assets/maps/opencities_vancouver/LICENSE_OPENCITIES_MIT.txt)
- Data licenses: ODbL 1.0, Open Government Licence - Vancouver, Open Government License - British Columbia (assets/maps/opencities_vancouver/DATA-LICENSE.md)
- Attribution: assets/maps/opencities_vancouver/ATTRIBUTION.md and machine-readable `ATTRIBUTION.json` (exported as a Godot resource and asserted by `tests/vancouver_map_smoke_test.gd`; the credits screen also names OpenCities, OpenStreetMap, City of Vancouver and LidarBC).

## Alignment
OpenCities scene coordinates are half-metres, +X east, +Y north, relative to OpenCities center [49.283, -123.119].
Current game uses metres, +X east, +Z south, origin [49.282975, -123.118070], KX=111320*cos(lat0)=72616.66858701072, KZ=111320.

Flat points (half-metres east/north):
- dx = xh/2; dy = yh/2
- x = dx + (OC_LON - LON0)*KX = dx + (-67.53350178568517)
- z = -(yh/2) - (OC_LAT - LAT0)*KZ = -dy - (2.783000000092386)

Model corners (cumulative decimeters; stored as east, up, north deltas):
- x = sum_x_dm/10 + (OC_LON - LON0)*KX
- y = sum_y_dm/10 (preserved)
- z = -(sum_z_dm_north/10) - (OC_LAT - LAT0)*KZ

## Output files
All binary files are little-endian float32.

### Buildings (buildings_near.bin, buildings_far.bin)
- Sequential triangle lists, no index buffer.
- Stride: 16 float32 = 64 bytes per vertex.
- Vertex layout:
  1. position.xyz (x,y,z) metres, Godot axes (+X east, +Y up, +Z south)
  2. normal.xyz (nx,ny,nz)
  3. uv.xy (u,v): wall u = bay coordinate along wall (accumulated bay units), v = height in metres above local base; roof v = -1
  4. color.rgba: rgb = final facade/roof paint colour in 0..1 (recorded colour when available, else deterministic OpenCities Vancouver style palette); a = facadeCode/8.0
  5. tangent.xyzw (stored for Godot ARRAY_TANGENT): x = facadeCode (0..6), y = seed (0..96), z = building total height metres, w = 1.0
  Runtime note: Godot normalizes Mesh ARRAY_TANGENT, so OpenCitiesVancouver.cs forwards x/y through UV2 and total height through COLOR.a, and opencities_facade.gdshader reads them there. The binary layout is unchanged.
- Facade codes: punched=0, glass=1, ribbon=2, piers=3, plant=4, plain=5, lit=6.
- Every vertex count is divisible by 3.

Near (384 m chunks): base buildings whose centroid is inside playable boundary buffered +500 m (excluding base buildings whose id is replaced by a part), parts sections whose centroid is inside boundary +500 m, and models whose centroid is inside boundary +1400 m.
Far (640 m chunks): simplified base buildings outside near region within 3200 m of current origin (convex-hull footprint simplification for size budget; original height/palette/facade rules).

### Ground polygons (land.bin, water.bin, piers.bin, green.bin)
- Sequential triangle lists, pos-only.
- Stride: 3 float32 per vertex: x,y,z.
- Y values: land=0.048, water=0.050, piers=0.054, green=0.064.
- OpenCities source polygons intentionally overlap (water and green sit on land). The converter unions each family, then bakes disjoint visible regions in priority order piers > water > green > land, so the Godot depth buffer cannot flicker between overlapping coplanar layers from aerial cameras.
- Triangulated with shapely buffer(0) repair + constrained Delaunay, keeping triangles whose representative point lies inside the visible region and excluding holes.

### Roads (roads.bin)
- Sequential triangle lists.
- Stride: 7 float32 per vertex: x,y,z,u_across,v_along,half_width_m,packed_class.
- y = 0.083 m.
- u_across ranges from -half_width_m to +half_width_m; v_along is cumulative road length in metres.
- packed_class: 0 trunk (>=18m), 1 primary (>=14), 2 secondary (>=11), 3 tertiary (>=8), 4 residential (<8).
- Each segment is a ribbon quad extended by 0.23*width_m at each end for bend overlap.

### Trees (trees.bin)
- Float32 records, 4 float32 = 16 bytes per record: x,z,scale,variant.
- Decoded from OpenCities trees.bin Int16 triplets (east_half_m, north_half_m, scale_tenth).
- scale = scale_tenth/10.
- variant: 0=palm-like, 1=broadleaf, 2=conifer (deterministic hash of converted x/z plus index; ~25/50/25).
- Filtered to playable boundary buffered +300 m.

## Manifest
assets/maps/opencities_vancouver/manifest.json lists format version, source/alignment, per-file byte sizes+sha256, every building batch (name/lod/file/offset_bytes/vertex_count/triangle_count/min/max), polygon/road/tree metadata, counts and notes.

## Counts
- Scene totals: buildings=23307, parts=4566, models=4, roads=8637.
- Near: base buildings=806 (skipped 24 replaced by parts), parts=2998, models=3.
- Near triangles: base=15320, parts=78499, models=4760, total=98579.
- Far: buildings=4428, triangles=65127, simplified=True.
- Combined building triangles: 163706.
- Roads: 8637 roads, 37708 triangles.
- Ground triangles: land=16724, water=1086, piers=872, green=11803.
- Trees kept: 10486 (variants palm=2617 broadleaf=5265 conifer=2604), bounds={'min_x': -1635.533501785685, 'max_x': 1637.966498214315, 'min_z': -1663.7830000000924, 'max_z': 1663.2169999999076, 'min_scale': 3.0, 'max_scale': 30.0}.
- Output total bytes: 35864260 (34.2 MB).

## Conversion command
    $env:OPENCITIES_SRC="C:\Users\Windows\Documents\kart-racer-gd\work\overnight\opencities_src"
    python tools/build_opencities_vancouver.py

## Limitations
- Flat terrain in this pass (no hill/deck elevation baking; y from footprint/part/model data only).
- Trees are exported as point records and instantiated by the Godot runtime as low-poly palm, broadleaf and conifer batches; no species-specific LiDAR crowns are reconstructed.
- No exterior roof clutter/AC units on exported buildings (not required).
- Parts mansard roofs not present in Vancouver data; fallback would be flat if encountered.
- Base buildings whose OSM id is replaced by a detailed part are omitted from base-building export to avoid doubles.
- Islands polygons omitted (not required; land/water/piers/green emitted).
- Runtime integration keeps the existing 8,502-triangle Vancouver gameplay collision and road-routing graph as the movement authority while OpenCities supplies the visual buildings, roads, land, water, piers, parks, models, and tree records. Building collisions therefore remain an approximation of the new visual footprints.
- Base buildings in the landmark clearances for Harbour Centre, Marine Building, Rogers Arena, Central Library, Art Gallery and the Steam Clock are omitted so six layered gameplay landmark meshes do not interpenetrate OpenCities geometry. A 36 m northwest sightline to Harbour Centre is also cleared for landmark readability.
- Road widths follow OpenCities road geometry in metres (not half-metres); points remain half-metre encoded. Runtime roads use the proven wet vancouver_road.gdshader and street-light map for visual continuity.
- Model normals are smoothed for gentle-adjacent faces (38 degree threshold) as a simple approximation.
- Road ribbon overlap uses 0.23*width_m extension per segment (no full miter/bevel solver).
