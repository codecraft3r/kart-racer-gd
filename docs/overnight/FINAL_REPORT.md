# PAIN TAXI — Overnight Visual Hillclimb Final Report

**Branch:** `codex/aaa-visual-hillclimb`  
**Baseline commit:** `cc07f83`  
**Visual hillclimb code head:** `b14e12c`  
**Delivery addendum:** final commit on `codex/aaa-visual-hillclimb` adds explicit OpenCities/data credits, `ATTRIBUTION.json`, the PCK contents audit and refreshed verification evidence only; world, gameplay and performance code are unchanged from `b14e12c`.  
**Deliverable bundle:** `artifacts/overnight/`  
**Status:** Complete and locally verified. Nothing was pushed or deployed.

## Result in one page

The shipped Downtown Vancouver scene now uses the free, open-source OpenCities 3D map of Vancouver as its visual world while preserving PAIN TAXI's Godot 4.6.3 Mono C# architecture, Jolt physics, GL Compatibility renderer, controls, handling, route graph, collision boundary, modes, multiplayer and reduced-motion behavior.

The city grew from 920 procedural boxes into 806 OpenCities base buildings, 2,998 detailed sections and three landmark models, with 8,637 real road ribbons, disjoint shoreline/water/piers/parks, 10,486 street-tree records, 122 spatial building chunks, tiled sidewalks, 34,730 triangles of curbs and ladder crosswalks, a retuned four-shift sky/color grade, a compact 720p HUD with countdown/GO feedback, and grounded rear-wheel dust.

Matched evidence shows a large visible jump. The candidate won **10/10 randomized-label A/B pairs**. Weighted rubric score rose from **55.3/100** to **77.0/100**. Full-speed physics telemetry is **identical in every column and every tick** (max delta 0.0 across 1,320 rows), including after the ground-layer/fog fix. Final native 1920×1080 performance held **59.90 fps average, 19.81 ms p99, 9.19 ms GPU, 168.4 draw calls, 888.9 MB working set**. Final native 1280×720 held **59.86 fps, 21.29 ms p99, 6.10 ms GPU, 819.4 MB**. Zero frames exceeded 33 ms in either native run.

| Gate | Result |
| --- | --- |
| C# build (`--warnaserror`) | PASS, 0 warnings / 0 errors |
| Automated smoke suite | **41/41 passed**, plus import and 180-frame boot |
| Rendered full harness | **15/15 scenarios, 201/201 assertions** on both baseline and final |
| Input-driven fare completion on Vancouver | **PASS**, one full fare delivered by controls only, 102 street waypoints, $960 payout |
| Full-speed baseline/final telemetry | **Identical**, 1,320/1,320 rows × 15 columns |
| Native 1080p quiet performance | **PASS**, ~60 fps, zero frames >33 ms |
| Native 720p quiet performance | **PASS**, 60 fps, zero frames >33 ms |
| Controller mapping / window resizing | Simulated joypad + keyboard PASS; live 960×540 / 720p / 1080p resize PASS |
| Multiplayer two-instance loopback | 3 clean complete passes; one earlier marginal 0.75 m convergence miss disclosed |
| OpenCities attribution | MIT code, ODbL/OGL data licenses, `ATTRIBUTION.json`, on-screen credits and PCK contents audit passed |
| Push / deploy | None |

## Primary before/after media

| Deliverable | Path | Notes |
| --- | --- | --- |
| Cinematic before/after comparison | `artifacts/overnight/videos/before_after_cinematic_comparison.mp4` | 1920×1080, 60 fps, 22.7 s side-by-side matched route, labelled source commits and headline metrics |
| Unedited baseline walkthrough | `artifacts/overnight/videos/before_baseline_cc07f83.avi` | Raw Movie Maker AVI, 1362 frames, 22.7 s, 1280×720@60 + PCM |
| Unedited final walkthrough | `artifacts/overnight/videos/after_final_b14e12c.avi` | Raw Movie Maker AVI from final runtime code, 1362 frames, 22.7 s, 1280×720@60 + PCM |
| Viewing copies | `before_baseline_view.mp4`, `after_final_view.mp4` | Full-length H.264/AAC conversions of the raw AVI evidence, no cuts or retiming |
| Matched locked/holdout sheets | `artifacts/overnight/reviews/sheet_locked_before_after.jpg`, `sheet_holdout_before_after.jpg` | 12 locked + 6 holdout views, 1280×720, seed 1337 |
| Individual matched pairs | `artifacts/overnight/reviews/comparison_*.jpg` | Same camera/state/resolution, labelled BEFORE/AFTER |
| Randomized blind pairs | `artifacts/overnight/reviews/blind/` | 10 shuffled A/B pairs plus sealed mapping JSON |
| Countdown/GO beat | `artifacts/overnight/reviews/sheet_countdown_final.jpg` | Live 3 / 2 / 1 / GO frames from final build |
| Rendered state sheet | `artifacts/overnight/harness/sheet_full.png` | 15 menu/gameplay/mode/settings/results/lobby states |
| Baseline state sheet | `artifacts/overnight/harness_baseline/sheet_full.png` | Matched 15-state baseline harness at `cc07f83`, 201/201 assertions |
| Raw view sets | `artifacts/overnight/views/{before,after,countdown}/` | 18 baseline PNGs, 18 final PNGs, 4 countdown PNGs + manifests |

## What changed

### OpenCities Vancouver world

- Added `tools/build_opencities_vancouver.py`, which aligns OpenCities Vancouver (`places/ca/vancouver`) to the game's existing origin and produces a 33.7 MB binary bundle and manifest.
- Added `world/OpenCitiesVancouver.cs`, loading through `Godot.FileAccess` for export compatibility. Near buildings use 72 chunks at 384 m, far buildings use 50 chunks at 640 m, and each chunk carries position, normal, UV, baked color, facade code, seed and total height.
- OpenCities now supplies visual buildings, roof sections, Canada Place, BC Place, Science World, 8,637 road ribbons, land, water, piers, parks, and 10,486 street-tree records. Ground families are baked as disjoint visible regions in priority order piers > water > green > land. Six layered gameplay landmarks remain, with clearances around their footprints and a 36 m northwest approach to Harbour Centre. The three replaced landmark nodes remain as logical anchors for cameras and minimap lookup.
- The gameplay road graph (727 roads, 263 intersections), spawn, pickup zones, repair bays, street blades, street lamps, promenade crowds, boundary and 8,502-triangle collision remain intact.
- The credits screen now explicitly names **OpenCities (MIT)** and the **OpenStreetMap contributors / City of Vancouver / LidarBC** data sources in two fitted rows, and `assets/maps/opencities_vancouver/ATTRIBUTION.json` ships as a machine-readable resource asserted by the Vancouver map smoke test.
- Corrected five defects found during integration: double-halved OpenCities road widths, swapped point-roof axes, Godot-normalized tangent metadata erasing facade detail, overlapping landmark geometry, and overlapping crosswalk bars.
- Fixed a verified aerial depth bug after integration QA: 100% of water and park polygons overlap land in OpenCities source data, while a visual CSG floor and horizon water plane also fought the flat layers at 840 m. The converter now bakes disjoint visible layers; the CSG floor stays collidable at y=0 but is visually transparent; the horizon fill sits below the map; and Vancouver fog scale was reduced from 0.22 to 0.12. Repeated whole-island captures now hold the same coastline and city instead of switching between pink land and blue water.

### Lighting, materials and motion

- `opencities_facade.gdshader` adds baked-window families, blinds/interior lights, storefront bands, parapets, crown lights, sloped-sail seams, upper-floor falloff and cyan/magenta street bounce. The richer eight-color coastal-neon wall palette avoids the original pale wall wash.
- `opencities_ground.gdshader` adds 3.6 m sidewalk slabs, dark joints, distance fade, muted inlay bands and separate natural park/varied wetness controls. Roads reuse the proven wet `vancouver_road.gdshader` and 512² light/palm-shadow map.
- `opencities_tree.gdshader` and runtime tree meshes add broadleaf and conifer street trees in 420 m visibility batches while existing hand-placed palm bands keep the palm silhouette.
- E06 retuned `dusk.gdshader` and the live atmosphere methods for four distinct moods: neon sunset, blue-violet night, slate storm and crimson alert. Haze, saturation, exposure, bloom and highlights were reduced where they flattened depth. Clipped highlight share dropped across most views; final shift tours show four clearly different lighting moods. E10 then reduced Vancouver fog density scale to 0.12 for clearer aerial/coastline read while keeping street-level haze.
- E05 adds two CPUParticles rear-wheel dust emitters (28 particles maximum) with procedural smoke shading, plus clearer drift/braking/boost tire-ribbon response. Reduced motion disables dust motion and spark jitter.
- E04 compacts the 720p HUD/results spacing while keeping all state names and controls, and adds restrained 3/2/1 countdown pops with a short GO cue and reduced-motion static fallback.
- E07 adds 32,840 curb triangles and 1,890 crosswalk triangles in two merged draw calls. The parent corrected bar stacking into a three-rung ladder orientation and toned paint toward worn grey.

## Performance summary

Quiet `visual-worst` scenario, six live rivals, seed 1337, 4 s warm-up + 10 s measured, native 100% 3D rendering on Intel Iris Xe, 8 logical CPUs, 15.73 GB host RAM. Full table, raw paths and preset measurements are in `docs/overnight/PERFORMANCE.md`.

| Resolution | Version | Avg FPS | p50 | p95 | p99 | GPU avg | Draws | Working set |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 1280×720 | Baseline `cc07f83` | 59.80 | 16.67 ms | 18.09 ms | 21.77 ms | 9.08 ms | 170.2 | 733.1 MB |
| 1280×720 | Final | **59.86** | 16.72 ms | 19.28 ms | **21.29 ms** | **6.10 ms** | 168.4 | 819.4 MB |
| 1920×1080 | Baseline `cc07f83` | 59.70 | 16.66 ms | 17.95 ms | 21.11 ms | 10.46 ms | 170.1 | 790.3 MB |
| 1920×1080 | Final | **59.90** | 16.63 ms | 17.85 ms | **19.81 ms** | **9.19 ms** | 168.4 | 888.9 MB |

Both final native runs produced zero frames slower than 33 ms. Static new visual geometry totals about 267k triangles across buildings, roads, disjoint ground and street detail, plus instanced trees, offset by removing the old procedural building/property batches and hiding the visual CSG floor, so draw calls fell by two and node count fell by 86. The measured working set stays below 0.9 GB, appropriate for the 8 GB target budget. The host itself has 16 GB installed and is disclosed as such.

Existing display controls cover presets. Final measured native 100%, Balanced 82% 3D and Retro 4× presets hold about 60 fps at 720p and 1080p. Native and Balanced82 recorded zero >33 ms frames; Retro 4× at 720p had one 33.02 ms edge frame while its 1080p run had zero. Raw outlier runs are retained alongside clean runs. The explicit visual-quality versus frame-time Pareto frontier is in `docs/overnight/PARETO.md`.

## Experiment ranking and failed experiments

Full register with commits, files, evidence and per-experiment outcomes is in `docs/overnight/EXPERIMENTS.md`.

| Rank | Experiment | Visual benefit / effort | Decision |
| ---: | --- | --- | --- |
| 1 | OpenCities visual map integration | Very high / high | Kept |
| 2 | Sky, haze and per-shift atmosphere (E06) | Medium-high / low | Kept |
| 3 | HUD compaction and countdown/GO beat (E04) | Medium / low-medium | Kept |
| 4 | Curbs and ladder crosswalks (E07) | Medium / medium | Kept after parent orientation/brightness fix |
| 5 | Ground-layer disjoint bake, depth stabilization and fog clarity (E10) | High temporal stability / medium | Kept, fixed verified aerial defect |
| 6 | Grounded wheel dust and ribbon clarity (E05) | Low-medium / low | Kept |
| 7 | Asphalt grain, rubber wear, seams and patch dissolve (E08) | Very low at 720p / medium | Reverted after p99/max regression |
| 8 | Extra facade sheen, rims, joints and stain depth (E09) | Low-medium / medium-high ALU | Reverted after p99 regression |
| 9 | Wheel-contact patches and under-cab balance (E03) | Negligible at 720p | Reverted |
| 10 | Postprocess-only haze/highlight retune (E01) | Negligible on live gameplay | Reverted |

The failed experiments remain documented with their captures and reasons. E03 changed 0.002–0.05/255 mean pixels and was not worth retaining. E01 changed only 0.00–0.41/255 in matched gameplay views because live atmosphere parameters override its defaults, so the real correction moved into E06.

## Blind review and scoring

Protocol, pair scores, unblinded mapping and weighted rubric are in `docs/overnight/BLIND_REVIEW.md`.

- 10 pairs shuffled with seed `20261225`, with candidate placed on the right in six pairs and on the left in four.
- Candidate preferred in **10/10** pairs.
- Baseline **55.3/100**, final **77.0/100**.
- Component scores baseline → final: lighting/materials/grounding 9.5→17.5 of 25, art direction/polish 9.8→15.8 of 20, track readability 12.2→14.8 of 20, motion response 10.2→12.2 of 15, composition/depth 5.1→8.0 of 10, temporal stability 8.5→8.7 of 10.
- Disclosure: the parent inspected captures during integration, so hidden labels/random order reduced but did not eliminate familiarity. Text-only workers made no image-quality claims. Holdout views were inspected during QA; H01 was used to fix Harbour Centre occlusion before final capture.

## Regression, input and modes

Details and logs are in `docs/overnight/REGRESSION.md`.

- `.\tools\dev.ps1 test`: exit 0, all 41 smoke tests plus import and runtime boot.
- Rendered `full` harness: 15/15 scenarios and 201/201 assertions passed, including menus, gameplay, drift, boost, Endless, vehicles, boarding, dropoff, repair, pause, settings, credits, results, multiplayer lobby and city overview.
- Final credits/attribution polish was rechecked by `full_suite_final4.log` (exit 0, 41/41 smoke tests, 30-check Vancouver map test) and a refreshed full harness run (`20261225-015522975-be0341d3`, 15/15, 201/201). The refreshed credits frame shows all credit rows fully inside the panel at 720p.
- The matched baseline `full` harness also passed 15/15 and 201/201 assertions, covering every state before/after.
- An actual input-driven fare on shipped Vancouver boarded the opening Burrard passenger, followed 102 A* waypoints and stopped at the destination for a $960 payout with only move controls. Complete fare/shift tests additionally verify quota clear into intermission, pit repair, raised quotas, time expiry into run over and retry.
- The final 22.7 s input-driven drive has identical telemetry to baseline across launch, turns, drift, brake, collision/health loss, recovery and finish.
- Simulated physical keyboard and joypad events drove the real kart and mapped every required control, including drift and boost. No physical controller was attached.
- Live window resize passed at 960×540, 1280×720 and 1920×1080 with stable 16:9 HUD safe areas.
- Two-instance ENet host + two clients passed fully on three runs, including the final build, with reconnect, panel, repair, weapon and seated-passenger sync. One earlier run narrowly missed a 0.75 m convergence tolerance and is reported as a timing-sensitive flake.

## Reusable components

| Component | Reuse value |
| --- | --- |
| `tools/build_opencities_vancouver.py`, manifest schema, `OpenCitiesVancouver.cs` | Any OpenCities place can be aligned, filtered, baked and loaded into another track with the same coordinate contract |
| `opencities_facade.gdshader`, `opencities_ground.gdshader`, `opencities_tree.gdshader` | Atmosphere-aware unshaded material family for stylized dense cities in GL Compatibility |
| `world/VancouverStreetDetail.cs` and shader | Generic collision-neutral curb/crosswalk batching from any `VancouverMap` road graph |
| `DrivingVfx.cs` dust/ribbon additions and `drivefx_smoke.gdshader` | Pooled low-particle grounded smoke and skid cues with reduced-motion gating |
| `tools/overnight_views.gd`, `overnight_drive_tour.gd`, `overnight_countdown.gd` | Deterministic locked/holdout captures, input-driven movie/telemetry walkthrough and countdown proof |
| `drive_delivery_vancouver.gd`, matched baseline harness, `PARETO.md` | Input-only full-fare regression on the shipped city and explicit before/after performance/quality evidence |
| `work/overnight/scripts/` (copied in `artifacts/overnight/scripts/`) | Perf percentile analysis, review/blind-pair generator, controller and resize checks |

## Known limitations and outstanding improvements

1. **Collision is visually approximate.** The original 8,502-triangle collision and routing graph were preserved per the brief. OpenCities footprints and parts do not one-to-one match the old 920 building boxes, so off-road corner clipping or invisible building boxes remain possible away from the carriageway. The next major gameplay-safe project is generating OC-aligned convex colliders and validating every pickup, AI route and drift corridor.
2. **Materials remain stylized and unshaded.** Facades, ground, landmarks and trees use painted lighting approximations in GL Compatibility. Real dynamic shadows, contact AO, probes or screen-space reflections were not added. A later lower-cost baked occlusion or light-probe pass is the strongest remaining fidelity opportunity.
3. **Landmark/rooftop detail can go further.** Landmark clearances create open approaches, and roofs have no HVAC/water-tank clutter. Plazas, rooftop units, street furniture and road brake-rubber/seam patterns would deepen human-scale detail.
4. **Street detail is deliberately bounded.** 193/263 intersections receive 945 crosswalk bars; 70 lack a qualifying approach. Curbs use clipped gaps rather than fully rounded junction geometry, and repair-bay gap skips were zero because no midpoint fell inside the exclusion radius.
5. **Terrain stays flat.** OpenCities hills/decks were not baked into collision or road elevation in this pass, preserving handling and all gameplay routes.
6. **Blindness and per-experiment perf are partial.** The parent saw intermediate captures and holdouts were used during QA. E08/E09 received isolated 1080p candidate measurements; E04/E05/E06/E07 were assessed primarily through the combined quiet measurement rather than separate per-experiment runs.
7. **Full export remains unverified; PCK contents passed audit.** No export preset is committed and Godot export templates are not installed, so an executable/Web export was not built or launched end to end. A temporary Windows Desktop pack produced a 371,935,700-byte PCK (1,581 entries); `pck_audit.py` verified all nine OpenCities map binaries/manifests plus `ATTRIBUTION.json` byte-for-byte against source (10/10). Managed DLLs are external to PCK, and non-resource `.md`/`.txt` license texts are excluded by `all_resources`; a real CI export preset must include `*.bin` and ship the license texts or equivalent attribution alongside the build. Temporary preset and PCK were removed. Runtime loads through `Godot.FileAccess`, and `.gitattributes` marks `*.bin binary`.
8. **Hardware caveats.** The host has 16 GB RAM and Intel Iris Xe, not a physical 8 GB machine. Controller proof used injected Godot joypad events rather than a physical pad. Multiplayer had one marginal convergence flake before three clean passes.

## Worker and provider accounting

Fourteen workers ran on OpenCode Go model `opencode-go/iceman-contributor-free`: four read-only scouts, one capture-tool worker, one OpenCities converter worker, and eight visual experiments (E01, E03, E04, E05, E06, E07, E08, E09). Logs record 419 completed steps and **$0.00 provider cost**. No Command Code or Mistral Vibe fallback was used. All workers used separate worktrees or read-only copies and exclusive owned paths. Parent performed integration, vision review, verification, performance measurement and delivery.

## Reproduce

```powershell
dotnet build kart_racer.sln --nologo --warnaserror
.\tools\dev.ps1 test
.\tools\dev.ps1 capture -Suite full -Resolution 1280x720 -Output work/overnight/final/harness_full
```

Rendered capture commands and exact paths are in `docs/overnight/PERFORMANCE.md`, `REGRESSION.md`, `EXPERIMENTS.md`, `BLIND_REVIEW.md`, `PARETO.md`, and `docs/overnight/opencities_vancouver.md`. Every curated deliverable is indexed in `artifacts/overnight/README.md`.
