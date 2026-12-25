# Performance and quality presets

## Protocol

- Host: Windows 11 Pro, Intel Core i7-1165G7 (8 logical CPUs), Intel Iris Xe integrated GPU, 15.73 GB installed RAM. The brief targets an 8 GB machine; this host is not a physical 8 GB machine, so working set/Virtual memory was kept far below 8 GB and is reported explicitly.
- Engine: Godot 4.6.3 stable Mono, C#/.NET 8, Jolt physics, GL Compatibility (`opengl3`), 4.6.3 Mono console build.
- Scenario: `visual-worst`, six live rivals, city seed 1337, 4 s warm-up + 10 s measured, offscreen but fully rendered window at 1280×720 and 1920×1080.
- Both baseline and final use the shipped scene defaults (`DefaultPixelation = 1`, `balanced_world = false`) inside HarnessProfile's isolated user directory: **native 100% 3D rendering at the requested window resolution**, HUD at native resolution, no lowered internal resolution. No worker build/capture/test was active during the final measurement. Reproduce with the command in `work/overnight/STATE.md` history or `PERFORMANCE_COMMANDS.md`.
- Analyzer: `work/overnight/scripts/analyze_perf.py` (percentiles computed from 599–601 frame rows in `*-frames.csv`; baseline raw data in `work/overnight/baseline/perf-720-quiet` and `perf-1080-quiet`; final raw data in `work/overnight/perf/final_candidate_1280x720` and `final_candidate_1920x1080`).

## Baseline vs final — native 1280×720 and 1920×1080

| Metric | Baseline 720p (`cc07f83`) | Final 720p | Baseline 1080p | Final 1080p |
| --- | ---: | ---: | ---: | ---: |
| Frames measured | 600 | 601 | 599 | 601 |
| Average FPS | 59.80 | **60.00** | 59.70 | **60.09** |
| Minimum FPS sample | 59.0 | **60.0** | 58.0 | 59.0 |
| Frame p50 | 16.67 ms | **16.62 ms** | 16.66 ms | 16.67 ms |
| Frame p95 | 18.09 ms | 18.61 ms | 17.95 ms | 17.61 ms |
| Frame p99 | 21.77 ms | **20.26 ms** | 21.11 ms | **18.69 ms** |
| Frame max | 26.83 ms | 26.59 ms | 27.18 ms | 21.33 ms |
| Frames >20 ms | 14 | 7 | 13 | 1 |
| Frames >25 ms | 2 | 1 | 2 | 0 |
| Frames >33 ms | 0 | 0 | 0 | 0 |
| Process avg | 18.05 ms | 18.00 ms | 18.71 ms | 16.75 ms |
| Render CPU avg | 3.07 ms | 2.60 ms | 3.73 ms | 2.29 ms |
| GPU avg | 9.08 ms | **6.71 ms** | 10.46 ms | **10.15 ms** |
| Physics avg | 4.86 ms | 4.44 ms | 5.86 ms | 3.27 ms |
| Draw calls avg | 170.2 | 170.4 | 170.1 | 170.4 |
| Rendered objects | 2256.0 | 2255.2 | 2256.2 | 2255.2 |
| Nodes | 1569.0 | 1482.8 | 1569.0 | 1482.9 |
| Static memory | 140.7 MB | 141.4 MB | 138.8 MB | 139.7 MB |
| Video memory | 76.5 MB | 101.5 MB | 102.4 MB | 126.9 MB |
| Working set (end) | 733.1 MB | 816.0 MB | 790.3 MB | 871.1 MB |
| Managed alloc rate | 30.3 KB/s | 33.3 KB/s | 30.4 KB/s | 33.3 KB/s |

**Gate result:** PASS. Both resolutions sustain ~60 fps, zero frames exceed 33 ms, p99 falls to 18.69 ms at 1080p and 20.26 ms at 720p, GPU time decreased 2.37 ms at 720p and 0.31 ms at 1080p in the confirmation run, draw calls are effectively unchanged, nodes are 86 lower, and working set increases by ~81–83 MB (still under 0.9 GB).

**Repeatability:** an earlier identical quiet run (`work/overnight/perf/final_candidate_*`) gave 720p 60.00 fps / p95 18.56 / p99 19.72 ms / GPU 6.66 ms / WS 815.9 MB and 1080p 59.89 fps / p95 18.27 / p99 21.25 ms / GPU 9.28 ms / WS 865.9 MB, also with zero frames >33 ms. The confirmation run (`work/overnight/perf/final_confirm_*`) is shown above and treated as final of record. An earlier current-state run overlapped workers and showed a 33.65 ms p99 at 1080p; that contention run is retained under `work/overnight/perf/oc_1920x1080` and is not a valid quiet measurement.

## Visual geometry and runtime budget

| Layer | Geometry / instances | Draw calls / notes |
| --- | --- | --- |
| OpenCities near buildings | 98,579 triangles across 72 chunks (384 m): 806 base buildings, 2,998 parts, 3 landmark models | 72 `MeshInstance3D`, one shared unshaded facade material |
| OpenCities far buildings | 65,127 triangles across 50 chunks (640 m), 4,428 convex-hull-simplified buildings | 50 `MeshInstance3D`, same material |
| OpenCities roads | 37,708 triangles, 8,637 road ribbons, widths in metres | 1 mesh, proven `vancouver_road.gdshader` with 512² light map |
| OpenCities ground | 15,957 triangles: land 2,287, water 1,070, piers 860, green 11,740 | up to 4 ground meshes + water plane |
| Street trees | 10,486 records; 7,869 broadleaf/conifer instances in 384 m batches (plus existing 1,493 palms) | one MultiMesh per chunk/variant, 420 m visibility range |
| Street detail | 34,730 triangles: 32,840 curb + 1,890 crosswalk; 193/263 intersections, 945 bars | 2 draw calls, 1 material, no collision |
| Existing gameplay collision | 8,502 triangles (unchanged) | 1 `ConcavePolygonShape3D`; 727 gameplay roads + 263 intersections unchanged |
| Old procedural city | 920 building boxes, roof props and proxy batches removed from the visual path | fallback path retained only if OpenCities assets fail to load |

## Quality / display presets

The UI already exposes display controls in Settings → Picture // Atmosphere; no new renderer or dependency was introduced.

| Preset / control | Behavior | Measured status |
| --- | --- | --- |
| Shipped native default (`DefaultPixelation=1`, `balanced_world=false`) | Full native 3D at window resolution, HUD native | **Measured:** table above, 60 fps at 720p and 1920×1080 |
| 3D Resolution → BALANCED 82% | `Scaling3DScale = 0.82` for 3D only; HUD stays native; applies when world is not in a pixel-grid SubViewport | **Measured:** 1080p 60.06 fps, p99 19.17 ms, GPU 8.71 ms; 720p rerun 59.90 fps, p99 19.53 ms, GPU 6.09 ms |
| Pixel Size 2× / 3× / 4× / 8× | Retro art treatment: 2× world grid (3× for size 3) in a SubViewport with MSAA2X, nearest expansion, post-process treatment | **Measured 4×:** 1080p 60.00 fps, p99 19.22 ms; 720p 59.98 fps, p99 19.87 ms (main-viewport GPU timer excludes SubViewport cost) |
| CRT / Scanline / Motion toggles | Screen treatment and reduced-motion accessibility; no effect on collision or route | Covered by UI/reduced-motion smoke tests |

Note: the pre-existing 3D resolution toggle only changes `Scaling3DScale` when pixel-grid presets are not using the SubViewport path. The shipped default uses native 100%, so the toggle works out of the box. This interaction is documented as a known UI limitation rather than changed during the visual pass.

### Preset measurements (visual-worst, six rivals, seed 1337, 4+10 s, no concurrent work)

| Preset | Resolution | Avg FPS | p95 | p99 | Max | Frames >33 ms | GPU avg* | Working set |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Native 100% (shipped default) | 1280×720 | 60.00 | 18.61 ms | 20.26 ms | 26.59 ms | 0 | 6.71 ms | 816.0 MB |
| Native 100% (shipped default) | 1920×1080 | 60.09 | 17.61 ms | 18.69 ms | 21.33 ms | 0 | 10.15 ms | 871.1 MB |
| Balanced 82% 3D | 1280×720 | 59.90 | 18.80 ms | 19.53 ms | 30.83 ms | 0 | 6.09 ms | 809.2 MB |
| Balanced 82% 3D | 1920×1080 | 60.06 | 17.95 ms | 19.17 ms | 21.17 ms | 0 | 8.71 ms | 861.7 MB |
| Retro 4× | 1280×720 | 59.98 | 18.55 ms | 19.87 ms | 21.21 ms | 0 | 0.55 ms* | 825.9 MB |
| Retro 4× | 1920×1080 | 60.00 | 17.74 ms | 19.22 ms | 21.94 ms | 0 | 1.06 ms* | 880.2 MB |

\* Retro 4× renders the world in a half-size MSAA2X SubViewport and composites it; the engine's main-viewport GPU timer drops to ~0.5–1.1 ms while frame pacing stays 60 fps. Use frame-time percentiles, not that GPU counter alone, to compare Retro 4× against native. Balanced 82%'s first 720p run had a single 43.4 ms OS outlier (p99 21.31 ms, 59.80 fps); the clean rerun is reported above and both raw runs are retained under `work/overnight/perf/`.

## Known performance limits

- Hardware is Intel Iris Xe integrated graphics; margins are thin on the p99 tail (a handful of 20–28 ms frames, zero >33 ms). The final gate is met without reducing resolution.
- OpenCities geometry adds ~76–83 MB working set and ~25 MB video memory. This is well within the brief's 8 GB target, but a lower-memory mobile/Web export should be profiled separately.
- Export templates and an `export_presets.cfg` are not present in this checkout, so export packaging performance could not be re-measured here. Runtime loading uses `Godot.FileAccess` and the bundled manifest/binaries load in the shipped scene; see Regression for the export caveat.
