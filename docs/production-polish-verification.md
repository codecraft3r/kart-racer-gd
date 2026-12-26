# PAIN TAXI · Eight-phase production review

25 December 2026 · Local Windows project based on c182510 with existing changes retained

## Scope

| Phase | Implementation | Evidence and boundaries |
|---|---|---|
| 1. Lighting and depth | Shift-specific exposure, fog, highlight and shadow grading in TaxiMode. | Three district views per shift. Some post-processing settings only apply with the corresponding picture preset. |
| 2. Street life | Sixteen walkers use three MultiMesh draws. Legs and sleeves swing opposite each other. The pairs of lanes have offset turning points and the motion stops under reduced motion. | Four predefined sidewalk strips, decorative only. Pedestrians have no navigation, collision or traffic AI. |
| 3. Driving feedback | Faster camera response on acceleration, revised impact decay, smoothed exhaust, short side-specific near-pass streaks. | Boost frames and existing camera and highway tests. Static captures cannot establish comfort or timing. |
| 4. Taxi | Stronger brake pitch and acceleration lift. The chassis reacts to actual panel impacts. Repair and reset clear the visual response. | Existing damage thresholds, handling and networking were preserved. |
| 5. Passengers | Four rider types have different pickup dialogue and reactions to speed, drift or panic. The portrait smiles, and boarding and exit include distinct poses. | Existing speech cooldown and receipts take priority. Short trips may end before all lines play. |
| 6. Districts | Luggage and carpet at Hotel Aurora, coffee tables on Burrard, festival pennants on Water Street and ferry shelters at the waterfront. | Details share existing street batches. These are sample locations along specific blocks. |
| 7. Presentation | Vehicle previews settle into place. Direct mouse drag remains immediate. The Crown showroom eases to a fixed field of view without accumulating zoom. | Garage selection, settings and HUD checks. Motion transitions need human evaluation. |
| 8. Audio and performance | Smoothed throttle, braking, drift and motor pitch. A stereo wind transient replaces the collision cue for a highway near miss. FAST keeps the HUD at output resolution and limits the main 3D view to a 1280×720 pixel budget. | Native remains available. Existing pixel-art presets use their own render grid. The [facilitator guide](production-playtest.md) separates a proposed 8.5/10 quality target from actual human evidence. |

## Supervision and tests

Six OpenCode Go workers received isolated file snapshots on the authenticated Iceman Contributor route with zero listed input, cache read and output prices. Five returned complete proposals. The taxi response stopped partway through an edit. Only complete, reviewed hunks were considered. Local integration replaced the speed-change impact detector with a panel-impact cue, kept drag direct, removed an extra boost release kick and fixed repeated showroom zoom. No worker could execute tools or change the checkout directly.

The native build used Godot 4.6.3 Mono and .NET 8. The 42 headless smoke scripts completed successfully, as did 147 checks in the fleet and HUD capture script at five window shapes. After the final font warmup and probe edits, the audio smoke script was rerun. The controlled stereo comparison produced near-side energy 2.724 and far-side energy 0.089. The separate motor exercise measured peak 0.345 and RMS 0.082. Dummy audio and sample checks do not verify speaker or headphone quality.

## Matched frame timings

Intel Iris Xe, Windows OpenGL Compatibility, Debug C# assembly, seed 1337, VSync disabled, dummy audio, 3 seconds warmup, 30 seconds measured. A 720p or 1080p row describes the output window. Before and after used native 3D. FAST was tested separately at 1080p output. Every run retained six live rivals. The highway advanced nine chunks. Scenarios were serialized with no concurrent builds. Tests were collected in order, one sample per configuration, so load and thermal variation can affect comparisons. FPS here measures wall-clock intervals, not display presentation.

| Route | Output | Version | FPS | p95 ms | p99 ms | Worst ms | Over 16.67 ms / frames | Peak nodes |
|---|---|---|---|---|---|---|---|---|
| visual-worst | 720p | before | 225.0 | 6.52 | 7.67 | 18.12 | 1/6750 | 1501 |
| visual-worst | 1080p | before | 113.1 | 17.45 | 25.93 | 31.41 | 194/3394 | 1502 |
| visual-worst | 720p | after | 101.5 | 13.11 | 15.73 | 31.88 | 17/3045 | 1506 |
| visual-worst | 1080p | after | 77.8 | 17.34 | 20.04 | 45.12 | 193/2336 | 1506 |
| visual-worst | 1080p | fast | 106.1 | 13.18 | 15.44 | 32.74 | 17/3184 | 1506 |
| endless-six | 720p | before | 159.4 | 9.41 | 10.87 | 25.83 | 1/4783 | 1440 |
| endless-six | 1080p | before | 115.2 | 13.99 | 20.32 | 49.82 | 85/3456 | 1440 |
| endless-six | 720p | after | 119.7 | 11.52 | 13.10 | 37.90 | 5/3590 | 1445 |
| endless-six | 1080p | after | 97.2 | 14.44 | 16.74 | 74.42 | 31/2916 | 1445 |
| endless-six | 1080p | fast | 105.6 | 12.98 | 14.71 | 80.18 | 8/3168 | 1445 |
| endless-six | 1080p | recheck | 147.2 | 10.90 | 12.75 | 23.06 | 4/4417 | 1445 |

## Interpretation and release gaps

The recheck repeated FAST on the highway after changing reward text warmup from unused 36 px Orbitron to the actual 42 px Barlow Condensed. The first wreck in chunk 14 coincided with the longest frame in both runs. That frame fell from 80.18 ms to 23.06 ms and its physics phase from 61.48 ms to 4.01 ms. A single repeat cannot isolate the font change from other run-to-run variation.

At native 1080p both routes improved at p99 while average FPS fell. In the heavier scene 193 of 2,336 frames missed the budget. Both 720p routes regressed at p99, especially visual-worst, which rose from 7.67 to 15.73 ms. FAST brought both 1080p output runs under budget at p99 with a softer world image. Every run had late frames. Sustained 60 FPS remains unverified. Repeat alternating builds on the same hardware with release settings, real audio, longer sessions and cold first wrecks before sign-off. Profile the 720p regression and the remaining 1080p spikes separately.

All 15 native capture scenarios passed. The local review at artifacts/harness/eight/production-review.html contains five browser-tested comparison sliders. The same local directory contains late-frames.csv and per-run frame traces. The captures establish visual coverage. Human playtests are still needed to assess motion comfort, sound, readability and the 8.5/10 target.
