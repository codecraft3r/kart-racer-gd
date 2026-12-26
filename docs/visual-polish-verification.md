# PAIN TAXI visual polish verification

25 December 2026 · Local Windows checkout based on c182510 · Godot 4.6.3 Mono / .NET 8

## What changed

1. The radar clips crossing streets to the circular display. The HUD fits the clock and compact position fraction. The repair fixture faces down the lane. Driveway openings now match the collision bake's axis and length. Only four of 122 building batches need the cutout shader. The decorative skyline stays outside the immediate driving area, with its opening aligned to Burrard.
2. Night Owl Coffee, Hotel Aurora and a closed frontage mark the first block. The shop kit uses vertex colours and shares the street material. The opening block skips recorded trees within five metres of a planted palm.
3. Bodywork reflects a warmer horizon and cooler sky. Contact shading follows the wheel areas, and two painted pools illuminate the sidewalk. No new real-time lights or fullscreen passes.
4. The smaller beveled chevron follows the actual fare colour, preserving gold and wealth cues. Boarding and dropoff retire the overhead objective while waiting. The existing status bar explains progress. Passenger tags restore their original text on an interrupted boarding attempt.
5. The loading display, garage focus and results receipt use the existing menu palette. Existing title, lobby, credits, pause and settings navigation remain intact.
6. Water Street gains brass lanterns and warm lower façades around the steam clock. The waterfront gets cooler lower façades, cyan railing and a ferry sign. New street furniture is visual only. The street furniture covers selected locations.

## Reproducible evidence

The native build passed without warnings. All 42 headless smoke scripts and 15 rendered scenarios passed. After the last solo service change, the focused repair capture and ride feedback test passed again. The comparison uses that latest repair image. The six approach checks were recorded before the final skyline angle and fee wording changes. Five OpenCode Go Iceman Contributor workers supplied candidate patches using the authenticated zero-price route. Integration, local geometry, camera and performance checks were supervised locally.

- The local comparison is in `artifacts/harness/polish/compare.html`. The four lighting variants in `artifacts/harness/polish/look/grid.jpg` are dusk, midnight, rain and lockdown. Columns show Burrard, Water Street and West Waterfront Road.
- Run `pwsh -File tools/dev.ps1 capture -Suite full -Resolution 1280x720 -Output artifacts/harness/visual-comparison` for the visual suite. Use `pwsh -File tools/dev.ps1 test` for the repository test command.
- Run `godot --path . --rendering-driver opengl3 --audio-driver Dummy --disable-vsync --fixed-fps 60 --resolution 1280x720 --script res://tests/bay_visual_probe.gd` after building for the 21 camera samples. The probe moves a frozen cab down the opening block and through three service lanes from both directions. This isolates framing. It cannot verify driving physics, player comprehension or real-time smoothness.
- The map smoke test covers a crossing with both endpoints beyond the dial, a near miss, a fully visible segment and all three storefronts. Passenger, UI, repair, reduced-motion, camera and progression checks are included in the headless runs.

## Performance

Windows, Intel Iris Xe, OpenGL Compatibility, Debug C# assembly, VSync off, dummy audio. Each uncapped scenario used seed 1337, six live rivals, three seconds of warmup and 12 seconds measured. The highway streamed chunks. Runs were serialized, with three runs at 720p and one at 1080p per configuration. Baselines were collected first, so load and temperature may differ. The highway figures cover the integrated vehicle and HUD changes before the last Vancouver-only geometry and framing adjustments. The city figures include those adjustments.

| Route | Resolution | Version | Individual p99 ms | Median p99 ms | Worst ms | Frames over 16.67 ms / total | Peak nodes |
|---|---|---|---|---|---|---|---|
| visual-worst | 720p | before | 8.14, 15.81, 10.83 | 10.83 | 43.88 | 12/6198 | 1492 |
| visual-worst | 1080p | before | 21.01 | 21.01 | 30.36 | 45/1722 | 1492 |
| visual-worst | 720p | final | 13.37, 10.25, 13.20 | 13.20 | 32.94 | 7/5628 | 1500 |
| visual-worst | 1080p | final | 20.35 | 20.35 | 31.06 | 54/1549 | 1499 |
| endless-six | 720p | before | 11.55, 9.38, 8.18 | 9.38 | 27.43 | 3/6790 | 1420 |
| endless-six | 1080p | before | 18.40 | 18.40 | 44.53 | 43/1822 | 1420 |
| endless-six | 720p | after | 9.20, 10.11, 10.13 | 10.11 | 23.02 | 3/7003 | 1425 |
| endless-six | 1080p | after | 24.98 | 24.98 | 36.86 | 71/1414 | 1425 |

The proposed 720p allowance was +1 ms median p99 per route. Highway passed (+0.73 ms), city missed (+2.37 ms). An intermediate city shader optimization measured 11.26 ms, compared with 13.57 ms when every building used discard. The final three runs supersede that intermediate result. Both routes remained within the repository node budgets of 1,650 and 1,500 respectively. 1080p highway p99 increased by 6.58 ms in a single comparison. No strict locked-60 or release-build claim follows from these measurements.

The local CSV at `artifacts/harness/polish/late-frames.csv` identifies each late frame by run and sample index. Raw logs are in the sibling `before`, `final` (city) and `after` (highway) folders. Reproduce with a fresh absolute output directory and the appropriate scenario and resolution.

```powershell
godot --path . --rendering-driver opengl3 --disable-vsync --audio-driver Dummy --resolution 1280x720 -- --perf-scenario=visual-worst --perf-drive --perf-no-gpu-timestamps --perf-warmup=3 --perf-duration=12 "--perf-output=$out"
```

## Remaining release checks

- Repeat longer alternating runs of packaged Windows builds on target hardware, including 1080p highway, before treating the frame-time budget as closed. Separate GPU cost from process and physics stalls with timestamps enabled in a diagnostic run.
- Check the paths in real steering play, in both directions at each bay. Inspect the edges of the building cutouts and reflective surfaces at unusual camera angles. Test a continuous fare, sustained drift and close pass. The fixture suite captures drift initiation and selected states.
- Check gamepad focus, long localized values, alternative paint colours and ultrawide framing. Player recognition of the districts and silent fare instructions still needs a playtest.
