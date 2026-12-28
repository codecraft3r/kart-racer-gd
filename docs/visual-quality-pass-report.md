# PAIN TAXI — 80:20 Visual Quality Pass Report

Branch: `codex/visual-quality-pass`  
Baseline: `a92e57d` (weapon-system round complete)  
Implementation commits: `82688c8`, `1b573af`, `6e2d398`, `d567f9b`, `3275a08`, `8e34487`, `46579c5`, `d03938a`, plus parent integration fixes through `9192e82` (documentation commits follow).

This pass implemented the eight high-leverage moves from [`pain-taxi-visual-direction.md`](pain-taxi-visual-direction.md): a restrained low-resolution presentation, consolidated taxi-cockpit HUD, shoulder aim camera, stronger driver/weapon silhouettes, value and contact-shadow cleanup, localized destruction wounds, pooled firing effects, and facade/framing variety.

## Shipped improvements

### Render grid and finish

- `RetroNeonCabShell`'s existing `PixelWorld` SubViewport now defaults to **2×** in both shipping scenes: 1280×720 renders the world at 640×360 and 1920×1080 at 960×540, then nearest-expands it while the HUD stays native. The camera post pass skips block sampling inside the already-small world viewport, avoiding double pixelation, while keeping the shareable 2D grade in `retropostprocessing_2d.gdshader`.
- The post grade was cleaned up rather than replaced: 32 color steps, dither cut from 0.18 to 0.06, softer vignette/shadow lift, 0.52 haze with 0.28 desaturation, highlight rolloff 0.55 and saturation 1.06. The parent changed the first worker default of 3× to 2× after rendered review showed 3× was too coarse at 1280×720.

### Taxi-cockpit HUD

- Added `ui/VisualTheme.cs` with shared ink/cream/coral/cyan/amber tokens, chamfered panel drawing and tab accents. Persistent shell and combat HUD information is consolidated into a top-left fare/health/timer panel with a slim quota strip, one centered objective banner and a bottom-right weapon/ammo/speed cluster; secondary status remains transient.
- Restyled the radar, speedometer, weapon readout and touch controls with the same shape grammar. The touch layout keeps the earlier 640×480/720×480 above-radar fallback. The FIRE pad now carries a crosshair mark, CAB/RLD/GAD have compact glyphs, and hit confirmation adds an expanding reticle ring/pop.
- Parent follow-up `9192e82` moved the `RELOADING` state out of the large ammo string so `0 / 3` and the reload label no longer clip. The final weapon panel is 316 px wide with the gadget bar shifted right.

### Aim camera and composition

- `TrackCamera` now uses an exponential combat blend at 12/s, a 0.9 m driver-side shoulder offset, a 0.15 m height drop, a 5° FOV pull and a 32 m combat look-ahead. Gun-Out keeps the camera behind the solved aim direction with the driver/muzzle lower-left and target centre-right; Street Stance frames the cab in the right foreground behind the driver.
- Added bounded `AddRecoil(strength)` with smooth decay and reduced-motion bypass, plus `CombatBlend`, `RecoilAmount` and state accessors. The new `tests/camera_aim_smoke_test.gd` / `CameraAimProbe` verifies rest, Gun-Out, recoil, Street Stance and reset invariants. The parent fixed the smoke's autoload-audio cleanup (`210d178`) after the full sweeper correctly rejected its first version's exit diagnostics.

### Driver and weapon silhouettes

- The handheld driver now reads as a broad-shouldered amber workwear figure with a cream chest/collar, dark cap and collar, larger head/neck, gripping forearms and hands, and distinct Gun-Out lean versus grounded Street Stance. Thin ink outlines are added through an inverted-hull next-pass on body parts and an expanded back-face outline surface in each merged weapon mesh; the lazy rig stays at one merged `MeshInstance3D` per weapon with no extra nodes.
- Handheld weapons are roughly 25–30% larger with three-mass silhouettes and a common dark gunmetal / cream highlight / emissive accent language: rotary Rattle Can, fat Problem Solver tube, twin-barrel Curbside Special, drum Pinball, forked Bounty Hook. IDs, muzzle anchors, aim math and merged-mesh structure are preserved. The baked neon cabriolet driver was retinted and `assets/coachworks/neon.res` rebuilt; its group-25 handoff remains intact.

### World value grouping, facades and foreground framing

- `CityBlockKit` groups windows into clustered runs instead of a uniformly lit grid, splits shells into stronger value bands and uses quieter family palettes. Existing collision, building counts and footprints are unchanged.
- New `world/ForegroundFraming.cs` adds deterministic shared-mesh MultiMesh clusters (palm pair + planter; lamp + bus shelter + hydrant; sign/planter variations) along the default city and Vancouver spawn corridors. Props have no gameplay collision or dynamic lights and stay batched.

### Lighting and contact shadows

- Added `world/ContactShadow.cs` and `contact_shadow.gdshader`: one shared radial quad material (no textures/lights/per-frame allocations) attached to karts, weapon pickups and bumper crates, snapped from ground contact normals and hidden when airborne/reset.
- Tuned road, sidewalk, ground and dusk shaders for a darker/cooler foreground, calmer wet sheen, muted ambient accents and fake top/side form shading. The parent's rendered review shows the cab and targets separating more clearly from the roadway.

### Localized destruction and staged release

- `facade_finish.gdshader` and `night_facade.gdshader` gained hit mask uniforms, deterministic noise/crack/scorch/edge logic and an intact-to-ruined damage term. City and landmark records retain up to two strongest local hits with bounded radii; stage kits moved to a three-tone cream/mid/dark-concrete palette with coral/cyan edge accents; `DebrisPool` gained pooled dust cards on stage transitions.
- **Integration defect found and fixed:** the worker's first MultiMesh custom-data implementation tinted all stage geometry red/pink in rendered captures. Godot multiplied the custom data into the vertex color path used by the stage material. Commit `7cdbbf9` removed all MultiMesh custom data, restored `preserve_vertex_color` mode for landmark stage meshes and moved hit masks to cloned per-batch shader materials with uniforms. Commit `96e51ef` reduced wound radii to keep them local (city 3.0 m base, landmark 3.2 m base). Rendered captures now show clean pale concrete, dark breach interiors and localized scorch/cracks on city stage 1 instead of flat red towers.
- Because stage batches can contain many city buildings, assignment of the uniform hit mask is applied only when a batch holds one structure; multi-instance city batches retain the three-tone geometry, stage silhouette changes and dust but not a per-instance shader mask. This avoids corrupting vertex colors and keeps material/uniform work bounded.

### Firing, impact and blast VFX

- `CombatVfx`/`CombatFeedback` now give each shot one white-hot core plus a weapon-accent halo/streak: larger muzzle star and barrel streak, short bright tracer ribbons, three to five pooled sparks and surface-tinted dust cards on impact, and a tighter blast with white core, coral shock ring, lower-noise pooled dust/smoke and large debris accents.
- `ProjectilePool` exposes a launch feedback hook and `CombatVfx` exposes `PulseHit`/`EmitPulseHit` for future HUD/camera wiring. Pools remain lazy and gameplay damage, aim, projectile and network semantics are unchanged.

## Verification

- `dotnet build kart_racer.sln --nologo --warnaserror` → **0 warnings, 0 errors** (`artifacts/visual-hudfix-build.log`).
- Final no-skip sweep `pwsh -NoProfile -File ./tools/dev.ps1 test -GodotPath godot.cmd` → **`SMOKE_EXIT=0`** (`artifacts/visual-full-sweep-final.log`): Godot import, all **47** discovered smoke scripts (including the new `camera_aim_smoke_test.gd`) and the 180-frame boot. The only error line is the repository-wide pre-existing 8-resource exit note from the boot stage. `COMBAT_TICK_ALLOC` reported **53,752 B / 240 calls = 224.0 B/tick** against the 1,000 B/tick guard (focused reruns ranged 224–320 B/tick).
- Focused combined runs after merges passed: `camera_aim_smoke_test.gd`, `combat_core_smoke_test.gd`, `combat_perf_hotspot_smoke_test.gd`, `weapon_system_smoke_test.gd`, `fleet_damage_smoke_test.gd`, `city_structure_smoke_test.gd`, `landmark_destruction_smoke_test.gd`, `vehicle_weapon_damage_smoke_test.gd`, `vancouver_map_smoke_test.gd`, `road_generation_smoke_test.gd`, `harbor_visual_smoke_test.gd`, `rival_gun_out_smoke_test.gd`, `hazard_replication_smoke_test.gd`, `progression_bounty_smoke_test.gd`, `ui_shell_smoke_test.gd`.
- One intermediate sweep failed `single_player_level_smoke_test.gd` on a second drop-off timeout. It then passed four standalone runs (1 initial rerun + 3 repeat runs) and the final full sweep; no product regression was reproduced. The camera smoke's resource leak was real and fixed with proper audio/host cleanup.
- Two-instance network checks still pass on the visual branch: default armed host `stance=1 ammo=35 hp=94 broken=1` / client `ammo=26 stance=0 broken=1` (`artifacts/visual-final-network.log`) and Street Stance host/client 7.29 m, 22 moves, position error 0.00, stance 3 (`artifacts/visual-final-street.log`).
- All ten final rendered galleries exited with zero errors/warnings: `artifacts/visual/visual-final/` contains `weapon-art/`, `touch-1280/`, `touch-800/`, `touch-640/`, `weapon-vfx/`, `city-destruction/`, `landmark-destruction/`, `vehicle-destruction/`, `vancouver/` and `rival-gunout/`. Captures were inspected at 1280×720, 800×600 and 640×480; the final 2× grid, single-driver handoff, staged concrete, localized city wound, weapon silhouettes, cockpit panels and muzzle glow are visible.

### Matched performance comparison

Same host/session, baseline `a92e57d` vs final visual branch; baseline summaries are in `artifacts/performance/visual-baseline-solo/`, `artifacts/performance/visual-baseline-visual/`, `artifacts/performance/visual-baseline-endless/` and `artifacts/performance/visual-baseline-combat/`; final summaries are in `artifacts/performance/visual-final-solo/`, `artifacts/performance/visual-final-visual/`, `artifacts/performance/visual-final-endless/` and `artifacts/performance/visual-final-combat/`.

| Scenario | Metric | Baseline `a92e57d` | Visual pass | Budget |
| --- | --- | ---: | ---: | --- |
| `solo-default` | frame p95 / p99 ms | 15.12 / 18.96 | **10.66 / 15.29** | under 16.67 p95 |
| `solo-default` | node p99 | 1,562 | **1,588** | 1,600 (99.2%) |
| `visual-worst` | frame p95 / p99 ms | 11.42 / 16.48 | **11.77 / 17.86** | under 16.67 p95 |
| `visual-worst` | node p99 | 1,698 | **1,730** | 1,750 (98.9%) |
| `endless-road` | frame p95 / p99 ms | 7.04 / 8.38 | **6.96 / 8.50** | under 16.67 p95 |
| `endless-road` | node p99 | 1,455 | **1,467** | 1,470 (99.8%) |

`tools/check-perf-budget.ps1` reports **Node count budget OK** on all three final scenarios. The visual pass adds 26 / 32 / 12 nodes respectively for contact shadows and framing clusters and remains within the structural ceilings, though headroom is now thin.

Rendered six-Rival stress (`artifacts/performance/visual-final-combat/` vs `artifacts/performance/visual-baseline-combat/`): baseline fired 16 shots for mean 9.59 ms / p95 12.12 / p99 14.99 / max 70.14, nodes p99 1,781, draws mean 217.8/p99 276; visual fired **40 shots** for mean **8.38 ms** / p95 **12.06** / p99 **14.78** / max 57.96, nodes p99 **1,818**, draws mean 269.5/p99 311. Both prewarmed 36/36 city and 27/27 landmark meshes. Hotspot averages: `CombatTick` 0.17 ms vs 0.21 baseline, `AimSolve` 0.075 vs 0.084, `DamageApply` avg 0.37 ms (max 19.65 over 54 calls) vs 0.007 ms (max 0.025 over 16), `BlastResolve` 7.86 vs 6.51 ms. `CombatTick`/`AimSolve` allocations in this probe were much higher than baseline because the visual run had acquired-target line-of-sight ray queries on far more frames (1.45 MB/1,201 ticks vs 76 KB/1,200); the deterministic weapon smoke guard, which runs the steady aim+fire path, measured 224.0 B/tick in the final full sweep (224–320 B/tick across focused reruns).

## Remaining gaps and next-pass work

1. **Grid is world-only.** The 3D world uses the 2× PixelWorld SubViewport, but HUD text and vector icons stay native resolution. Rendering UI through the same logical grid needs a deliberate HUD canvas scale/pixel-font pass; the current result is cohesive in shape/color but not literally one pixel raster for both layers.
2. **Hero art is still primitive.** Driver and weapons have stronger silhouette, color and outline treatment, but no skeletal animation/IK, cloth motion, fingers, secondary recoil animation or authored textures. Rival Gun-Out batch art remains simpler than the player rig.
3. **Localized masks are best-effort in batches.** A single-instance stage batch gets the shader hit mask; multi-building city batches use the three-tone geometric damage, silhouette stages and pooled dust. A reusable decal/projected-wound mesh would restore per-building masks without MultiMesh custom-data color corruption.
4. **Contact shadows are selective.** Karts, weapon pickups and bumper crates have shared contact shadows; street props, palms, framing clusters and landmarks do not. Foreground framing uses no collision and no lights.
5. **Unwired hooks.** `TrackCamera.AddRecoil` and `CombatVfx.PulseHit` are implemented but not yet called from firing/hit events; hit marker pop is wired in `CombatHudDraw`. The visual pass is first-pass art direction and needs human playtesting to tune camera offsets, framing density and VFX scale.
6. **Performance headroom.** All structural budgets pass, but `visual-worst` measured p99 17.86 ms in the matched sample (1.2 ms over the 60 Hz target, while p95 was 11.77 ms). Draw calls rose with framing/shadows/VFX. Next tuning should trim framing cluster node/surface count or merge contact-shadow meshes if budgets become noisy. One `single_player_level_smoke_test` timeout occurred once during integration and did not reproduce in four standalone runs or the final sweep.
7. **Existing platform gaps remain:** live-network AI still uses its legacy client route, lossy/latency conditions are not simulated, physical gamepad/touch hardware was not tested, and no push/merge was performed.

## Agent record

Eight implementation workers ran in isolated worktrees from `a92e57d` on the only confirmed-free Go model in the current catalog, `opencode-go/iceman-contributor-free`: `visual-camera-aim`, `visual-grid-post`, `visual-hud-cockpit`, `visual-driver-weapon-art`, `visual-world-framing`, `visual-lighting-shadow`, `visual-destruction-wounds`, and `visual-combat-vfx`. The first six-worker burst hit repeated `429 inference service overloaded` responses; six were stopped and queued while two ran at a time, then relaunched as slots freed. All eight completed and committed. Runs, PIDs, commits and outcomes are recorded in `C:\Users\Windows\Documents\Codex\2026-12-23\pain-taxi-weapons\workers.json`; logs and briefs are under `...\workers\visual-*`. Parent-owned integration found and fixed the destruction color regression, selected the default 2× grid, tightened wound radii, fixed reload-label clipping and camera-smoke teardown, ran all verification, and captured/inspected the final galleries.
