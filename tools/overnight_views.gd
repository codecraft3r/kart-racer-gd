extends SceneTree

# Reproducible fixed-view visual evaluation for PAIN TAXI.
# Usage:
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --position=-32000,-32000 --script res://tools/overnight_views.gd -- \
#   --suite=locked|holdout|both --output=<absolute dir> [--seed=1337]

const MAIN_SCENE := "res://downtown_vancouver.tscn"
const TOOL_VERSION := "overnight_views_v1"
const DEFAULT_SEED := 1337

var _output := ""
var _suite := ""
var _seed := DEFAULT_SEED
var _only := ""
var _errors: Array[String] = []
var _manifest_captures: Array[Dictionary] = []
var _captured_count := 0

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): _output = arg.trim_prefix("--output=").strip_edges()
		elif arg.begins_with("--suite="): _suite = arg.trim_prefix("--suite=").strip_edges().to_lower()
		elif arg.begins_with("--seed="): _seed = int(arg.trim_prefix("--seed="))
		elif arg.begins_with("--only="): _only = arg.trim_prefix("--only=").strip_edges()
	call_deferred("_run")

func _run() -> void:
	var err := _validate()
	if err != "":
		push_error(err)
		printerr("OVERNIGHT_VIEWS_ERROR: %s" % err)
		quit(1)
		return
	if DirAccess.make_dir_recursive_absolute(_output) != OK:
		push_error("Cannot create output directory: %s" % _output)
		quit(1)
		return

	var locked := [
		{"name": "L01_menu_main", "kind": "menu"},
		{"name": "L02_burrard_spawn", "kind": "burrard_spawn"},
		{"name": "L03_burrard_launch", "kind": "burrard_launch"},
		{"name": "L04_burrard_cruise", "kind": "burrard_cruise"},
		{"name": "L05_burrard_drift", "kind": "burrard_drift"},
		{"name": "L06_canada_place", "kind": "landmark", "landmark": "canada_place"},
		{"name": "L07_gastown", "kind": "landmark", "landmark": "steam_clock"},
		{"name": "L08_pit_bay", "kind": "pit_bay"},
		{"name": "L09_whole_island", "kind": "whole_island"},
		{"name": "L10_endless_launch", "kind": "endless_launch"},
		{"name": "L11_endless_boost", "kind": "endless_boost"},
		{"name": "L12_boarding", "kind": "boarding"},
	]
	var holdout := [
		{"name": "H01_harbour_centre", "kind": "landmark", "landmark": "harbour_centre"},
		{"name": "H02_bc_place", "kind": "landmark", "landmark": "bc_place"},
		{"name": "H03_science_world", "kind": "landmark", "landmark": "science_world"},
		{"name": "H04_marine_building", "kind": "marine_building"},
		{"name": "H05_dropoff_hold", "kind": "dropoff_hold"},
		{"name": "H06_repair_service", "kind": "repair_service"},
	]
	var plan: Array[Dictionary] = []
	if _suite == "locked" or _suite == "both":
		for item in locked: plan.append(item)
	if _suite == "holdout" or _suite == "both":
		for item in holdout: plan.append(item)
	if _only != "":
		var filtered: Array[Dictionary] = []
		for item in plan:
			if String(item["name"]) == _only: filtered.append(item)
		plan = filtered
		if plan.is_empty():
			push_error("Unknown --only view: %s" % _only)
			printerr("OVERNIGHT_VIEWS_ERROR: unknown --only view: %s" % _only)
			quit(1)
			return

	for capture in plan:
		var ok := await _capture_one(capture)
		if not ok:
			_errors.append("capture failed: %s" % capture["name"])
			printerr("OVERNIGHT_VIEWS_ERROR: capture failed: %s" % capture["name"])
			await _write_manifest(false)
			quit(1)
			return
		print("OVERNIGHT_VIEW_CAPTURED %s" % capture["name"])

	await _write_manifest(true)
	if _errors.is_empty() and _captured_count == plan.size():
		print("OVERNIGHT_VIEWS_OK %d" % _captured_count)
		quit(0)
	else:
		printerr("OVERNIGHT_VIEWS_ERROR: %s" % str(_errors))
		quit(1)

func _validate() -> String:
	if _output.is_empty(): return "--output is required and must be an absolute path"
	if not _output.is_absolute_path(): return "--output must be an absolute path"
	if DisplayServer.get_name() == "headless": return "headless mode is not supported; run with a rendering display"
	if not ["locked", "holdout", "both"].has(_suite): return "--suite must be locked, holdout, or both"
	if _seed < 0: return "--seed must be non-negative"
	return ""

func _capture_one(spec: Dictionary) -> bool:
	seed(_seed)
	var packed := load(MAIN_SCENE) as PackedScene
	if packed == null:
		_errors.append("unable to load %s" % MAIN_SCENE)
		return false
	var scene := packed.instantiate()
	var track := scene.get_node_or_null("TrackBuilder")
	if track == null:
		_errors.append("TrackBuilder missing")
		scene.free()
		return false
	track.set("Seed", _seed)

	var probe_script := load("res://tests/harness/HarnessProbe.cs")
	if probe_script == null:
		_errors.append("HarnessProbe.cs missing")
		scene.free()
		return false
	var probe = probe_script.new()
	if probe == null or not probe.has_method("ConfigureScene"):
		_errors.append("HarnessProbe unavailable")
		scene.free()
		return false
	var profile_dir := _output.path_join("profile").path_join(spec["name"])
	DirAccess.make_dir_recursive_absolute(profile_dir)
	probe.call("ConfigureScene", scene, _seed, profile_dir)
	scene.add_child(probe)
	root.add_child(scene)
	current_scene = scene
	await physics_frame
	await process_frame

	var shell := scene.get_node_or_null("RetroNeonCabShell")
	var mode := scene.get_node_or_null("Modes/TaxiMode")
	var kart := scene.get_node_or_null("Kart") as RigidBody3D
	var camera := scene.get_node_or_null("Camera3D") as Camera3D
	var gm := scene.get_node_or_null("GameManager")
	if shell == null or mode == null or kart == null or camera == null or gm == null:
		_errors.append("required scene nodes missing for %s" % spec["name"])
		await _teardown_scene(scene, probe)
		return false

	camera.far = 6500.0
	mode.set("CountdownSeconds", 0.0)
	gm.set("SoloAiCount", 0)
	await process_frame

	var kind := str(spec["kind"])
	var ok := true
	match kind:
		"menu":
			ok = await _stage_menu(shell)
		"burrard_spawn":
			ok = await _stage_burrard(scene, shell, mode, kart, camera, probe, "spawn")
		"burrard_launch":
			ok = await _stage_burrard(scene, shell, mode, kart, camera, probe, "launch")
		"burrard_cruise":
			ok = await _stage_burrard(scene, shell, mode, kart, camera, probe, "cruise")
		"burrard_drift":
			ok = await _stage_burrard(scene, shell, mode, kart, camera, probe, "drift")
		"whole_island":
			ok = await _stage_burrard(scene, shell, mode, kart, camera, probe, "whole_island")
		"landmark":
			ok = await _stage_landmark(scene, shell, mode, camera, probe, str(spec["landmark"]))
		"pit_bay":
			ok = await _stage_pit_bay(scene, shell, mode, camera, probe)
		"marine_building":
			ok = await _stage_marine_building(scene, shell, mode, camera, probe)
		"endless_launch":
			ok = await _stage_endless(scene, shell, mode, kart, camera, probe, "launch")
		"endless_boost":
			ok = await _stage_endless(scene, shell, mode, kart, camera, probe, "boost")
		"boarding":
			ok = await _stage_boarding(scene, shell, mode, kart, probe)
		"dropoff_hold":
			ok = await _stage_dropoff(scene, shell, mode, kart, probe)
		"repair_service":
			ok = await _stage_repair(scene, shell, mode, kart, probe)
		_:
			_errors.append("unknown capture kind: %s" % kind)
			ok = false

	if not ok:
		await _teardown_scene(scene, probe)
		return false

	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	if image == null or image.is_empty():
		_errors.append("empty viewport image for %s" % spec["name"])
		await _teardown_scene(scene, probe)
		return false
	var png_path := _output.path_join("%s.png" % spec["name"])
	var save_err := image.save_png(png_path)
	if save_err != OK:
		_errors.append("save_png failed for %s: %s" % [spec["name"], save_err])
		await _teardown_scene(scene, probe)
		return false

	var observation := _observe(scene, probe)
	var capture_entry := {
		"name": spec["name"],
		"path": png_path,
		"suite": _suite_for_name(str(spec["name"])),
		"sha256": FileAccess.get_sha256(png_path),
		"camera": _camera_dict(camera),
		"observation": observation,
		"width": image.get_width(),
		"height": image.get_height(),
	}
	_manifest_captures.append(capture_entry)
	_captured_count += 1

	await _teardown_scene(scene, probe)
	return true

func _suite_for_name(name: String) -> String:
	return "holdout" if name.begins_with("H") else "locked"

func _observe(scene: Node, probe) -> Dictionary:
	var obs := {}
	if probe != null and is_instance_valid(probe) and probe.has_method("Observe"):
		var raw = probe.call("Observe", scene)
		if raw is Dictionary:
			obs = raw
	return obs

func _camera_dict(camera: Camera3D) -> Dictionary:
	if camera == null or not is_instance_valid(camera):
		return {}
	return {
		"position": [camera.global_position.x, camera.global_position.y, camera.global_position.z],
		"rotation_degrees": [camera.global_rotation_degrees.x, camera.global_rotation_degrees.y, camera.global_rotation_degrees.z],
		"fov": camera.fov,
		"near": camera.near,
		"far": camera.far,
		"transform_basis": [
			[camera.global_transform.basis.x.x, camera.global_transform.basis.x.y, camera.global_transform.basis.x.z],
			[camera.global_transform.basis.y.x, camera.global_transform.basis.y.y, camera.global_transform.basis.y.z],
			[camera.global_transform.basis.z.x, camera.global_transform.basis.z.y, camera.global_transform.basis.z.z]
		]
	}

func _stage_menu(shell: Node) -> bool:
	for _tick in 240:
		var menu := shell.find_child("MainMenuScreen", true, false) as Control
		if menu != null and menu.visible:
			await _settle_frames(8)
			return true
		await physics_frame
	_errors.append("main menu did not become visible")
	return false

func _start_vancouver(shell: Node, mode: Node) -> bool:
	mode.set("CountdownSeconds", 0.0)
	if not shell.has_method("StartRun"):
		_errors.append("shell missing StartRun")
		return false
	shell.call("StartRun")
	return true

func _wait_gameplay_active(scene: Node, probe) -> bool:
	for _tick in 360:
		var obs := _observe(scene, probe)
		var phase := str(obs.get("phase", "")).to_lower()
		var screen := str(obs.get("actual_screen", obs.get("screen", ""))).to_lower()
		if phase in ["active", "running"] and (screen == "gameplay" or screen == ""):
			return true
		var mode := scene.get_node_or_null("Modes/TaxiMode")
		if mode != null:
			var p = mode.get("Phase")
			if typeof(p) == TYPE_INT and int(p) == 2:
				return true
			var ps := str(p).to_lower()
			if ps in ["active", "running", "2"]:
				return true
		await physics_frame
	var obs2 := _observe(scene, probe)
	_errors.append("gameplay did not become active (obs=%s)" % str(obs2))
	return false

func _stage_burrard(scene: Node, shell: Node, mode: Node, kart: RigidBody3D, camera: Camera3D, probe, variant: String) -> bool:
	if not await _start_vancouver(shell, mode): return false
	if not await _wait_gameplay_active(scene, probe): return false
	await _physics_ticks(8)
	_detach_camera(camera)
	var track := scene.get_node("TrackBuilder") as Node3D
	var start: Transform3D = track.call("GetCoastalStart")

	match variant:
		"spawn":
			_pose_chase(camera, start)
			await _settle_frames(8)
		"launch":
			_pose_chase(camera, kart.global_transform)
			Input.action_press("move_forward")
			await _physics_ticks(45)
			_pose_chase(camera, kart.global_transform)
			await _settle_frames(6)
		"cruise":
			Input.action_press("move_forward")
			await _physics_ticks(180)
			_pose_chase(camera, kart.global_transform)
			await _settle_frames(6)
		"drift":
			# Deterministic drift setup (mirrors harness boost/drift fixture pattern).
			await _physics_ticks(20)
			kart.linear_velocity = kart.global_transform.basis.z.normalized() * 20.0 + kart.global_transform.basis.x.normalized() * 6.0
			if kart.has_method("SetAIInput"):
				kart.set("IsAI", true)
				if kart.has_method("SetControlsEnabled"):
					kart.call("SetControlsEnabled", true)
				kart.call("SetAIInput", 1.0, 0.6, true)
			else:
				# Fallback to real input actions.
				Input.action_press("move_forward")
				Input.action_press("move_right")
				Input.action_press("drift")
			var drift_ok := false
			for _tick in 180:
				await physics_frame
				var obs := _observe(scene, probe)
				var phase := str(obs.get("drift_phase", "none")).to_lower()
				if phase in ["initiate", "holding", "drifting", "drift"]:
					drift_ok = true
					break
			if not drift_ok:
				# One more attempt: stronger lateral kick and explicit input actions.
				_release_actions()
				kart.linear_velocity = kart.global_transform.basis.z.normalized() * 24.0 + kart.global_transform.basis.x.normalized() * 10.0
				Input.action_press("move_forward")
				Input.action_press("move_right")
				Input.action_press("drift")
				for _tick in 120:
					await physics_frame
					var obs2 := _observe(scene, probe)
					var phase2 := str(obs2.get("drift_phase", "none")).to_lower()
					if phase2 in ["initiate", "holding", "drifting", "drift"]:
						drift_ok = true
						break
			_pose_chase(camera, kart.global_transform, 7.2, 2.8, 14.0)
			await _settle_frames(4)
			if not drift_ok:
				_errors.append("drift phase did not become active")
				return false
		"whole_island":
			camera.fov = 62.0
			camera.global_transform = Transform3D(Basis(), Vector3(120.0, 840.0, -1450.0)).looking_at(Vector3(0.0, 20.0, 0.0), Vector3.UP)
			await _settle_frames(8)
		_:
			_errors.append("unknown burrard variant: %s" % variant)
			return false
	return true

func _stage_landmark(scene: Node, shell: Node, mode: Node, camera: Camera3D, probe, kind: String) -> bool:
	if not await _start_vancouver(shell, mode): return false
	if not await _wait_gameplay_active(scene, probe): return false
	await _physics_ticks(6)
	_detach_camera(camera)
	var map_data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://assets/maps/downtown_vancouver.json"))
	var landmarks := {}
	for item in map_data.get("landmarks", []):
		landmarks[item["kind"]] = Vector3(float(item["x"]), 0.0, float(item["z"]))
	if not landmarks.has(kind):
		_errors.append("missing landmark: %s" % kind)
		return false
	var p: Vector3 = landmarks[kind]
	match kind:
		"canada_place":
			_shot(camera, p + Vector3(62.0, 31.0, 72.0), p + Vector3(0.0, 9.0, 0.0), 54.0)
		"steam_clock":
			_shot(camera, p + Vector3(12.5, 4.7, 3.5), p + Vector3(0.0, 4.4, 0.0), 52.0)
		"harbour_centre":
			_shot(camera, p + Vector3(-90.0, 66.0, 120.0), p + Vector3(0.0, 34.0, 0.0), 55.0)
		"bc_place":
			_shot(camera, p + Vector3(-120.0, 88.0, 146.0), p + Vector3(0.0, 16.0, 0.0), 55.0)
		"science_world":
			_shot(camera, p + Vector3(-85.0, 41.0, 108.0), p + Vector3(0.0, 17.0, 0.0), 52.0)
		_:
			_errors.append("unsupported landmark: %s" % kind)
			return false
	await _settle_frames(8)
	return true

func _stage_pit_bay(scene: Node, shell: Node, mode: Node, camera: Camera3D, probe) -> bool:
	if not await _start_vancouver(shell, mode): return false
	if not await _wait_gameplay_active(scene, probe): return false
	await _physics_ticks(6)
	_detach_camera(camera)
	var map_data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://assets/maps/downtown_vancouver.json"))
	var bays: Array = map_data.get("repair_bays", [])
	if bays.is_empty():
		_errors.append("no repair bays in map data")
		return false
	var bay: Dictionary = bays[0]
	var b := Vector3(float(bay["x"]), 0.0, float(bay["z"]))
	var yaw := float(bay["yaw"])
	var toward_road := Vector3(-sin(yaw), 0.0, -cos(yaw))
	var road_offset := float(bay.get("road_offset", 19.0))
	_shot(camera, b + toward_road * road_offset + Vector3(0.0, 3.8, 0.0), b + Vector3(0.0, 2.4, 0.0), 58.0)
	await _settle_frames(8)
	return true

func _stage_marine_building(scene: Node, shell: Node, mode: Node, camera: Camera3D, probe) -> bool:
	if not await _start_vancouver(shell, mode): return false
	if not await _wait_gameplay_active(scene, probe): return false
	await _physics_ticks(6)
	_detach_camera(camera)
	var map_data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://assets/maps/downtown_vancouver.json"))
	var landmarks := {}
	for item in map_data.get("landmarks", []):
		landmarks[item["kind"]] = Vector3(float(item["x"]), 0.0, float(item["z"]))
	if not landmarks.has("marine_building"):
		_errors.append("missing marine_building landmark")
		return false
	var p: Vector3 = landmarks["marine_building"]
	# Fresh low street-level angle aimed at Marine Building (not a gallery angle).
	_shot(camera, p + Vector3(-38.0, 3.2, 26.0), p + Vector3(0.0, 22.0, -4.0), 58.0)
	await _settle_frames(8)
	return true

func _stage_endless(scene: Node, shell: Node, mode: Node, kart: RigidBody3D, camera: Camera3D, probe, variant: String) -> bool:
	mode.set("CountdownSeconds", 0.0)
	var started := false
	if shell.has_method("StartEndlessRoadWithSeed"):
		shell.call("StartEndlessRoadWithSeed", _seed)
		started = true
	elif scene.has_node("EndlessRoadMode"):
		var endless := scene.get_node("EndlessRoadMode")
		if endless.has_method("StartRun"):
			endless.call("StartRun", _seed)
			started = true
	if not started:
		_errors.append("unable to start Endless Road")
		return false
	var endless_node := root.get_node_or_null("EndlessRoadMode")
	if endless_node == null:
		endless_node = scene.get_node_or_null("EndlessRoadMode")
	if endless_node == null:
		_errors.append("EndlessRoadMode missing")
		return false
	var running := false
	for _tick in 420:
		var sv = endless_node.get("State")
		var s := str(sv).to_lower()
		var obs := _observe(scene, scene.find_child("HarnessProbe", true, false))
		var obs_phase := str(obs.get("phase", "")).to_lower()
		if s == "running" or s == "2" or obs_phase == "running":
			running = true
			break
		# also accept enum int where running is common value
		if typeof(sv) == TYPE_INT and int(sv) > 0 and obs_phase == "running":
			running = true
			break
		await physics_frame
	if not running:
		_errors.append("Endless Road did not enter running state")
		return false
	_detach_camera(camera)

	match variant:
		"launch":
			await _physics_ticks(4)
			Input.action_press("move_forward")
			await _physics_ticks(90)
			_pose_chase(camera, kart.global_transform)
			await _settle_frames(6)
		"boost":
			# Same startup as harness boost state: stage endless, press forward+boost, await 8 physics ticks.
			Input.action_press("move_forward")
			Input.action_press("boost")
			await _physics_ticks(8)
			var obs := _observe(scene, probe)
			if not bool(obs.get("boost_active", false)):
				# Give it a few more ticks for deterministic startup.
				for _tick in 24:
					await physics_frame
					obs = _observe(scene, probe)
					if bool(obs.get("boost_active", false)):
						break
			obs = _observe(scene, probe)
			if not bool(obs.get("boost_active", false)):
				_errors.append("boost did not become active for endless boost capture")
				return false
			_pose_chase(camera, kart.global_transform, 8.5, 3.2, 16.0)
			await _settle_frames(4)
		_:
			_errors.append("unknown endless variant: %s" % variant)
			return false
	return true

func _stage_boarding(scene: Node, shell: Node, mode: Node, kart: RigidBody3D, probe) -> bool:
	if not await _start_vancouver(shell, mode): return false
	if not await _wait_gameplay_active(scene, probe): return false
	if probe == null or not probe.has_method("ArrangePassenger"):
		_errors.append("HarnessProbe.ArrangePassenger unavailable")
		return false
	if not bool(probe.call("ArrangePassenger", scene, true)):
		_errors.append("ArrangePassenger failed")
		return false
	await _physics_ticks(2)
	_hold_arranged_state(scene)
	var obs := _observe(scene, probe)
	var loaded := bool(obs.get("has_passenger", false)) and str(obs.get("passenger_state", "")) == "boarding" and float(obs.get("boarding_progress", 0.0)) > 0.0 and float(obs.get("boarding_progress", 0.0)) < 1.0
	if not loaded:
		_errors.append("boarding state not observed: %s" % str(obs))
		return false
	await _settle_frames(6)
	return true

func _stage_dropoff(scene: Node, shell: Node, mode: Node, kart: RigidBody3D, probe) -> bool:
	if not await _start_vancouver(shell, mode): return false
	if not await _wait_gameplay_active(scene, probe): return false
	if probe == null or not probe.has_method("ArrangeDropoff"):
		_errors.append("HarnessProbe.ArrangeDropoff unavailable")
		return false
	if not bool(probe.call("ArrangeDropoff", scene)):
		_errors.append("ArrangeDropoff failed")
		return false
	var saw_settle := false
	for _tick in 180:
		await physics_frame
		var obs := _observe(scene, probe)
		if float(obs.get("dropoff_settle_progress", 0.0)) > 0.0:
			saw_settle = true
			break
	if not saw_settle:
		_errors.append("dropoff settle progress did not become > 0")
		return false
	_hold_arranged_state(scene)
	await _settle_frames(6)
	return true

func _stage_repair(scene: Node, shell: Node, mode: Node, kart: RigidBody3D, probe) -> bool:
	if not await _start_vancouver(shell, mode): return false
	if not await _wait_gameplay_active(scene, probe): return false
	if probe == null or not probe.has_method("ArrangeRepair"):
		_errors.append("HarnessProbe.ArrangeRepair unavailable")
		return false
	if not bool(probe.call("ArrangeRepair", scene)):
		_errors.append("ArrangeRepair failed")
		return false
	var repair_active := false
	for _tick in 180:
		await physics_frame
		var obs := _observe(scene, probe)
		if bool(obs.get("repair_active", false)):
			repair_active = true
			break
	if not repair_active:
		_errors.append("repair did not become active")
		return false
	await _settle_frames(6)
	return true

func _hold_arranged_state(scene: Node) -> void:
	var taxi := scene.get_node_or_null("Modes/TaxiMode")
	if taxi == null:
		return
	taxi.set_process(false)
	taxi.set_physics_process(false)

func _detach_camera(camera: Camera3D) -> void:
	if camera == null:
		return
	camera.set_script(null)
	camera.set_process(false)
	camera.set_physics_process(false)
	camera.current = true

func _pose_chase(camera: Camera3D, xf: Transform3D, back: float = 6.8, up: float = 2.5, look_ahead: float = 12.0) -> void:
	var from := xf.origin - xf.basis.z * back + Vector3.UP * up
	var to := xf.origin + xf.basis.z * look_ahead + Vector3.UP * 1.0
	camera.fov = 68.0
	camera.global_transform = Transform3D(Basis(), from).looking_at(to, Vector3.UP)

func _shot(cam: Camera3D, from: Vector3, to: Vector3, fov: float) -> void:
	cam.fov = fov
	cam.global_transform = Transform3D(Basis(), from).looking_at(to, Vector3.UP)

func _settle_frames(count: int) -> void:
	for _i in count:
		await process_frame

func _physics_ticks(count: int) -> void:
	for _i in count:
		await physics_frame

func _write_manifest(completed: bool) -> void:
	var manifest := {
		"tool_version": TOOL_VERSION,
		"seed": _seed,
		"resolution": {"width": DisplayServer.window_get_size().x, "height": DisplayServer.window_get_size().y},
		"suites_requested": _suite,
		"completed": completed,
		"captures": _manifest_captures,
		"errors": _errors,
	}
	var path := _output.path_join("manifest.json")
	var file := FileAccess.open(path, FileAccess.WRITE)
	if file == null:
		push_error("Cannot write manifest: %s" % path)
		return
	file.store_string(JSON.stringify(manifest, "\t"))
	file.close()

func _teardown_scene(scene: Node, probe) -> void:
	_release_actions()
	paused = false
	if is_instance_valid(scene):
		var shell := scene.find_child("RetroNeonCabShell", true, false)
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
		var director := scene.find_child("EndlessRoadDirector", true, false)
		if director != null and director.has_method("Deactivate"):
			director.call("Deactivate")
		if current_scene == scene:
			current_scene = null
		scene.queue_free()
	# Also clear EndlessRoadMode global if present.
	var endless := root.get_node_or_null("EndlessRoadMode")
	if endless != null and endless.has_method("ResetRun"):
		endless.call("ResetRun")
	_stop_audio_players(root)
	# Keep bridge alive for cleanup.
	var cleanup_probe = preload("res://tests/harness/HarnessProbe.cs").new()
	cleanup_probe.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager")
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	cleanup_probe.call("CollectManagedResources")
	cleanup_probe.free()
	if probe != null and is_instance_valid(probe):
		probe = null
	await process_frame

func _stop_audio_players(node: Node) -> void:
	if node is AudioStreamPlayer:
		(node as AudioStreamPlayer).stop()
	elif node is AudioStreamPlayer3D:
		(node as AudioStreamPlayer3D).stop()
	for child in node.get_children():
		_stop_audio_players(child)

func _release_actions() -> void:
	for action in ["move_forward", "move_backward", "move_left", "move_right", "drift", "boost"]:
		Input.action_release(action)
