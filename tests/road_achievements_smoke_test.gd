extends SceneTree

# Focused deterministic smoke for highway achievement thresholds in EndlessRoadMode.
# Proves: pacifist denied by crash before 2500m and preserved by crash at/after 2500m,
# pack_wrecker requires 2 RecordPackTakedown() calls (ordinary takedowns do not count),
# ten_k_express unlocks at 10_000m on game over. Teleports/repositions are controlled;
# no minute-long drives. Also proves replay/reset, idempotence, and no stale state.

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337
const CRASH := 2 # Kart.ImpactSeverity.Crash

var _failures: Array[String] = []
var _scene: Node
var _probe: Node
var _profile_directory := ""
var _start_z := 0.0

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var settings_path := ProjectSettings.globalize_path("user://pain_taxi_settings.cfg")
	var records_path := ProjectSettings.globalize_path("user://pain_taxi_records.json")
	var settings_before := _snapshot(settings_path)
	var records_before := _snapshot(records_path)

	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/road-achievements-smoke-%s" % Time.get_ticks_usec())
	var make_error := DirAccess.make_dir_recursive_absolute(_profile_directory)
	_check(make_error == OK, "could create fresh profile directory: %s" % make_error)

	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "could load %s" % MAIN_SCENE)
	if packed == null:
		await _finish()
		return

	_scene = packed.instantiate()
	var probe_script = load("res://tests/harness/HarnessProbe.cs")
	_check(probe_script != null, "could load HarnessProbe.cs")
	if probe_script == null:
		await _finish()
		return
	_probe = probe_script.new() as Node
	_probe.call("ConfigureScene", _scene, SEED, _profile_directory)
	_probe.call("SetSetupMode", "fixture")
	root.add_child(_probe)
	root.add_child(_scene)
	await _wait_frames(3)

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	var kart := _scene.find_child("Kart", true, false) as RigidBody3D
	var mode := root.get_node_or_null("EndlessRoadMode") as Node
	_check(shell != null, "scene exposes RetroNeonCabShell")
	_check(kart != null, "scene exposes Kart")
	_check(mode != null, "EndlessRoadMode autoload exists")
	if shell == null or kart == null or mode == null:
		await _finish()
		return

	var settings_obj = mode.get("Settings")
	if settings_obj != null:
		_start_z = float(settings_obj.get("StartZ"))
	var record_path := _profile_directory.path_join("pain_taxi_records.json")

	# --- Run A: crash before 2500 prevents pacifist; crash at/after 2500 does not retroactively count as pre-crossing. ---
	_check(bool(_probe.call("StartSeededEndless", _scene, SEED)), "run A starts")
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "run A reaches running")
	await _reposition_and_tick(kart, mode, Vector3(0.0, 1.0, _start_z + 1000.0))
	_check(float(mode.get("DistanceMeters")) >= 900.0, "run A recorded pre-2500 distance")
	mode.call("ApplyImpact", CRASH)
	_check(int(mode.get("State")) == 3, "run A pre-2500 crash enters impact recovery")
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "run A recovers after non-fatal pre-2500 crash")
	# Let the configured grace period expire before attempting a second impact.
	var grace := float(settings_obj.get("InvulnerabilitySeconds"))
	await _wait_physics_frames(ceili(grace * Engine.physics_ticks_per_second) + 2)
	await _reposition_and_tick(kart, mode, Vector3(0.0, 1.0, _start_z + 2600.0))
	_check(float(mode.get("DistanceMeters")) >= 2500.0, "run A crosses 2500m after earlier crash")
	mode.set("Health", 1.0)
	mode.call("ApplyImpact", CRASH)
	await _wait_until_state(mode, 4, 240)
	_check(int(mode.get("State")) == 4, "run A ends in game over")
	_check(FileAccess.file_exists(record_path), "run A wrote records to isolated profile")
	var saved := _read_json(record_path)
	_check(not _has_achievement(saved, "pacifist_highway"), "crash before 2500 prevents pacifist_highway")
	_check(not _has_achievement(saved, "ten_k_express"), "run A under 10km does not award ten_k_express")
	_check(not _has_achievement(saved, "pack_wrecker"), "run A with no pack takedowns does not award pack_wrecker")

	# --- Run B: ordinary takedowns do not count as pack takedowns; restart/reset clears stale counters. ---
	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	_check(bool(_probe.call("StartSeededEndless", _scene, SEED)), "run B starts after replay/reset")
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "run B reaches running")
	_check(int(mode.get("TakedownCount")) == 0, "run B resets takedown counter")
	_check(int(mode.get("PackTakedownCount")) == 0, "run B resets pack takedown counter")
	_check(float(mode.get("DistanceMeters")) == 0.0, "run B resets distance")
	mode.call("RecordTakedown")
	mode.call("RecordTakedown")
	_check(int(mode.get("TakedownCount")) == 2, "run B records two ordinary takedowns")
	_check(int(mode.get("PackTakedownCount")) == 0, "ordinary takedowns do not increment pack takedown counter")
	mode.set("Health", 1.0)
	mode.call("ApplyImpact", CRASH)
	await _wait_until_state(mode, 4, 240)
	_check(int(mode.get("State")) == 4, "run B ends in game over")
	saved = _read_json(record_path)
	_check(not _has_achievement(saved, "pack_wrecker"), "two ordinary takedowns do not award pack_wrecker")
	_check(not _has_achievement(saved, "pacifist_highway"), "run B below 2500 does not award pacifist_highway")

	# --- Run C: 2 pack takedowns award pack_wrecker; crash at/after 2500 preserves pacifist; <10km does not award ten_k. ---
	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	_check(bool(_probe.call("StartSeededEndless", _scene, SEED)), "run C starts")
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "run C reaches running")
	mode.call("RecordPackTakedown")
	mode.call("RecordPackTakedown")
	_check(int(mode.get("PackTakedownCount")) == 2, "run C records two pack takedowns")
	_check(int(mode.get("TakedownCount")) == 2, "pack takedowns also count as takedowns")
	await _reposition_and_tick(kart, mode, Vector3(0.0, 1.0, _start_z + 2500.0))
	_check(float(mode.get("DistanceMeters")) >= 2500.0, "run C reaches pacifist threshold exactly/after crossing")
	_check(float(mode.get("DistanceMeters")) < 10000.0, "run C stays below 10km threshold")
	mode.set("Health", 1.0)
	mode.call("ApplyImpact", CRASH)
	await _wait_until_state(mode, 4, 240)
	_check(int(mode.get("State")) == 4, "run C ends in game over")
	saved = _read_json(record_path)
	_check(_has_achievement(saved, "pack_wrecker"), "two pack takedowns award pack_wrecker")
	_check(_achievement_count(saved, "pack_wrecker") == 1, "pack_wrecker is recorded once")
	_check(_has_achievement(saved, "pacifist_highway"), "crash at/after 2500 preserves pacifist_highway on a clean run")
	_check(_achievement_count(saved, "pacifist_highway") == 1, "pacifist_highway is recorded once")
	_check(not _has_achievement(saved, "ten_k_express"), "9990m does not award ten_k_express")

	# --- Run D: 10km threshold awards at game over; replay is idempotent. ---
	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	_check(bool(_probe.call("StartSeededEndless", _scene, SEED)), "run D starts")
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "run D reaches running")
	await _reposition_and_tick(kart, mode, Vector3(0.0, 1.0, _start_z + 10010.0))
	_check(float(mode.get("DistanceMeters")) >= 10000.0, "run D reaches 10km threshold")
	mode.set("Health", 1.0)
	mode.call("ApplyImpact", CRASH)
	await _wait_until_state(mode, 4, 240)
	_check(int(mode.get("State")) == 4, "run D ends in game over")
	saved = _read_json(record_path)
	_check(_has_achievement(saved, "ten_k_express"), "10km awards ten_k_express at game over")
	_check(_achievement_count(saved, "ten_k_express") == 1, "ten_k_express is recorded once")

	# --- Run E: exit/reset leaves no stale run state; restart is idempotent (no duplicate awards). ---
	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	_check(int(mode.get("State")) == 0, "exit to main menu resets mode to idle (no stale active run)")
	_check(bool(_probe.call("StartSeededEndless", _scene, SEED)), "run E starts after exit")
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "run E reaches running")
	_check(int(mode.get("TakedownCount")) == 0, "run E has no stale takedown count")
	_check(int(mode.get("PackTakedownCount")) == 0, "run E has no stale pack takedown count")
	_check(float(mode.get("DistanceMeters")) == 0.0, "run E has no stale distance")
	# End without qualifying for any new threshold; prior achievements must remain exactly once.
	mode.set("Health", 1.0)
	mode.call("ApplyImpact", CRASH)
	await _wait_until_state(mode, 4, 240)
	saved = _read_json(record_path)
	_check(_achievement_count(saved, "pacifist_highway") == 1, "restart does not duplicate pacifist_highway")
	_check(_achievement_count(saved, "pack_wrecker") == 1, "restart does not duplicate pack_wrecker")
	_check(_achievement_count(saved, "ten_k_express") == 1, "restart does not duplicate ten_k_express")

	shell.call("ExitToMainMenu")
	await _wait_frames(2)

	_check(_same_snapshot(settings_before, _snapshot(settings_path)), "player settings were unchanged")
	_check(_same_snapshot(records_before, _snapshot(records_path)), "player records were unchanged")

	await _finish()

func _reposition_and_tick(kart: RigidBody3D, mode: Node, target_position: Vector3) -> void:
	# Controlled reposition for deterministic distance checks. Zero velocity keeps the
	# cab from drifting past a threshold before EndlessRoadMode samples it.
	kart.linear_velocity = Vector3.ZERO
	kart.angular_velocity = Vector3.ZERO
	kart.global_position = target_position
	await physics_frame
	kart.linear_velocity = Vector3.ZERO
	kart.angular_velocity = Vector3.ZERO
	await physics_frame # mode samples the repositioned kart

func _wait_until_running(mode: Node, max_frames: int) -> void:
	for _i in max_frames:
		if int(mode.get("State")) == 2:
			return
		await physics_frame

func _wait_until_state(mode: Node, target_state: int, max_frames: int) -> void:
	for _i in max_frames:
		if int(mode.get("State")) == target_state:
			return
		await physics_frame

func _read_json(path: String) -> Dictionary:
	if not FileAccess.file_exists(path):
		return {}
	var text := FileAccess.get_file_as_string(path)
	var parsed = JSON.parse_string(text)
	return parsed if parsed is Dictionary else {}

func _has_achievement(saved: Dictionary, achievement_id: String) -> bool:
	var unlocked = saved.get("UnlockedAchievements", [])
	if not (unlocked is Array):
		return false
	return unlocked.has(achievement_id)

func _achievement_count(saved: Dictionary, achievement_id: String) -> int:
	var unlocked = saved.get("UnlockedAchievements", [])
	if not (unlocked is Array):
		return 0
	var count := 0
	for entry in unlocked:
		if str(entry) == achievement_id:
			count += 1
	return count

func _snapshot(path: String) -> Dictionary:
	if not FileAccess.file_exists(path):
		return {"exists": false, "hash": 0}
	var file := FileAccess.open(path, FileAccess.READ)
	if file == null:
		return {"exists": true, "hash": -1}
	var bytes := file.get_buffer(file.get_length())
	file.close()
	return {"exists": true, "hash": hash(bytes)}

func _same_snapshot(left: Dictionary, right: Dictionary) -> bool:
	return left.get("exists", false) == right.get("exists", false) and left.get("hash", 0) == right.get("hash", 0)

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("ROAD_ACHIEVEMENTS_SMOKE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _index in count:
		await process_frame

func _wait_physics_frames(count: int) -> void:
	for _index in count:
		await physics_frame

func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
		var director := root.find_child("EndlessRoadDirector", true, false) as Node
		if director != null and director.has_method("Deactivate"):
			director.call("Deactivate")
		var endless_mode := root.get_node_or_null("EndlessRoadMode") as Node
		if endless_mode != null and endless_mode.has_method("ResetRun"):
			endless_mode.call("ResetRun")
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	if audio_manager != null:
		audio_manager.queue_free()
	audio_manager = null

	var scene_to_free := _scene
	var probe_to_free := _probe
	_scene = null
	_probe = null
	if current_scene == scene_to_free:
		current_scene = null
	if is_instance_valid(scene_to_free):
		scene_to_free.queue_free()
	if is_instance_valid(probe_to_free):
		probe_to_free.queue_free()
	scene_to_free = null
	probe_to_free = null
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	var collector_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var collector := collector_script.new() as Node if collector_script != null else null
	if collector != null:
		root.add_child(collector)
		collector.call("CollectManagedResources")
		collector.free()
	if _failures.is_empty():
		print("ROAD_ACHIEVEMENTS_SMOKE_SUCCESS: profile=%s seed=%d" % [_profile_directory, SEED])
		quit(0)
	else:
		push_error("ROAD_ACHIEVEMENTS_SMOKE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
