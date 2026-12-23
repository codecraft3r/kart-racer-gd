# Weapon System — Five-Hour Improvement Round Report

Round window: 2026-12-23 18:08–23:07 UTC  
Branch: `codex/weapon-system-round`  
Starting commit: `f5863c0` (first-round slice verified and recorded in [`weapon-system-implementation-report.md`](weapon-system-implementation-report.md))

## Shipped improvements

### Rival Gun-Out and shared AI firing

- `KartAIController` now runs a reaction-delayed Gun-Out state machine for armed Rivals (Gunner/Hustler): target acquisition excludes self, AI, dead/wrecked and non-hostile targets; aim settles through Acquiring → Aiming with deterministic per-archetype reaction, error and cadence; out-of-range or blocked grace, stun, depleted/non-handheld weapon, and wreck conditions duck back to Driving.
- `CombatDirector.TryFireAIRival` routes offline/server Rival shots through the real `WeaponRuntime` and `ExecuteShot` shared pipeline: real magazine/reserve use, spread/bloom/falloff, pellet/projectile/blast behavior, target lead, deterministic aim error, Gun-Out window arc validation, muzzle/cover validation, and real `DamageService` damage. It does not call legacy `Kart.ExecuteShot` for offline Rivals; live-network AI keeps the existing route.
- `RivalGunOutBatch` is one lazy shared visual node with three MultiMesh parts (torso, gun, flash) for up to 12 Rivals; no per-Rival/per-shot nodes. Torso and weapon lean out at the gunner window, follow the clamped aim direction, and flash on real shared shots.
- The smoke test exposed and fixed two real bugs: the gunner-side arc sign was inverted (left/front shots were rejected as cab-side), and out-of-range grace reset before it could accumulate. The muzzle/cover ray also now ignores the intended target rather than treating it as cover.

### Destructible landmarks

- All **9 original Vancouver landmarks** are now compact four-stage receivers with HP **180–600** (`steam_clock` 180, `art_gallery` 260, `marine_building` 420, `science_world` 440, `rogers_arena` 480, `canada_place` 520, `harbour_centre` 560, `bc_place` 600, `central_library` 380).
- A separate `LandmarkCollision` StaticBody3D + single concave shape adds per-kind AABB-derived boxes (24 wall vertices each, 0.15 m ray margin) without touching city collision. Direct hits resolve by oriented bounds; blasts collect landmark surfaces with distance falloff, cover, dedupe and structure caps. Stages rewrite only the affected box vertices (full → 70% → 35% → 0.6 m rubble).
- `LandmarkStageKit` lazily caches stripped, breached and rubble looks per landmark kind using shared vertex-colored material. Stage changes show bounded (max 4 per physics tick) `MultiMesh` batches and hide the original mesh; reset restores it. A prism elevation bug found during rendered review was fixed so collapsed towers sit at ground level.
- Added nodes: +3 persistent (`LandmarkDestruction`, `LandmarkCollision`, `CollisionShape3D`) plus lazy batched stage nodes after destruction.
- Landmark stage changes route through receiver namespace `2` in `CityCombatBridgeBinding`/`NetworkCombatBridge`, including late-join snapshots and client replica apply; they do not echo back on the client.

### Weapon-driven vehicle destruction

- `VehicleDestruction` adds a compact four-stage cab model (Intact → Cracked/dented → Stripped → Wrecked shell) driven by hull fraction (75%/45%/15%) and cumulative visual damage (20/55/100), whichever is higher. Localized front/rear/side/roof hits use `HitInfo.ImpactPoint`; ballistic/pellet/explosive/crush/fall weights apply, shock stuns only, and self/Auto-Flare-rejected/wreck-race hits do not advance visuals.
- `Kart.ApplyDamage` advances the state only after a real hull reduction. `CabDamage` and `CrownVictoriaDamage` reuse existing dent morphs, glass breaks, panel detach and debris limits with zero new gameplay nodes. Repair/respawn/shift reset restores intact state.
- New `tests/vehicle_weapon_damage_smoke_test.gd` passes `VEHICLE_WEAPON_DAMAGE_SUCCESS`; existing fleet damage/collision smokes remain green.

### Touch combat controls and HUD confirmation

- `CombatTouchControls` is a pure, allocation-light hit-tester/state helper. After the first touch, the existing HUD draw pass renders FIRE (hold, bottom-right), CAB (hold, bottom-left), RELOAD and GADGET (tap, left cluster), and a right-side “DRAG TO AIM” hint. Buttons take priority over the right aim zone; independent pointer indices allow holding FIRE while dragging aim with another finger.
- `CombatDirector` folds touch pointers into the same effective aim/fire/exit/reload/gadget values used by keyboard/gamepad and the network bridge. Focus loss, UI blocking and `ResetCombatRound` clear held/tap state. One-shot touch edges are consumed after being folded into the tick.
- `CombatHud`/`CombatFeedback` add deterministic 0.18 s hit confirmation: inward brackets on applied local hits, lethal X on destroyed targets, filtered to local hitscan/projectile/blast sources; no per-hit nodes, cleared on hide/reset, draws in the existing HUD control.

### Performance telemetry

- Appended `PerfHotspot` entries `CombatTick`, `AimSolve`, `DamageApply`, `BlastResolve`, `DestructionTick`, and `DebrisTick`; instrumented `CombatDirector`, `AimSolver`, `DamageService`, `BlastResolver`, `DestructibleWorld`, `CityBlockDestruction`, and `DebrisPool`.
- `HarnessProbe` exposes enable/reset/capture helpers; `tools/combat_perf_probe.gd` now runs the shipped Vancouver scene, seeds one destructible prop on the firing line, enables hotspots during the measured window, and writes hotspot rows into `combat-summary.json`.
- `tests/combat_perf_hotspot_smoke_test.gd` verifies counters, zero idle cost when disabled, and GDScript export.

### Network test and lifecycle hardening

- **Oil Slick replication:** `OilSlickHazard` has a `VisualOnly` replica mode with no monitoring/collision/damage/stun; it reuses cached cylinder mesh/material and expires after 12 s. A reliable fixed 44-byte `Gadget` event now carries authoritative origin/radius (validated in `NetworkCombatEnvelope`), server `FireGadget` broadcasts the real deployable spawn, and `CombatDirector.ApplyReplicatedGadget` creates one client-only visual replica while the server remains the only damage/stun authority. No new RPC or larger payload.
- `tests/network_combat_smoke_test.gd` / `tools/test_network_combat_local.ps1` now verify a real server Problem Solver shot produces a client ghost projectile (and no server ghost), add a three-peer `-LateJoin` flow (stance/ammo/driver snapshot + broken prop + Vancouver city/landmark snapshots), and add `-ArmedVancouver`, which waits for authoritative Active phase and controls before running the full client-intent → server-authoritative firing sequence on the shipped map. Default, `-CityOnly`, `-LateJoin`, `-LateJoin -CityOnly`, and `-ArmedVancouver` all pass.
- `MultiplayerManager.OnServerDisconnected` installs the offline peer before `ResetNetworkSession`, eliminating reset-time inactive-peer engine errors. The late-join client now exits when the host switches it to offline.
- City external snapshots now stamp live break revisions and support up to 4096 entries; receiver namespaces are isolated (`1` city blocks, `2` landmarks).

## Verification

All runs used Godot 4.6.3 Mono and .NET SDK 8.0.422 in the integration worktree.

- `dotnet build kart_racer.sln --nologo --warnaserror` → **0 warnings, 0 errors**.
- Full sweep `pwsh -NoProfile -File ./tools/dev.ps1 test -GodotPath godot.cmd` (no skips) → **`SMOKE_EXIT=0`**; final log `artifacts/full-smoke-round2-final2.log` (and `full-smoke-round2-final1.log` before Oil Slick replication). All **46** discovered smoke scripts passed, including `rival_gun_out_smoke_test.gd`, `vehicle_weapon_damage_smoke_test.gd`, `landmark_destruction_smoke_test.gd`, `hazard_replication_smoke_test.gd`, `combat_perf_hotspot_smoke_test.gd`, `city_structure_smoke_test.gd`, `network_combat_smoke_test.gd`, and `weapon_system_smoke_test.gd`; the 180-frame boot completed (repo-wide pre-existing audio exit note only).
- `tests/rival_gun_out_smoke_test.gd` → `PASS: rival gun-out smoke`: pure arc/lead/error/cadence/target probes plus live Rival acquire → shared shot → player damage → runtime ammo decrement → second shot → bounded nodes → out-of-range/stun/swap duck and no legacy fallback.
- `tests/landmark_destruction_smoke_test.gd` → `LANDMARK_DESTRUCTION_SMOKE_PASS` (9 landmarks, real ray/index, damage stage, reset).
- `tests/vehicle_weapon_damage_smoke_test.gd` → `VEHICLE_WEAPON_DAMAGE_SUCCESS` (55 checks, live player/Rival/restore, Crown GLB receiver).
- `tests/hazard_replication_smoke_test.gd` → `HAZARD_REPLICATION_SMOKE_PASS`: gadget envelope round-trip/invalid-coordinate rejection, visual replica lacks monitoring/collision/stun and expires, real server hazard stuns/slows an AI, and the director path creates exactly one replica with no host duplicate.
- `tests/weapon_system_smoke_test.gd` → `WEAPON_SYSTEM_SMOKE_SUCCESS` including simulated touch FIRE, multi-touch FIRE+aim, RELOAD, CAB and HUD hit confirmation.
- Two-instance modes after the final code: default armed `NETWORK_COMBAT_HOST_PASS stance=1 ammo=35 hp=94 broken=1` / `NETWORK_COMBAT_CLIENT_PASS ammo=26 stance=0 broken=1`; `-CityOnly` host/client city and landmark stage 1; `-LateJoin` and `-LateJoin -CityOnly` passed including late snapshot of host/client stance, ammo, driver state, broken prop, city and landmark stage; `-ArmedVancouver` passed `host stance=1 ammo=35 hp=94 broken=1 city_stage=1` / `client ammo=26 stance=0 broken=1 city_stage=1` with ghost-projectile checks.

### Matched rendered performance

OpenGL Compatibility, 1280×720, VSync off, Dummy audio, Debug C#. Baseline is `60903f7`; previous post is the first completed round. Full summaries: `artifacts/performance/round2-final/`.

| Scenario | Metric | Baseline | Round 1 | Round 2 (this worktree) | Budget |
| --- | --- | ---: | ---: | ---: | --- |
| `solo-default` | frame p95 / p99 ms | 13.99 / — | 10.09 / 15.52 | 13.99 / 15.82 | under 16.67 p95 |
| `solo-default` | node p99 | 1,441 | 1,565 | 1,568 | 1,600 |
| `visual-worst` | frame p95 / p99 ms | 9.98 / 13.90 | 11.40 / 13.76 | 13.22 / 16.91 | under 16.67 p95 |
| `visual-worst` | node p99 / draw avg | 1,585 / 181.5 | 1,704 / 174.5 | 1,707 / 176.6 | 1,750 |
| `endless-road` | frame p95 / p99 ms | 6.75 / 7.91 | 6.03 / 7.15 | 5.81 / 8.40 | under 16.67 p95 |
| `endless-road` | node p99 | 1,450 | 1,460 | 1,463 | 1,470 |

`tools/check-perf-budget.ps1` → **Node count budget OK** after round 2. `visual-worst` node p99 rose by exactly the three persistent landmark nodes; no budget files changed this round.

Rendered combat stress (`tools/combat_perf_probe.gd`, shipped Vancouver, 6 Rivals, 3 s warmup + 20 s, log `artifacts/performance/combat-six-round2/combat-summary.json`):

- Frame mean **4.84 ms**, p95 **7.53 ms**, p99 **9.40 ms**, max 19.74 ms; draw calls mean 218.4, p99 266; nodes p99 1,830, max 1,834; 15 shared shots; 13 breakables registered.
- Hotspots: `CombatTick` avg **0.149 ms**, max 2.399 ms over 1,200 calls; `AimSolve` avg **0.045 ms**, max 0.135 ms over 600 calls; `DamageApply` avg 0.572 ms/max 7.633 ms over 16 calls; `BlastResolve` avg 6.121 ms/max 7.794 ms over 2 calls. The two first-time blasts include lazy `CityBlockStageKit` mesh construction (one-time cost; later blasts are not separately isolated in this run). `process_ms` from Godot’s monitor is not used as evidence.

### Visual review

- `artifacts/visual/landmark-destruction-harbour-v2/` — Harbour Centre intact, pooled sparks on impact, stage 1 concrete stripped shell, stage 2 breached stub, stage 3 rubble/cleared site; all captured at 1280×720 and inspected.
- `artifacts/visual/vehicle-destruction/` — Rival cab intact → stage 1 → stage 2 → stage 3 under real Rattle Can fire.
- `artifacts/visual/rival-gunout-v3/` — Rival Gun-Out posture/aim and the shared-AI firing frame (gunner silhouette, muzzle flash/tracer, Rival label).
- `artifacts/visual/city-destruction-vfx2/` and `artifacts/visual/weapon-gallery-vfx/` remain the city/weapon reference captures.

## Remaining gaps after round 2

1. **Network AI and visual depth.** Live-network AI clients keep the dormant/legacy route (host/server AI can use the shared path); driver velocity and Street-stance walking are not covered by the automated two-instance check. Oil Slick now replicates visually; clients intentionally have no authoritative hazard damage/stun simulation.
2. **Input hardware and touch polish.** Gamepad/touch behavior is verified with pure helpers, simulated input events, and rendered touch HUD code; no physical gamepad/touchscreen was attached. Touch settings/haptics and full on-screen tutorial hints are not authored.
3. **Art.** Landmark stage meshes, Rival Gun-Out batch, driver rig and weapons are procedural low-poly primitives; no skeletal animation/IK or bespoke weapon art.
4. **Blast lazy-mesh spike.** First-time landmark/city stage mesh generation can appear inside the 2-sample `BlastResolve` maximum (~7.8 ms); steady-state combat p99 remains under 10 ms in the stress run. Pre-warming stage meshes or moving lazy construction outside the physics tick would remove that one-time spike.
5. **World streaming.** All 920 buildings and 9 landmarks are resident for the city; there is no per-chunk unload/reload state beyond `ResetAll` and Endless presentation hiding. Original `CityBlockDestruction`/`LandmarkDestruction` remain single-map fields.

## Agent record

Round-two workers: `touch-controls` (`iceman-contributor-free`), `vehicle-destruction`, `network-qa` and `network-armed` (`subq-savant-1.4-free`), `landmark-destruction`, `rival-gunout` and `oil-slick-replication` (`iceman-contributor-free`), plus a read-only `qa-round2` pass. All ran in isolated worktrees under `C:\Users\Windows\Documents\Codex\2026-12-23\pain-taxi-weapons\worktrees`; integration, bug fixes, verification, performance, galleries and this report are parent-owned. Handles and outcomes are in `workers.json`.
