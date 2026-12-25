# Regression, gameplay and accessibility verification

## Automated suite

- `.\tools\dev.ps1 test` on the final combined branch after the credits/attribution polish: **exit 0**. Final log: `work/overnight/logs/full_suite_final4.log` (copied to `artifacts/overnight/regression/full_suite_final4.log`). The post-ground-fix pass (`full_suite_final2.log`) and pre-fix pass (`full_suite_final.log`) are retained.
- 41/41 `tests/*smoke_test.gd` passed, plus Godot import and the 180-frame headless runtime boot. One standalone ride-feedback run immediately after changing ground layers logged a receipt-timing miss while the legacy grid test ran under load, then passed immediately on rerun and passed in the complete final suites.
- Covers menus/UI shell, loading, all single-player shift/fare/boarding/dropoff/repair/result states, Endless Road/Daily, permits/districts/rivals, skills/cosmetics/achievements, chop shop/weapons, route scratch reuse, harbor/waterfront visuals, audio manifest/system, reduced motion, and the updated **30-check** Vancouver map smoke test, including the machine-readable `ATTRIBUTION.json` resource assertion.
- `dotnet build kart_racer.sln --nologo --warnaserror`: 0 warnings, 0 errors.

## Export and attribution packaging audit

- The committed checkout has no export preset and no installed Godot export templates, so a full executable/installer or Web export still cannot be produced or launched end to end here.
- To verify that the OpenCities map itself packages correctly, a temporary audit-only `export_presets.cfg` (Windows Desktop, `export_filter="all_resources"`, `include_filter="*.bin"`, excluding `work/*` and `artifacts/*`) was used with `godot --headless --path . --export-pack "Windows Desktop" work/overnight/test_export3.pck` (exit 0, log `pck_export_pack3.log`).
- `work/overnight/scripts/pck_audit.py` parsed PCK v3 and verified **10/10 OpenCities entries** byte-for-byte against the source tree: `manifest.json`, `buildings_near.bin`, `buildings_far.bin`, `roads.bin`, `trees.bin`, `land.bin`, `water.bin`, `piers.bin`, `green.bin`, and `ATTRIBUTION.json`. The 371,935,700-byte PCK held 1,581 entries. Audit log: `artifacts/overnight/regression/pck_opencities_audit.log`; script: `artifacts/overnight/scripts/pck_audit.py`.
- C# managed assemblies are external to a Godot PCK by design. A PCK-only headless smoke without the matching managed assembly failed to instantiate C# scripts (retained diagnostic: `work/overnight/logs/pck_vancouver_smoke.log`), so the PCK result proves packaged map/attribution contents, not a playable export.
- Non-resource `.md`/`.txt` license files are excluded by `all_resources` (the full texts remain in the repository). A real export preset should include `*.bin` plus the attribution/license files (or ship `ATTRIBUTION.json` and the license texts alongside the executable) and be verified in CI. The audit-only preset and PCK were removed after verification so the working tree keeps its original export configuration.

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
- **Lap detection:** PAIN TAXI has no lap-race mode. Its closest checkpoint/split system is covered by `road_pace_smoke_test.gd` (250 m pace checkpoints, miss/reset/ignored-delta cases) plus Endless/CheckpointRush state tests in the full suite; those passed without modification.
- Six live AI rivals run throughout the `visual-worst` performance scenario and in normal game modes; opening-fare and rival selection tests pass (`vancouver_opening_fare_smoke_test.gd`, part of the 41-test suite).
- Rendered harness final `full` suite after the credits/attribution polish: **15/15 scenarios passed, 201/201 scenario assertions**, status `passed`, at 1280×720 seed 1337 on the shipped Vancouver scene. States: menu, gameplay, drift, boost, endless_road, vehicle, boarding, dropoff, repair, pause, settings, credits, results, multiplayer_lobby, city_overview. Final run: `work/overnight/final/harness_full_final2/20261225-015522975-be0341d3/` (`manifest.json`, `report.html`, `sheet_full.png`, `scenarios/*/*.png`), with the curated copy refreshed at `artifacts/overnight/harness/`. Earlier post-ground-fix run: `work/overnight/final/harness_full_final/20261225-011755918-e639fed9/`; pre-ground-fix run: `work/overnight/final/harness_full/20261225-003311403-a523ba77/`. Command: `.\tools\dev.ps1 capture -Suite full -Resolution 1280x720 -Output work/overnight/final/harness_full_final2`.
- Credits layout check: two new rows explicitly name OpenCities (MIT) and Vancouver's data sources. The credits capture in `artifacts/overnight/harness/scenarios/credits.png` shows all seven credit blocks fully inside the dark panel at 720p with no horizontal clipping; the screen remains scrollable at narrower aspect ratios.
- Rendered baseline `full` suite at `cc07f83`: **15/15 scenarios, 201/201 assertions passed**, giving matched before/after captures for menu, gameplay, drift, boost, endless road, vehicle, boarding, dropoff, repair, pause, settings, credits, results, multiplayer lobby and city overview. Run: `work/overnight/baseline/harness_full/20261225-013057401-b24f7192/` and `artifacts/overnight/harness_baseline/`.

## Input-driven fare completion on shipped Vancouver

- `tools/overnight_drive_delivery.gd` (same script in `work/overnight/scripts/` and `artifacts/overnight/scripts/`) runs `downtown_vancouver.tscn` headless at fixed 60 Hz and uses **only `Input.action_press`/`release` controls** (`move_forward`, `move_backward`, `move_left`, `move_right`). No teleporting or fare injection occurs after StartRun.
- It selects the forward-aligned opening fare on Burrard, throttles/brakes/steers to board the passenger, builds the game's A* street route (102 waypoints), drives the route in the 9–13 m/s target band, and brakes into the destination.
- Result: **PASS, exit 0** (`work/overnight/logs/drive_delivery_vancouver.log`). The fare completed around frame 9,600 with `Payout: 960 (Base: 900, Clean: 60)`, passenger left the cab, cash increased and HUD cleared. This is simulation evidence from the actual shipped scene and controls; rendered visual/performance evidence remains the 720p/1080p captures and quiet benchmarks.

## Representative-driving coverage map

| Element | Evidence on final build |
| --- | --- |
| Straight acceleration and speed | 22.7 s drive tour launch/cruise (max 26.646 m/s); input fare route cruise |
| Corners and steering | Drive-tour steering, input fare route across 102 waypoints; controller left/right checks |
| Intersections | Drive tour and fare route follow the 263-node gameplay graph; curbs/crosswalks cover 193 intersections |
| Slopes | Shipped Vancouver terrain is flat by design, preserving handling/collision; Endless Road ramp hazards remain unchanged and their smoke tests pass |
| Boost | Rendered `full` harness boost state, `L11_endless_boost`, boost-loop/endless/takedown tests and joypad boost mapping |
| Drift | Drive-tour drift segment (46 non-zero `drift_amount` rows), drift-camera smoke, joypad drift mapping, E05 dust evidence |
| Collision and recovery | Drive-tour curb/wall impact (health 100→71), recovery, fleet collision/damage smoke tests, collision boundary 8,502 preserved |
| Race/fare completion | Actual input-driven Vancouver fare delivery ($960 payout); `single_player_level_smoke_test` quota clear, intermission, run-over and retry; rendered `results` state |
| AI and multiplayer | Six live rivals in performance/race modes; opening-fare/rival tests; three clean two-instance loopback passes |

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

- `.\tools\test_multiplayer_local.ps1` runs host + two sequential clients (real ENet loopback) in headless mode with the shipped networked scene.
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
4. **Full export remains unverified; PCK packaging audit passed.** No export preset is committed and the Godot export-templates directory is empty, so no executable/installer/Web export could be built or launched end to end. A temporary Windows Desktop pack produced a 371,935,700-byte PCK with all nine OpenCities map binaries/manifests plus `ATTRIBUTION.json` verified byte-for-byte (10/10); managed DLLs are external to PCK, and the temporary preset/PCK were removed. The runtime uses `Godot.FileAccess`, `.gitattributes` marks `*.bin binary`, and a committed CI export preset must include `*.bin` and preserve the `.md`/`.txt` attribution and license texts (excluded by `all_resources`) or ship them alongside the build. See “Export and attribution packaging audit” above.
5. **Pre-existing audio/teardown warnings.** Tests and movie logs retain existing missing audio-player warnings and engine ObjectDB/resource messages on forced shutdown; none caused a test failure. `.\tools\dev.ps1 test` exited 0 with its diagnostics policy.
6. **No physical 8 GB host / physical controller.** Memory was kept below 0.9 GB working set; controller verified via injected real input events.
