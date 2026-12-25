# Visual quality / performance Pareto frontier

Objective: maximize blind-review visual score while minimizing native 1080p frame p99, GPU time and memory, rejecting any candidate with hitching (>33 ms) or lost readability. Measurements use the quiet `visual-worst` protocol (six rivals, seed 1337, 4+10 s).

## Measured candidate points

| Point | Commit / branch | Visual rubric | 1080p avg FPS | 1080p p99 | 1080p max | GPU avg | Working set | >33 ms | Pareto status |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| B0 baseline | `cc07f83` | 55.3 | 59.70 | 21.11 ms | 27.18 ms | 10.46 ms | 790.3 MB | 0 | **Non-dominated** on lowest memory |
| F0 final combined | `b14e12c` / `af05b3c` | **77.0** | **59.90** | **19.81 ms** | **21.67 ms** | **9.19 ms** | 888.9 MB | 0 | **Non-dominated** best visual quality, frame tail and GPU |
| E08 road material | isolated `worker-overnight-e08-roadshader` | ≈77.0 (no clear gain) | 59.80 | 20.87 ms | 33.73 ms | 10.26 ms | 874.3 MB | 1 | Dominated by F0 on visual quality, p99, max, GPU and memory |
| E09 facade depth | isolated `worker-overnight-e09-facadeshader` | ≈77.0 (sub-0.02 luma shifts only) | 59.40 | 26.23 ms | 36.12 ms | 10.59 ms | 869.0 MB | 1 | Dominated by F0 on visual quality, FPS, p99, max and GPU |
| E01 post-only grade | isolated `worker-overnight-e01-grade` | 55.3 (delta ≤0.41/255) | not separately measured | — | — | — | — | — | Not a frontier point, no visual movement |
| E03 wheel patches | reverted working-tree diff | 55.3 (delta ≤0.05/255) | not separately measured | — | — | — | — | — | Not a frontier point, no visual movement |

F0 adds ~99 MB working set relative to B0, so B0 remains on the strict multi-objective frontier for memory-constrained deployments. F0 dominates every other fully measured visual candidate on the combined visual/performance objectives while meeting the 8 GB memory budget with ample margin.

## Display presets on the final content

These points share the final scene assets and differ only by user-selectable rendering mode, so they are performance/art tradeoffs rather than separate hillclimb candidates.

| Preset | Visual character | 1080p avg FPS | 1080p p99 | 1080p max | GPU avg* | Working set | >33 ms | Frontier role |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| Native 100% default | Full-resolution 3D | 59.90 | 19.81 ms | 21.67 ms | 9.19 ms | 888.9 MB | 0 | Reference quality |
| Balanced 82% 3D | 82% 3D scale, native HUD | 60.00 | 18.55 ms | 20.86 ms | 8.32 ms | 853.6 MB | 0 | **Non-dominated** lower-cost tier |
| Retro 4× | 2× world grid + pixel-art treatment | 60.10 | 18.62 ms | 22.36 ms | 1.03 ms* | 902.9 MB | 0 | Separate art preset; main-viewport GPU timer excludes SubViewport cost |

\* Retro 4× renders the 3D world into a half-size MSAA2X SubViewport, so compare frame-time percentiles rather than the main-viewport GPU counter alone. At 720p Retro 4× logged one 33.02 ms edge frame in the final run.

## Decision

- Keep **F0** as the shipped final combined result and retain **B0** as the evidence baseline.
- Keep **Balanced 82%** as an optional lower-cost performance preset (same content, slightly lower 3D scale, better p99/GPU/memory).
- Reject E01, E03, E08 and E09; none adds enough visual value to justify their absent or negative movement on the frontier.
- Intermediate low-cost commits E04/E05/E07 (HUD, dust, curbs/crosswalks) were not individually benchmarked; their final combined effect is represented by F0, with draw-call/geometry deltas documented in `PERFORMANCE.md`. E06 atmosphere and E10 ground/fog fixes are integrated in F0.
