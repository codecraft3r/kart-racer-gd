# Driver-Out Weapon System — Implementation Round Report

Date: 2026-12-23  
Branch: `codex/weapon-system-round`  
Worktree: `C:\Users\Windows\Documents\Codex\2026-12-23\pain-taxi-weapons\integration`  
Design source: [`weapon-system-design.md`](weapon-system-design.md)

## Delivered slice

The implementation round built a complete solo/offline vertical slice of the design while preserving the existing driving physics, economy, passenger, race-mode, and legacy multiplayer paths.

### Aiming and shooting

- `CombatDirector` owns the shared combat pipeline and is created by `GameManager`. Combat-only nodes and the driver rig build lazily on the first combat input so ordinary driving and Endless Road keep their baseline scene graph and frame cost.
- `AimSolver` supports mouse, gamepad, and touch assist tables, a 32-candidate cap, line-of-sight and muzzle validation, sticky acquisition, target lead, hostile/breakable/pickup priorities, and distinct reticle states. The shooter's own cab is excluded from aim rays.
- `ShotResolver` handles deterministic hitscan pellets, falloff, up to eight pellets and hits, and allows shotgun pellets from one shell to stack on the same `DamageRootId` while direct-plus-blast pairs still dedupe.
- `ProjectilePool` preallocates two actors and grows lazily to the 24-projectile cap. Trail lights are created on first launch. `ProjectileActor` handles swept collisions, arming, fixed-speed lobs, bounce/fuse, and direct plus blast handoff.
- `BlastResolver` applies bounded 32-candidate sphere queries, closest-point falloff, cover rays, root dedupe, and the eight-root cap.
- `DamageService` is the single damage entry point for new receivers. `Kart.ApplyDamage`, `DriverActor.ApplyDamage`, `DestructibleProp.ApplyDamage`, `WeaponPickup.ApplyDamage`, and `BumperCrate.ApplyDamage` return structured `DamageResult`s. Auto-Flare intercepts the first qualifying explosive hit inside `Kart.ApplyDamage`.

### Driver stances and camera

- `StanceController` implements Driving, Gun-Out, Braking-to-Exit, Street Stance, Return Dash, and Knocked Down, with quick-fire, sustained automatic fire in Street Stance, 16 m/s² auto-brake, 9 m tether, 10 m recall, collision-checked return dash, and driver-health knockout recovery.
- `DriverRig` is a cached low-poly rig with distinct models for Rattle Can, Problem Solver, Curbside Special, Pinball, Bounty Hook, and a generic armed fallback. The weapon socket is bladed outward in Street Stance so the held weapon reads clearly from the shoulder camera, and the rig builds lazily on first combat entry.
- `DriverActor` is a 60 HP `CharacterBody3D` with 4.6 m/s walk, 2.4 m/s aiming walk, floor snap, tether, knockback, and tether-recall events. It is active only while outside the cab.
- `TrackCamera` blends Gun-Out and Street Stance views into the existing chase camera; the cab-hold and tether remain real physics states.
- `InputBindings` adds Aim (Q or RMB), Enter/Exit (E), Reload (R), and Gadget (G). The UI shell releases pointer capture when gameplay is no longer active.

### Weapons and gadgets

- Handhelds on the shared pipeline: **Rattle Can** (`rattle_mg`, legacy `assault` alias), **Problem Solver** (`problem_rpg`, legacy `rocket` alias), **Curbside Special** (`side_flak` ID preserved), **Pinball** (`pinball_gl`), and **Bounty Hook** (`magnet_harpoon`).
- Cab gadgets: **EMP Shunt** uses the new radial registry pulse; **EMP Horn** and **Oil Slick** remain on their legacy craftable path and are reached by the new gadget input. Bounty Hook restores its slow, pull impulse, cash bounty, and Scrap bounty through the projectile impact event.
- Pinball solves a fixed-speed low arc to the current aim point; its first impact with a combat receiver detonates directly, while a world bounce is followed by detonation on the next contact.
- Pickup rotation now includes Rattle Can, Problem Solver, and Pinball; existing Rocket/Assault pickups map to canonical IDs. `WeaponCatalog`/`WeaponRules` preserve the old economy/craft APIs while adding resolved stats, Mk.II modifiers, reload/magazine/reserve state, bloom, falloff, and blast helpers.

### Destruction

- `DestructibleWorld`, `DestructibleProp`, `DebrisPool`, `DestructibleProfile`, and `StreetBreakableKit` provide tiered breakables, material multipliers, stage visuals, stage colliders, bounded visual-update processing, respawn/reset, and a 192-fragment/64-mark pooled MultiMesh debris system.
- The city seeds twelve street breakables: hydrant, neon sign, weapon crate, shop window, four-stage storefront, four-stage building facade, plus six intersection props (hydrants, chairs, planters, crate, lamp).
- `StorefrontDestructionKit` adds cached four-stage storefront and facade meshes/shapes/materials (T3, structure-part policy, no timed respawn). These are standalone authored facade pieces; they do not collapse the original city-block MultiMesh instances yet.
- `WeaponPickup` and `BumperCrate` have real `StaticBody3D` hitboxes and health, so shooting a crate denies the pickup until its normal respawn window. Their hitboxes add two nodes per pickup; this tradeoff is recorded in the updated structural budget.
- `ReleaseCaches`/fallback-cache cleanup runs on scene exit; smoke tests report no leaked RID/ObjectDB diagnostics.

## Verification

Focused commands run in the integration worktree:

- `dotnet build kart_racer.sln --nologo --warnaserror` — passes with 0 warnings and 0 errors.
- `tests/combat_core_smoke_test.gd` — `COMBAT_CORE_SMOKE_PASS`: weapon rules/runtime, weapon probe, damage pipeline, destruction probe, storefront probe.
- `tests/weapon_system_smoke_test.gd` — `WEAPON_SYSTEM_SMOKE_SUCCESS`: Gun-Out Rattle Can damage, quick-fire, Street Stance activation/fire, return dash, destructible hydrant + debris, destructible Pinball pickup and pickup crate, solved Pinball blast, pooled RPG hit on Interceptor.
- `tests/progression_bounty_smoke_test.gd` — `PROGRESSION_BOUNTY_SMOKE_SUCCESS` (legacy EMP Shunt contract preserved).
- `tests/chop_shop_weapons_smoke_test.gd` — `CHOP_SHOP_SMOKE_PASS` (craft/equip/observe API preserved).
- `tests/combat_core_smoke_test.gd` and `tests/weapon_system_smoke_test.gd` both exit without leak diagnostics.

The final clean sweep `pwsh -NoProfile -File ./tools/dev.ps1 test -GodotPath godot.cmd -SkipWorldGenerationSmoke` exited `0` (`SMOKE_EXIT=0`) on commit `d00976d`; its full log is `artifacts/full-smoke-final3.log`. All discovered `*smoke_test.gd` scripts passed with diagnostic checking; the separate non-gating 180-frame boot printed its existing audio-resource exit note.

## Performance evidence

All measurements below are rendered OpenGL Compatibility runs at 1280×720, VSync disabled, dummy audio, Debug C# assembly, on the same machine. Baseline is detached worktree `worktrees/perf-baseline` at `60903f7`; post is the integration worktree.

| Scenario | Metric | Baseline | Post | Budget |
| --- | --- | ---: | ---: | --- |
| `visual-worst` city, 6 Rivals, 20 s | p95 frame ms | 9.98 | 9.94–11.68 across two runs | under 16.67 |
| `visual-worst` city | wall FPS | 211.6 | 196.8–208.2 | — |
| `visual-worst` city | node count p99 | 1,585 | 1,701–1,718 | 1,750 (deliberately raised from 1,650) |
| `visual-worst` city | draw calls avg | 181.5 | 180.8–181.4 | no regression |
| `solo-default` city, 12 s | node count p99 | 1,441 | 1,557 | 1,600 (raised from 1,400; baseline already exceeded old cap) |
| `endless-road`, 12 s | node count p99 | 1,430 | 1,439 | 1,450, passes |
| `endless-road` | p95 frame ms | 5.02 | 4.22 | under 16.67 |
| `combat-six` stress, 3 s warmup + 20 s | p95 / p99 / mean frame ms | — | 6.90 / 8.69 / 4.89 | under 16.67 |
| `combat-six` stress | shots / broken props | — | 45 / 2 | — |

Changes to `perf/budgets.json` are limited to the two city structural ceilings (`solo-default` 1,400 → 1,600; `visual-worst` 1,650 → 1,750) with the measured baseline and post counts documented in the file. Endless Road and Endless Six ceilings were not raised. The combat stress run (`tools/combat_perf_probe.gd`) cycles Rattle Can, Curbside Special, and Problem Solver with six live Rivals and reports `COMBAT_PERF_SUMMARY` in `artifacts/performance/combat-six-final/combat-summary.json`.

Visual review captures are in `artifacts/visual/weapon-gallery/` inside the integration worktree:

- `01_gunout_rattle.png` — Gun-Out with Rattle Can reticle and Rival target.
- `02_street_stance.png` — driver beside the parked cab holding Curbside Special at the neon breakable.
- `03_street_fire.png` — Street Stance firing frame with muzzle weapon silhouette.
- `04_rpg_impact.png` / `05_rpg_debris.png` — Problem Solver impact and pooled debris/rubble state.

## Known gaps and next round

1. **Multiplayer combat bridge.** `CombatDirector` stays on the legacy networked firing path when a live network peer exists; the new stances, pooled projectile visuals, and break deltas are not replicated by RPCs yet. `GameManager.Weapon` now replicates a `Reserve` field, but a dedicated server-authoritative combat input/fire/break bridge is still required for full multiplayer parity.
2. **City-wide T3 streaming.** Storefront and facade pieces are authored, tested, and placed near the coastal start. The 76 city-block MultiMesh buildings still use their existing static world colliders; converting every block to chunk-indexed four-stage visuals/colliders, including Endless Road unload/reset, remains a larger content/runtime task.
3. **Rival dismounts and on-foot AI.** Rivals stay in their cabs. Only the local player has an active `DriverActor`; scripted/boss dismounts are not authored.
4. **Gamepad/touch aim polish.** Mouse capture and aim/pitch accumulation are wired. Keyboard actions and RMB aim are bound, but right-stick/touch aim zones and on-screen control hints have not been validated on a device.
5. **Rig and art.** The driver and weapon silhouettes use cached primitive meshes and procedural pivot animation; there is no skeletal rig, IK, or bespoke weapon art. The weapon read is now clear in the gallery crops, and remaining animation polish is visual-only.
6. **Documentation/tooling.** `PerfProbe`-style fine-grained timings for `AimSolver`/`DamageService` alone were not added; the combined combat stress run provides the frame-level evidence. A reusable combat scene state in `tests/harness/scenarios.json` would make future harness captures one command.

