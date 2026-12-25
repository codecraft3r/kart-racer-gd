# Overnight visual hillclimb — reviewer bundle

Branch: `codex/aaa-visual-hillclimb` (local only, not pushed or deployed).  
Baseline: `cc07f83`. Visual hillclimb code head: `b14e12c`; the final attribution/credits polish and packaging audit follow on the same branch and leave world/gameplay/performance code unchanged.  
Canonical reports and reproduction notes are tracked in `docs/overnight/` and copied under `reports/` here.

## Start here

1. `videos/before_after_cinematic_comparison.mp4` — 22.7 s matched side-by-side comparison at 1920×1080, 60 fps, labelled source commits and metrics.
2. `reviews/sheet_locked_before_after.jpg` and `reviews/sheet_holdout_before_after.jpg` — 12 locked and 6 holdout 1280×720 pairs.
3. `reports/FINAL_REPORT.md` — outcome, changes, results, limitations and remaining opportunities.
4. `reports/EXPERIMENTS.md` — ranked experiments, failure notes and commits.
5. `reports/PERFORMANCE.md` — baseline/final native 720p/1080p tables and quality presets.
6. `reports/PARETO.md` — visual-quality vs frame-time Pareto frontier and preset tradeoffs.
7. `reports/BLIND_REVIEW.md` — randomized-label pair scores and weighted rubric.
8. `reports/REGRESSION.md` — 41/41 tests, 30/30 Vancouver map checks, 15/15 rendered states, telemetry parity, controller, resize, multiplayer and PCK contents-audit evidence.

## Folder map

| Folder | Contents |
| --- | --- |
| `videos/` | Raw unedited Movie Maker AVI files before/after, full-length H.264/AAC viewing copies, and the derived cinematic comparison MP4 |
| `views/before/` | 18 baseline PNGs at 1280×720 (12 locked + 6 holdout) and manifest |
| `views/after/` | 18 final PNGs at matching cameras/resolution/state and manifest |
| `views/countdown/` | Live 3 / 2 / 1 / GO frames and manifest from final build |
| `reviews/` | Labelled matched pairs, report sheets, countdown sheet, E05 dust pair sheet, rejected E08/E09 crops |
| `reviews/blind/` | Ten randomized-label A/B pairs and the post-scoring mapping JSON |
| `harness/` | Final rendered `full` suite sheet, HTML report, manifest and 15 scenario PNGs (15/15 scenarios, 201/201 assertions), refreshed after the fitted OpenCities/data credits rows |
| `harness_baseline/` | Matched baseline `full` suite sheet/report/manifest and 15 PNGs at `cc07f83` |
| `perf/` | Baseline and final frame CSVs/summaries, preset measurements, raw confirmation and repeat runs, settings CFGs |
| `regression/` | Full test logs, PCK export log and byte-for-byte OpenCities contents audit, controller/resize/multiplayer logs, resized live frames, ground-depth fix SHA proof |
| `scripts/` | Perf analyzer, PCK audit, state-sheet builder, review/blind-pair generator, controller, resize and input-driven Vancouver fare completion checks |
| `reports/` | Copies of all `docs/overnight/*.md` reports and the OpenCities data/format document |

## Evidence note

The `.avi` files are the raw Movie Maker captures. The `.mp4` gameplay files are full-length viewing copies with no cuts or retiming. The comparison MP4 composites scaled halves of the two raw clips onto a labelled 1920×1080 frame. No screenshots were edited and no render resolution was lowered for the benchmark: both performance runs used the shipped native 100% 3D default, while Retro 4× and Balanced 82% are documented separately as user-selectable presets.

Quick result: candidate preferred in 10/10 randomized pairs, weighted rubric 55.3→77.0, identical 1,320-row physics telemetry, final native 1080p 59.90 fps / p99 19.81 ms / 888.9 MB working set, native 720p 59.86 fps / p99 21.29 ms / 819.4 MB, zero frames >33 ms.
