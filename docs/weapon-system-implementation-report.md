# Driver-Out Weapon System — Implementation Round Report

Date: 2026-12-23  
Branch: `codex/weapon-system-round`  
Worktree: `C:\Users\Windows\Documents\Codex\2026-12-23\pain-taxi-weapons\integration`  
Design source: [`weapon-system-design.md`](weapon-system-design.md)

## Delivered scope

The round implements the design as a playable vertical slice with a broader second pass: the original city-block buildings are now four-stage targets, live multiplayer uses a server-authoritative combat bridge, city-stage and prop break deltas replicate, and pooled VFX plus controller/touch aiming are wired into `CombatDirector`.

### Aiming, input, and shooting

- `CombatDirector` owns the shared combat pipeline and is created by `GameManager`. Combat services, the driver rig, HUD, VFX, and network bridge build lazily; solo Driving and Endless Road keep the baseline script graph.
- `AimSolver` supports mouse, gamepad, and touch assist tables (4°/8°/10°), 32 candidates, own-cab exclusion, lead, LOS/muzzle checks, velocity/threat scoring, and four reticle states.
- `CombatAimInput` routes mouse motion, right-stick `aim_left/right/up/down`, and right-zone touch drag into shared yaw/pitch angles. Manual input suspends assist for 0.35 s instead of disabling it permanently; `AimQuery` uses the active `AimInputMode`.
- `InputBindings` supplies RMB/LMB aim/fire, gamepad LT/RT, Y/X/RB, and the four right-stick actions while preserving keyboard rebinding.
- `ShotResolver` resolves deterministic hitscan pellets with falloff, stacking shotgun pellets on a root, and emits `ImpactResolved` for feedback. `ProjectilePool`/`ProjectileActor` handle swept flight, arming, one bounce, fixed-speed lob solves, and direct plus blast handoff; `BlastResolver` applies bounded 32-candidate falloff, cover, root dedupe, and eight-root structure caps; `DamageService` is the single application point.
- Rattle Can, Problem Solver, Curbside Special, Pinball, Bounty Hook, EMP Shunt, EMP Horn, and Oil Slick remain reachable through the pickup/craft paths and `WeaponCatalog` aliases (`rocket -> problem_rpg`, `assault -> rattle_mg`, preserved `side_flak`).

### Driver stances and presentation

- `StanceController` implements Driving, Gun-Out, Braking-to-Exit, Street Stance, Return Dash, and Knocked Down with quick-fire, automatic cadence, auto-brake, tether/recall, return dash, and cab penalties.
- `DriverActor` is a 60 HP `CharacterBody3D` with walk/aim movement, tether, knockback, and recovery events. `DriverRig` provides cached low-poly torso/weapon rigs and distinct weapon silhouettes; `TrackCamera` blends shoulder and Street views.
- `CombatVfx` and `CombatFeedback` add fixed pools of 24 tracers, 96 sparks, and 16 visual-only client projectile ghosts in lazy MultiMeshes, updated from physics so physics interpolation stays quiet. Replicated Problem Solver/Pinball/Bounty Hook shots animate straight or lobbed ghosts from authoritative shot events on clients and despawn on the matching blast; the host keeps its real server simulation. Hitscan, projectile impacts, blasts, pulse gadgets, and client replay use the same helpers; no nodes are created per shot or hit. `ResetCombatRound` clears pools.

### Original city-block destruction

- `CityBlockDestruction` registers every building from the shipped Vancouver map: **920 original buildings** in the current map extract. HP by model 0–11 is **220, 260, 220, 260, 340, 340, 380, 420, 460, 460, 420, 560**. Four stages switch at 75%, 50%, and 25% health: intact → stripped facade → breached shell → low rubble.
- All building state sits in flat records under one fixed node. Stage meshes are cached once per kit model/stage in `CityBlockStageKit` (12 variants × 3 damaged looks) and shown through lazy per-model/stage MultiMeshes. Visual swaps are queued at a maximum of four per physics tick; no node exists per building, shard, or hit.
- `TrackBuilder` still uses one `VancouverCollision` StaticBody3D. Per-building collision descriptors let `CityBlockDestruction` rewrite only the affected 24 wall vertices on a stage change: full height, 70%, 35%, then a 0.6 m rubble footprint. Shoreline barriers remain untouched.
- `DamageService.ResolveReceiver(collider, worldPoint)` and `ProjectileActor` resolve point hits to the nearest oriented building box. `BlastResolver` collects actual building surfaces in radius, falls back with distance, checks cover, dedupes roots, and respects direct+blast and structure caps. `CityBlockDestruction` ignores the shooter's self-damage scale, so a Problem Solver hit deals its full 114 explosive-multiplied damage to a building.
- `ResetAll` restores only changed buildings’ visuals and collision vertices. A rendered gallery drives real Problem Solver shots: `artifacts/visual/city-destruction-vfx2/` captures intact, impact with 21 pooled sparks, stage 1, breached stage 2, and rubble stage 3 (`CITY_GALLERY_DONE stage=3 broken=1/920`).

### Destructible props, pickups, and pooled debris

- `DestructibleWorld`, `DestructibleProp`, `DestructibleProfile`, `DebrisPool`, `StreetBreakableKit`, and `StorefrontDestructionKit` provide tiered breakables, material multipliers, stage visuals/colliders, bounded updates, reset/respawn, a 192-fragment/64-mark debris pool, and standalone four-stage storefront/facade pieces.
- `WeaponPickup` and `BumperCrate` expose real damage receivers and respawn rules. `CombatDirector` seeds twelve street breakables near the opening route and intersections.

### Multiplayer combat bridge

- `NetworkCombatBridge` and `NetworkCombatEnvelope` add the server-authoritative live path. Clients send bounded 16-byte sequenced intents and 30 Hz aim; the server validates sender ownership, kart existence, sequence windows, token buckets, payload size, finite aim, and weapon generation before resolving through the same stance/runtime/shot pipeline. Solo/offline never creates the bridge.
- Server-to-client events carry stance/driver pose, ammo/reserve, shot/tracer, blast/gadget, and driver health. Clients play VFX/HUD/rig presentation and never consume ammo, resolve hits, or author damage. Late join sends stance/ammo/health and sparse prop snapshots.
- `DestructibleWorld`/`DestructibleProp` expose replica-state application; break deltas and snapshots are revisioned and batched (≤32 entries, ≤325 bytes). `CityCombatBridgeBinding` routes the original building field through receiver namespace `1`, emits sparse stage deltas on server changes, applies replica stages/health buckets on clients, and includes damaged buildings in late-join snapshots. `CityCombatBindingProbe` verifies routing, namespace isolation, codec round-trip, idempotency, and no client echo.

## Verification

All commands ran in the integration worktree with Godot 4.6.3 Mono and .NET SDK 8.0.422.

- `dotnet build kart_racer.sln --nologo --warnaserror` → **0 warnings, 0 errors**.
- Full sweep `pwsh -NoProfile -File ./tools/dev.ps1 test -GodotPath godot.cmd` (no skips) → **`SMOKE_EXIT=0`** (log `artifacts/full-smoke-final6.log` after the ghost-projectile merge; `full-smoke-final5.log` passed immediately before it). All **41** discovered `*_smoke_test.gd` scripts, including `road_generation_smoke_test.gd`, `vancouver_map_smoke_test.gd`, `city_structure_smoke_test.gd`, `network_combat_smoke_test.gd`, and `weapon_system_smoke_test.gd`, plus the 180-frame boot passed.
- `tests/city_structure_smoke_test.gd` → `CITY_STRUCTURE_SMOKE_PASS`: real `downtown_vancouver.tscn` load, 920 buildings registered, a physics ray resolves to building 0, ballistic hit advances it to stage 1.
- `tests/combat_core_smoke_test.gd` → `COMBAT_CORE_SMOKE_PASS`: weapon rules/runtime, damage/blast/destruction/storefront probes, CombatVfx pool probe, combat input/aim-mode probe, city-structure probe (including full rocket damage and idempotent replica apply), and city-network binding probe.
- `tests/weapon_system_smoke_test.gd` → `WEAPON_SYSTEM_SMOKE_SUCCESS`: Gun-Out Rattle Can hit, quick-fire, Street exit/shot/return, destructible hydrant and debris, destructible Pinball pickup, Pinball arc, RPG on Rival, pooled VFX lifecycle, and simulated gamepad/touch aim mode changes.
- `tools/test_network_combat_local.ps1` → **`NETWORK_COMBAT_HOST_PASS stance=1 ammo=27 hp=94 broken=1`** / **`NETWORK_COMBAT_CLIENT_PASS ammo=27 stance=0 broken=1`**: client intent → server-authoritative ammo, damage, and replicated prop break (client ammo count varies by a round with burst timing).
- `tools/test_network_combat_local.ps1 -CityOnly` → **`NETWORK_COMBAT_CITY_HOST_PASS city_stage=1`** / **`NETWORK_COMBAT_CITY_CLIENT_PASS city_stage=1`** on the shipped `downtown_vancouver.tscn` ENet pair with clean logs: server building 0 damage becomes a sparse delta and the client applies stage 1 without running damage. (The host holds open for the heavier Vancouver client load, and `MultiplayerManager.MatchScenePath` is aligned with the test scene.)
- `tools/test_multiplayer_local.ps1` → **“Multiplayer two-instance smoke test passed.”** (legacy reconnect/passenger/repair multiplayer regression check).
- `tests/network_combat_smoke_test.gd` (probe mode) → `NETWORK_COMBAT_SMOKE_PASS`.

### Performance evidence

Matched rendered OpenGL Compatibility runs at 1280×720, VSync off, Dummy audio, Debug C#. Baseline is the detached worktree at `60903f7`; post is this branch.

| Scenario | Metric | Baseline `60903f7` | Post | Budget |
| --- | --- | ---: | ---: | --- |
| `solo-default` city | frame p95 / p99 ms | 13.99 / — | 10.09 / 15.52 | under 16.67 p95 |
| `solo-default` city | node count p99 | 1,441 | 1,565 | 1,600 |
| `visual-worst` (6 rivals) | frame p95 / p99 ms | 9.98 / 13.90 | 11.40 / 13.76 | under 16.67 p95 |
| `visual-worst` | node count p99 | 1,585 | 1,704 | 1,750 |
| `visual-worst` | draw calls avg | 181.5 | 174.5 | no regression |
| `endless-road` | frame p95 / p99 ms | 6.75 / 7.91 (final-baseline run) | 6.03 / 7.15 | under 16.67 p95 |
| `endless-road` | node count p99 | 1,450 | 1,460 | 1,470 |
| `combat-six` on shipped Vancouver scene, 3 s + 20 s | frame mean / p95 / p99 ms | — | 9.49 / 13.60 / 15.95 | under 16.67 p99 |
| `combat-six` | draw calls avg / node max / shots | — | 265.4 / 1,827 / 48 | — |

Sealed summaries are in `artifacts/performance/final-round/`; `tools/check-perf-budget.ps1` returned **budget OK** after the final update. `perf/budgets.json` changes are deliberate and documented: earlier slice set solo 1,400 → 1,600 and visual-worst 1,650 → 1,750; this round measured `endless-road` baseline p99 1,450 and post p99 1,460 on two runs, matching five `WeaponPickup` hitbox pairs (10 nodes), and raised only `endless-road` 1,450 → 1,470. `endless-six` stays at 1,500; its long ramp did not reach six rivals within roughly four minutes in this environment and was not used as evidence.

### Visual review

- `artifacts/visual/city-destruction-vfx2/` — three real Problem Solver hits, 21 pooled sparks on each impact, three distinct damaged stages, all inspected at 1280×720. Log: `artifacts/city-gallery-vfx2.log`.
- `artifacts/visual/weapon-gallery-vfx/` — fresh Rattle Can/Street/RPG gallery with the pooled tracer and spark pass; inspected `01_gunout_rattle.png`, `03_street_fire.png`, and `04_rpg_impact.png`.

## Known gaps and limits

1. **Destruction coverage is still a slice.** All 920 map buildings, 12 street props, the two four-stage storefront/facade pieces, pickup cases, and BumperCrate are destructible. Landmarks, piers, skyline proxies, and every individual vehicle visual part are not authored four-stage targets; karts and drivers use the shared receiver for hull/driver damage while retaining existing cab-damage visuals.
2. **Rival AI and dismounts.** Rivals remain in vehicles; no Rival Street Stance or on-foot AI is authored. Player intents use the network bridge; AI/Interceptor keep existing legacy firing.
3. **Multiplayer visual/state limits.** Clients get muzzle/tracer/blast presentation and pooled ghost projectile flight for replicated shots, but oil-slick hazard nodes remain server-only; driver velocity is not transmitted (position/yaw at 10 Hz), and Street-stance walking is not covered by the automated two-instance check. The city-building delta path passes a two-instance Vancouver city-only check and the local binding/codec probe; the full armed player-vs-player firing match is automated on the legacy city scene only (the Vancouver countdown/control gating is not driven by that test).
4. **Input devices.** Gamepad and touch aiming are exercised through `CombatAimInput`, simulated input events, and the weapon smoke test; no physical controller or touchscreen was attached for hardware validation. Touch buttons/hints are not fully authored; aiming uses the right 55% drag zone.
5. **Art and animation.** Driver rig and weapons remain cached low-poly primitives with procedural pivots; no skeletal rig, IK, or bespoke assets.
6. **Tooling/measurement.** `tools/combat_perf_probe.gd` now runs the shipped Vancouver scene, so its numbers include the 920-building field and are not directly comparable to the earlier legacy-scene combat-six row in prior notes. `process_ms` from Godot’s monitor is not used as evidence. Fine-grained Aim/Damage/PerfProbe hotspots remain a future task.

## Agent round record

OpenCode free workers completed code work in isolated worktrees: first wave (rules, stance, aim, damage, destruction), second wave (driver visual, storefront), extension wave (`city-structure`, `network-combat`), feel wave (`combat-feel`), projectile-visual wave (`projectile-vfx`), plus this parent integration/testing pass and a read-only QA pass. `workers.json` records providers, model routes (`opencode-go/iceman-contributor-free`, `opencode-go/subq-savant-1.4-free`), worktrees, handles, and completion notes.
