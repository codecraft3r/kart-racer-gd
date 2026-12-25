# Performance and quality presets

## Protocol

- Host: Windows 11 Pro, Intel Core i7-1165G7 (8 logical CPUs), Intel Iris Xe integrated GPU, 15.73 GB installed RAM. The brief targets an 8 GB machine; this host is not a physical 8 GB machine, so working set/Virtual memory was kept far below 8 GB and is reported explicitly.
- Engine: Godot 4.6.3 stable Mono, C#/.NET 8, Jolt physics, GL Compatibility (`opengl3`), 4.6.3 Mono console build.
- Scenario: `visual-worst`, six live rivals, city seed 1337, 4 s warm-up + 10 s measured, offscreen but fully rendered window at 1280×720 and 1920×1080.
- Both baseline and final use the shipped scene defaults (`DefaultPixelation = 1`, `balanced_world = false`) inside HarnessProfile's isolated user directory: **native 100% 3D rendering at the requested window resolution**, HUD at native resolution, no lowered internal resolution. No worker build/capture/test was active during the final measurement. Baseline raw data: `work/overnight/baseline/perf-{720,1080}-quiet`; final raw data: `work/overnight/perf/final_confirm2_{1280x720,1920x1080}`.
- Analyzer: `work/overnight/scripts/analyze_perf.py` (percentiles computed from 599–601 frame rows in `*-frames.csv`; baseline raw data in `work/overnight/baseline/perf-720-quiet` and `perf-1080-quiet`; final raw data in `work/overnight/perf/final_candidate_1280x720` and `final_candidate_1920x1080`).

## Baseline vs final — native 1280×720 and 1920×1080

| Metric | Baseline 720p (`cc07f83`) | Final 720p | Baseline 1080p | Final 1080p |
| --- | ---: | ---: | ---: | ---: |
| Frames measured | 600 | 599 | 599 | 601 |
| Average FPS | 59.80 | **59.86** | 59.70 | **59.90** |
| Minimum FPS sample | 59.0 | 58.0 | 58.0 | 59.0 |
| Frame p50 | 16.67 ms | 16.72 ms | 16.66 ms | **16.63 ms** |
| Frame p95 | 18.09 ms | 19.28 ms | 17.95 ms | **17.85 ms** |
| Frame p99 | 21.77 ms | **21.29 ms** | 21.11 ms | **19.81 ms** |
| Frame max | 26.83 ms | 30.46 ms | 27.18 ms | **21.67 ms** |
| Frames >20 ms | 14 | 13 | 13 | 5 |
| Frames >25 ms | 2 | 3 | 2 | 0 |
| Frames >33 ms | 0 | 0 | 0 | 0 |
| Process avg | 18.05 ms | 19.15 ms | 18.71 ms | 18.24 ms |
| Render CPU avg | 3.07 ms | 2.98 ms | 3.73 ms | 2.45 ms |
| GPU avg | 9.08 ms | **6.10 ms** | 10.46 ms | **9.19 ms** |
| Physics avg | 4.86 ms | 4.57 ms | 5.86 ms | 4.08 ms |
| Draw calls avg | 170.2 | 168.4 | 170.1 | 168.4 |
| Rendered objects | 2256.0 | 2253.2 | 2256.2 | 2253.1 |
| Nodes | 1569.0 | 1482.8 | 1569.0 | 1482.9 |
| Static memory | 140.7 MB | 141.3 MB | 138.8 MB | 139.7 MB |
| Video memory | 76.5 MB | 102.0 MB | 102.4 MB | 125.4 MB |
| Working set (end) | 733.1 MB | 819.4 MB | 790.3 MB | 888.9 MB |
| Managed alloc rate | 30.3 KB/s | 33.4 KB/s | 30.4 KB/s | 33.3 KB/s |

**Gate result:** PASS. Both resolutions sustain ~60 fps, zero frames exceed 33 ms, p99 improves from 21.11→19.81 ms at 1080p and 21.77→21.29 ms at 720p, GPU time decreases 2.98 ms at 720p and 1.27 ms at 1080p, hidden visual CSG plus batching leaves draw calls two lower and nodes 86 lower, and working set increases by ~86–99 MB (still under 0.9 GB). The slightly softer 720p p95/p99 versus the pre-ground-fix run is retained honestly; it remains better than baseline at p99 and has zero >33 ms frames.

**Repeatability:** two earlier quiet runs before the final ground-layer/fog fix gave 720p 59.86–60.00 fps / p99 19.72–20.26 ms and 1080p 59.89–60.09 fps / p99 18.69–21.25 ms, all with zero >33 ms frames (`work/overnight/perf/final_candidate_*`, `final_confirm_*`). After the ground-layer fix and fog reduction, `final_confirm2_*` is shown above and treated as final of record. An early current-state run overlapped workers and showed a 33.65 ms p99 at 1080p; that contention run is retained under `work/overnight/perf/oc_1920x1080` and is not a valid quiet measurement.

## Visual geometry and runtime budget

| Layer | Geometry / instances | Draw calls / notes |
| --- | --- | --- |
| OpenCities near buildings | 98,579 triangles across 72 chunks (384 m): 806 base buildings, 2,998 parts, 3 landmark models | 72 `MeshInstance3D`, one shared unshaded facade material |
| OpenCities far buildings | 65,127 triangles across 50 chunks (640 m), 4,428 convex-hull-simplified buildings | 50 `MeshInstance3D`, same material |
| OpenCities roads | 37,708 triangles, 8,637 road ribbons, widths in metres | 1 mesh, proven `vancouver_road.gdshader` with 512² light map |
| OpenCities ground | 30,485 triangles: disjoint land 16,724, water 1,086, piers 872, green 11,803 | 4 non-overlapping layer meshes + horizon plane; baked topmost visible regions prevent aerial z-fighting |
| Street trees | 10,486 records; 7,869 broadleaf/conifer instances in 384 m batches (plus existing 1,493 palms) | one MultiMesh per chunk/variant, 420 m visibility range |
| Street detail | 34,730 triangles: 32,840 curb + 1,890 crosswalk; 193/263 intersections, 945 bars | 2 draw calls, 1 material, no collision |
| Existing gameplay collision | 8,502 triangles (unchanged) | 1 `ConcavePolygonShape3D`; 727 gameplay roads + 263 intersections unchanged |
| Old procedural city | 920 building boxes, roof props and proxy batches removed from the visual path | fallback path retained only if OpenCities assets fail to load |

## Quality / display presets

The UI already exposes display controls in Settings → Picture // Atmosphere; no new renderer or dependency was introduced.

| Preset / control | Behavior | Measured status |
| --- | --- | --- |
| Shipped native default (`DefaultPixelation=1`, `balanced_world=false`) | Full native 3D at window resolution, HUD native | **Measured:** table above, 60 fps at 720p and 1920×1080 |
| 3D Resolution → BALANCED 82% | `Scaling3DScale = 0.82` for 3D only; HUD stays native; applies when world is not in a pixel-grid SubViewport | **Measured final:** 1080p 60.00 fps, p99 18.55 ms, GPU 8.32 ms; 720p 60.00 fps, p99 19.79 ms, GPU 5.38 ms |
| Pixel Size 2× / 3× / 4× / 8× | Retro art treatment: 2× world grid (3× for size 3) in a SubViewport with MSAA2X, nearest expansion, post-process treatment | **Measured final 4×:** 1080p 60.10 fps, p99 18.62 ms, zero >33 ms; 720p 59.80 fps, p99 23.52 ms, one 33.02 ms frame (main-viewport GPU timer excludes SubViewport cost) |
| CRT / Scanline / Motion toggles | Screen treatment and reduced-motion accessibility; no effect on collision or route | Covered by UI/reduced-motion smoke tests |

Note: the pre-existing 3D resolution toggle only changes `Scaling3DScale` when pixel-grid presets are not using the SubViewport path. The shipped default uses native 100%, so the toggle works out of the box. This interaction is documented as a known UI limitation rather than changed during the visual pass.

### Preset measurements (visual-worst, six rivals, seed 1337, 4+10 s, no concurrent work)

| Preset | Resolution | Avg FPS | p95 | p99 | Max | Frames >33 ms | GPU avg* | Working set |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Native 100% (shipped default) | 1280×720 | 59.86 | 19.28 ms | 21.29 ms | 30.46 ms | 0 | 6.10 ms | 819.4 MB |
| Native 100% (shipped default) | 1920×1080 | 59.90 | 17.85 ms | 19.81 ms | 21.67 ms | 0 | 9.19 ms | 888.9 MB |
| Balanced 82% 3D | 1280×720 | 60.00 | 18.70 ms | 19.79 ms | 23.90 ms | 0 | 5.38 ms | 804.3 MB |
| Balanced 82% 3D | 1920×1080 | 60.00 | 17.54 ms | 18.55 ms | 20.86 ms | 0 | 8.32 ms | 853.6 MB |
| Retro 4× | 1280×720 | 59.80 | 19.33 ms | 23.52 ms | 33.02 ms | 1 | 0.63 ms* | 825.2 MB |
| Retro 4× | 1920×1080 | 60.10 | 17.59 ms | 18.62 ms | 22.36 ms | 0 | 1.03 ms* | 902.9 MB |

\* Retro 4× renders the world in a half-size MSAA2X SubViewport and composites it; the engine's main-viewport GPU timer drops to ~0.6–1.0 ms while frame pacing stays ~60 fps. Use frame-time percentiles, not that GPU counter alone, to compare Retro 4× against native. In the final preset run, Retro 4× at 720p logged one 33.02 ms edge frame while 1080p had zero; Native and Balanced82 had zero >33 ms frames. An initial pre-ground-fix Balanced 720p run also had one 43.4 ms OS outlier; both raw runs are retained under `work/overnight/perf/`.

## Known performance limits

- Hardware is Intel Iris Xe integrated graphics; margins are thin on the p99 tail (a handful of 20–28 ms frames, zero >33 ms). The final gate is met without reducing resolution.
- OpenCities geometry adds ~86–99 MB working set and ~22–25 MB video memory. This is well within the brief's 8 GB target, but a lower-memory mobile/Web export should be profiled separately.
- Export templates and a committed `export_presets.cfg` are not present in this checkout, so executable/installer/Web export performance could not be measured. A temporary audit-only Windows Desktop pack verified that all nine OpenCities map binaries/manifests plus `ATTRIBUTION.json` are included byte-for-byte in a 371.9 MB PCK; managed DLLs remain external and full playable export awaits templates/CI. See Regression for the exact audit and caveat.
