# Regression, gameplay and accessibility verification

## Automated suite

- `.	oolsdev.ps1 test` on the final combined branch after the ground-layer/fog fix: **exit 0**.
- 41/41 `tests/*smoke_test.gd` passed, plus Godot import and the 180-frame headless runtime boot. Final log: `work/overnight/logs/full_suite_final2.log` (pre-fix full pass retained at `full_suite_final.log`). One standalone ride-feedback run immediately after changing ground layers logged a receipt-timing miss while the legacy grid test ran under load, then passed immediately on rerun and passed in the complete final suite.
- Covers menus/UI shell, loading, all single-player shift/fare/boarding/dropoff/repair/result states, Endless Road/Daily, permits/districts/rivals, skills/cosmetics/achievements, chop shop/weapons, route scratch reuse, harbor/waterfront visuals, audio manifest/system, reduced motion, and the updated 29-check Vancouver map smoke test.
- `dotnet build kart_racer.sln --nologo --warnaserror`: 0 warnings, 0 errors.

## Unedited full-speed driving parity

- Baseline `work/overnight/baseline/video/` vs final `work/overnight/final/video/`, seed 1337, 1280×720, fixed 60 fps, 1320 physics ticks (22.7 s, 1362 movie frames).
- All 15 telemetry columns across all 1320 rows are **identical** between baseline and final (maximum absolute numeric difference `0.0`, zero string/phase differences). This covers launch, straight speed, turns, drift (`drift_amount` 46 non-zero rows), braking, curb/wall impact (`health` minimum 71), recovery, cruise and finish, plus camera FOV response.
- Max speed 26.646 m/s; average speed 14.4761 m/s; drift samples 29 in the manifest criteria; impact/recovery observed; game phase active throughout. No handling/timing/physics change was introduced.
- Final movie: MJPEG AVI 1280×720 @60, 1362 frames, 22.7 s, 146.7 MB, PCM audio track; keyframes and manifest in the same folder. Telemetry was rechecked after the final ground-layer/fog fix and remains identical to baseline.
- Final keyframes show grounded dust on drift/impact and the updated OpenCities city/road while preserving exact physics telemetry.

## Race completion, AI and modes

- `single_player_level_smoke_test.gd` (part of the 41-test suite) delivers real fares through the game state machine, clears a synthetic quota into **intermission**, buys a pit repair, raises quotas across shifts, advances to the next shift, expires the timer into **run over**, and retries with the starting quota. It also verifies boarding adds a visible cabin passenger, replaces the consumed pickup, and gives the local passenger a dropoff arrow.
- `ride_feedback_smoke_test.gd` verifies first-shift quota HUD, boarding hold/GO, receipt/cash layout, run-over results, pause/retry, and repair start/release.
- `endless_road_*_smoke_test.gd` cover Endless/Daily launch, boost loop, takedown/wreck, streaming road chunks and return to Vancouver.
- Six live AI rivals run throughout the `visual-worst` performance scenario and in normal game modes; opening-fare and rival selection tests pass (`vancouver_opening_fare_smoke_test.gd`, part of the 41-test suite).
- Rendered harness final `full` suite: **15/15 scenarios passed, 201/201 scenario assertions**, status `passed`, at 1280×720 seed 1337 on the shipped Vancouver scene. States: menu, gameplay, drift, boost, endless_road, vehicle, boarding, dropoff, repair, pause, settings, credits, results, multiplayer_lobby, city_overview. Final run: `work/overnight/final/harness_full_final/20261225-011755918-e639fed9/` (`manifest.json`, `report.html`, `sheet_full.png`, `scenarios/*/*.png`); pre-ground-fix run retained at `work/overnight/final/harness_full/20261225-003311403-a523ba77/`. Command: `.\tools\dev.ps1 capture -Suite full -Resolution 1280x720 -Output work/overnight/final/harness_full_final`.

## Keyboard and controller

- `work/overnight/scripts/controller_check.gd` on the shipped Vancouver scene: **CONTROLLER_CHECK_OK** (log: `work/overnight/logs/controller_check.log`).
- Physical `W` key event triggered `move_forward` and moved the actual kart 3.82 m; Key W release cleared the action.
- Joypad event device 0: right trigger/axis 5 → `move_forward` and actual kart moved 4.03 m; left stick axes → `move_right`/`move_left`; left trigger/axis 4 → `move_backward`; button 0 → `drift`; button 5 (project mapping) → `boost`.
- Limitation: no physical controller was attached to this host; controller behavior was verified by injecting real `InputEventJoypadMotion`/`InputEventJoypadButton` events through Godot input, while keyboard/action driving was additionally exercised throughout the full-speed movie.

## Window resizing

- `work/overnight/scripts/resize_check.gd` rendered-window test: **RESIZE_CHECK_OK** (`work/overnight/logs/resize_check.log`).
- Live window resized through 960×540, 1280×720 and 1920×1080. `DisplayServer.window_get_size()` and saved PNG dimensions matched each requested size. With `canvas_items` stretch the logical canvas stayed 1920×1080 and 16:9; objective and pause controls remained inside the safe area at all sizes.
- Saved frames: `work/overnight/integration/resize_check/resized_{960x540,1280x720,1920x1080}.png`.

## Multiplayer

- `.	ools	est_multiplayer_local.ps1` runs host + two sequential clients (real ENet loopback) in headless mode with the shipped networked scene.
- **Three clean complete passes** on ports 17124, 17125 and 17126, including a final run after the ground-layer/fog fix (`work/overnight/logs/multiplayer_local_final_run2.log`, `run3.log`, `run4.log`): host/client connection, stock network handling, panel sync, repair sync, weapon state sync, disconnect, reconnect, seated-passenger/wallet/health restoration, and client snapshot convergence (0.53/0.08 m, 0.53/0.03 m, and 0.63/0.04 m).
- **One earlier run** on port 17123 missed the smoke script's 0.75 m convergence assertion marginally (printed distance 0.75) while panel/repair/disconnect paths remained healthy (`multiplayer_local_final.log`). No network/physics code changed in this pass; this is recorded as a timing-sensitive flake rather than hidden.
- No code path in `MultiplayerManager.cs`, `GameManager.cs`, `Kart.cs` physics, RPCs or hosted-match movement was edited by this visual hillclimb.

## Accessibility and reduced motion

- `objective_marker_reduced_motion_smoke_test.gd` passes in the full suite.
- E05 dust emission is disabled and spark jitter frozen when `AccessibilitySettings.ReducedMotion` is true; existing camera/FOV damping remains.
- E04 countdown beats have a static high-contrast `GO` path with no tween/scale/rotation under reduced motion; tween pause mode is `Stop`; countdown state resets on screen exit/restart.
- Existing Pixel Size, CRT, Scanline and Motion controls remain in Settings; UI shell smoke passes.

## Known limitations / residual risks

1. **Building collision remains approximate.** The brief required preserving collision/racing lines, so the original 8,502-triangle gameplay collision mesh and 727-road routing graph remain authoritative. OpenCities visual footprints/parts are exact but do not one-to-one match the old 920 collider boxes; road driving, pickups, repair bays, spawn, AI routing and boundary walls are unchanged, while cutting through some off-road building corners may not match visible walls. This is disclosed rather than changing gameplay collision.
2. **Holdout views were not fully sealed.** H01 was inspected during integration and led to the Harbour Centre sightline clearance; holdouts are QA/robustness views. Blind pair scoring randomized labels/order but the parent had prior exposure. See `BLIND_REVIEW.md`.
3. **Per-experiment perf was not separately benchmarked.** Final combined perf is measured quietly; E01/E03 were rejected on negligible visual delta, and E04/E05/E06/E07 rely on the combined measurement. Perf runs were serialized.
4. **Exports cannot be packaged here.** No `export_presets.cfg` exists and the Godot export-templates directory is empty. The runtime uses `Godot.FileAccess` for manifest/binaries (same mechanism as the existing JSON map), and `.gitattributes` marks `*.bin binary`; a real export preset must include `assets/maps/opencities_vancouver/*.bin` (or use `*.bin` include filter). This must be verified in CI/export environment.
5. **Pre-existing audio/teardown warnings.** Tests and movie logs retain existing missing audio-player warnings and engine ObjectDB/resource messages on forced shutdown; none caused a test failure. `.	oolsdev.ps1 test` exited 0 with its diagnostics policy.
6. **No physical 8 GB host / physical controller.** Memory was kept below 0.9 GB working set; controller verified via injected real input events.
