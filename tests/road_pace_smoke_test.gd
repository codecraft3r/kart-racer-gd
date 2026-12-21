extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337
const ALT_SEED := 7331

var _failures: Array[String] = []
var _scene: Node
var _probe: Node
var _profile_directory := ""

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	# 1) Deterministic pure-C# RoadPace contract (no scene).
	var pace_probe := preload("res://tests/harness/RoadPaceProbe.cs").new()
	var pace_failures: PackedStringArray = pace_probe.call("CheckPace")
	for failure in pace_failures:
		_failures.append(str(failure))
		push_error("ROAD_PACE_SMOKE_FAIL: %s" % failure)
	# RefCounted: no free().

	# 2) Gameplay timing through the real EndlessRoadMode in an isolated harness.
	var settings_path := ProjectSettings.globalize_path("user://pain_taxi_settings.cfg")
	var records_path := ProjectSettings.globalize_path("user://pain_taxi_records.json")
	var settings_before := _snapshot(settings_path)
	var records_before := _snapshot(records_path)

	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/road-pace-smoke-%s" % Time.get_ticks_usec())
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

	# Start a seeded run and prove countdown does not advance elapsed pace time.
	_check(bool(_probe.call("StartSeededEndless", _scene, SEED)), "seeded Endless Road entry point exists")
	await process_frame
	var countdown_elapsed := float(mode.get("ElapsedSeconds"))
	_check(int(mode.get("State")) == 1, "run starts in countdown")
	_check(countdown_elapsed == 0.0, "elapsed is zero at countdown start")
	await _wait_physics_frames(10)
	_check(int(mode.get("State")) == 1, "still in countdown during early frames")
	_check(float(mode.get("ElapsedSeconds")) == 0.0, "countdown does not advance elapsed pace time")

	# Reach running state, then use the live pause controls.
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "countdown finishes into running")
	var elapsed_at_running := float(mode.get("ElapsedSeconds"))
	await _wait_physics_frames(6)
	var elapsed_after_running := float(mode.get("ElapsedSeconds"))
	_check(elapsed_after_running > elapsed_at_running, "running state advances elapsed pace time")

	shell.call("TogglePause")
	_check(paused, "pause overlay freezes the scene tree")
	var frozen := float(mode.get("ElapsedSeconds"))
	await _wait_physics_frames(12)
	_check(float(mode.get("ElapsedSeconds")) == frozen, "paused frames do not advance pace")
	shell.call("ResumeRun")
	await _wait_physics_frames(6)
	_check(not paused and float(mode.get("ElapsedSeconds")) > frozen, "pace resumes with driving")

	# Controlled reposition to cross the 250m split deterministically.
	var settings_obj = mode.get("Settings")
	var start_z := 0.0
	if settings_obj != null:
		start_z = float(settings_obj.get("StartZ"))
	var crossed := await _reposition_and_tick(kart, mode, Vector3(0.0, 1.0, start_z + 260.0))
	_check(crossed or int(mode.get("SplitMeters")) == 250, "controlled reposition crosses 250m split")
	_check(int(mode.get("SplitMeters")) == 250, "mode reports 250m split")
	_check(float(mode.get("SplitSeconds")) > 0.0, "split records a positive elapsed time")
	_check(not bool(mode.get("HasSplitReference")), "first same-seed run has no split reference")
	_check(float(mode.get("SplitDelta")) == 0.0, "missing reference reports zero delta")
	var first_split_seconds := float(mode.get("SplitSeconds"))
	_check(first_split_seconds <= float(mode.get("ElapsedSeconds")) + 0.001,
		"split time is not ahead of elapsed time")

	# Die and persist: force a fatal crash, wait for game over, confirm record saved.
	mode.set("Health", 1.0)
	mode.call("ApplyImpact", 2) # Crash
	_check(int(mode.get("State")) == 3, "fatal crash enters impact recovery")
	await _wait_until_state(mode, 4, 240) # GameOver
	_check(int(mode.get("State")) == 4, "impact recovery resolves to game over")

	var record_path := _profile_directory.path_join("pain_taxi_records.json")
	_check(FileAccess.file_exists(record_path), "run record file was written to isolated profile")
	var saved := _read_json(record_path)
	var splits_by_seed: Dictionary = saved.get("EndlessSplitsBySeed", {})
	var seed_key := "z:%d" % SEED
	_check(splits_by_seed.has(seed_key), "game over persisted splits for the run seed")
	if splits_by_seed.has(seed_key):
		var seed_splits = splits_by_seed[seed_key]
		_check(seed_splits is Array and seed_splits.size() >= 1, "persisted seed split array has 250m entry")
		if seed_splits is Array and seed_splits.size() >= 1:
			_check(absf(float(seed_splits[0]) - first_split_seconds) < 0.01,
				"persisted 250m split matches recorded split time")

	# Same-seed restart reads the reference; alternate seed does not.
	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	_check(bool(_probe.call("StartSeededEndless", _scene, SEED)), "same-seed restart starts")
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "same-seed restart reaches running")
	# Cross 250m later than the recorded reference to make the delta deterministic.
	await _reposition_and_tick(kart, mode, Vector3(0.0, 1.0, start_z + 260.0))
	_check(int(mode.get("SplitMeters")) == 250, "same-seed restart crosses 250m")
	_check(bool(mode.get("HasSplitReference")), "same-seed restart reads persisted split reference")
	var same_seed_delta := float(mode.get("SplitDelta"))
	var same_seed_split := float(mode.get("SplitSeconds"))
	_check(absf(same_seed_delta - (same_seed_split - first_split_seconds)) < 0.02,
		"same-seed delta is current split minus persisted reference")

	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	_check(bool(_probe.call("StartSeededEndless", _scene, ALT_SEED)), "alternate-seed restart starts")
	await _wait_until_running(mode, 360)
	_check(int(mode.get("State")) == 2, "alternate-seed restart reaches running")
	await _reposition_and_tick(kart, mode, Vector3(0.0, 1.0, start_z + 260.0))
	_check(int(mode.get("SplitMeters")) == 250, "alternate-seed restart crosses 250m")
	_check(not bool(mode.get("HasSplitReference")), "alternate seed does not read other seed's reference")
	_check(float(mode.get("SplitDelta")) == 0.0, "alternate seed reports zero delta without reference")

	shell.call("ExitToMainMenu")
	await _wait_frames(2)

	_check(_same_snapshot(settings_before, _snapshot(settings_path)), "player settings were unchanged")
	_check(_same_snapshot(records_before, _snapshot(records_path)), "player records were unchanged")

	await _finish()

func _reposition_and_tick(kart: RigidBody3D, mode: Node, target_position: Vector3) -> bool:
	# Controlled reposition for deterministic distance checks. Zero velocity keeps the
	# cab from drifting past the checkpoint window before EndlessRoadMode samples it.
	kart.linear_velocity = Vector3.ZERO
	kart.angular_velocity = Vector3.ZERO
	kart.global_position = target_position
	await physics_frame
	kart.linear_velocity = Vector3.ZERO
	kart.angular_velocity = Vector3.ZERO
	await physics_frame # mode samples the repositioned kart
	var crossed := int(mode.get("SplitMeters")) >= 250
	return crossed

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
	push_error("ROAD_PACE_SMOKE_FAIL: %s" % message)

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
	await _wait_frames(20)
	var collector_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var collector := collector_script.new() as Node if collector_script != null else null
	if collector != null:
		root.add_child(collector)
		collector.call("CollectManagedResources")
		collector.free()
	if _failures.is_empty():
		print("ROAD_PACE_SMOKE_SUCCESS: profile=%s seed=%d" % [_profile_directory, SEED])
		quit(0)
	else:
		push_error("ROAD_PACE_SMOKE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
