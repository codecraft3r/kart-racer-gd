extends SceneTree

# Reproducible full-speed driving walkthrough in shipped Downtown Vancouver.
# Usage:
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --position=-32000,-32000 --write-movie=<file.avi> \
#   --script res://tools/overnight_drive_tour.gd -- --output=<absolute dir> [--seed=1337]

const MAIN_SCENE := "res://downtown_vancouver.tscn"
const TOOL_VERSION := "overnight_drive_tour_v1"
const DEFAULT_SEED := 1337
const TOTAL_TICKS := 1320

var _output := ""
var _seed := DEFAULT_SEED
var _errors: Array[String] = []
var _keyframes: Array[Dictionary] = []
var _telemetry_rows: Array[String] = []
var _drift_seen := false
var _impact_seen := false
var _completed := false

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): _output = arg.trim_prefix("--output=").strip_edges()
		elif arg.begins_with("--seed="): _seed = int(arg.trim_prefix("--seed="))
	call_deferred("_run")

func _run() -> void:
	var err := _validate()
	if err != "":
		push_error(err)
		printerr("OVERNIGHT_DRIVE_ERROR: %s" % err)
		quit(1)
		return
	if DirAccess.make_dir_recursive_absolute(_output) != OK:
		push_error("Cannot create output directory: %s" % _output)
		quit(1)
		return

	seed(_seed)
	var packed := load(MAIN_SCENE) as PackedScene
	if packed == null:
		_fail("unable to load %s" % MAIN_SCENE)
		return
	var scene := packed.instantiate()
	var track := scene.get_node_or_null("TrackBuilder")
	if track == null:
		_fail("TrackBuilder missing")
		return
	track.set("Seed", _seed)

	var probe_script := load("res://tests/harness/HarnessProbe.cs")
	if probe_script == null:
		_fail("HarnessProbe.cs missing")
		return
	var probe = probe_script.new()
	if probe == null or not probe.has_method("ConfigureScene"):
		_fail("HarnessProbe unavailable")
		return
	var profile_dir := _output.path_join("profile")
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
		await _teardown(scene, probe)
		_fail("required scene nodes missing")
		return

	mode.set("CountdownSeconds", 0.0)
	gm.set("SoloAiCount", 0)
	shell.call("StartRun")
	var active := false
	for _tick in 360:
		var obs := _observe(probe, scene)
		var phase := str(obs.get("phase", "")).to_lower()
		var p = mode.get("Phase")
		if phase in ["active", "running"] or (typeof(p) == TYPE_INT and int(p) == 2) or str(p).to_lower() in ["active", "running", "2"]:
			active = true
			break
		await physics_frame
	if not active:
		await _teardown(scene, probe)
		_fail("gameplay did not become active")
		return
	await _physics_ticks(8)

	_telemetry_rows.append("tick,time,speed,pos_x,pos_y,pos_z,steer,forward,drift_phase,drift_amount,health,boarding_progress,has_passenger,game_phase,camera_fov")

	var start_health := _health(probe, scene)
	var min_health := start_health
	var last_health := start_health

	# Initial keyframe.
	await _capture_keyframe(scene, probe, kart, camera, 0, "start")

	for tick in range(1, TOTAL_TICKS + 1):
		_apply_inputs_for_tick(tick)
		await physics_frame

		var obs := _observe(probe, scene)
		var speed := kart.linear_velocity.length()
		var pos := kart.global_position
		var steer := _steer_for_tick(tick)
		var forward := _forward_for_tick(tick)
		var drift_phase := str(obs.get("drift_phase", "none"))
		var drift_amount := float(obs.get("drift_amount", 0.0))
		var health := _health(probe, scene)
		var boarding := float(obs.get("boarding_progress", 0.0))
		var has_passenger := bool(obs.get("has_passenger", false))
		var phase := str(obs.get("actual_phase", obs.get("phase", mode.get("Phase"))))
		var fov := camera.fov

		if drift_phase in ["initiate", "holding", "drifting"]:
			_drift_seen = true
		if health < min_health - 0.01:
			_impact_seen = true
		min_health = minf(min_health, health)
		last_health = health

		_telemetry_rows.append("%d,%.4f,%.4f,%.4f,%.4f,%.4f,%.4f,%.4f,%s,%.4f,%.2f,%.4f,%s,%s,%.4f" % [
			tick,
			float(tick) / 60.0,
			speed,
			pos.x, pos.y, pos.z,
			steer,
			forward,
			drift_phase,
			drift_amount,
			health,
			boarding,
			str(has_passenger).to_lower(),
			phase,
			fov
		])

		if _is_keyframe_tick(tick):
			var tag := _tag_for_tick(tick)
			await _capture_keyframe(scene, probe, kart, camera, tick, tag)

		# Event keyframe for drift/impact if missed by schedule.
		if tick == 420 and not _has_tag("drift"):
			await _capture_keyframe(scene, probe, kart, camera, tick, "drift")
		if _impact_seen and not _has_tag("impact_or_recovery") and tick >= 540 and tick <= 760:
			await _capture_keyframe(scene, probe, kart, camera, tick, "impact_or_recovery")

	_release_actions()
	# Ensure final keyframe exists.
	if not _has_tag("finish"):
		await _capture_keyframe(scene, probe, kart, camera, TOTAL_TICKS, "finish")

	# If we somehow missed drift/impact, attempt a short deterministic recovery nudge before exit? No, ticks fixed.
	# Instead record what happened.
	var telemetry_path := _output.path_join("telemetry.csv")
	var tf := FileAccess.open(telemetry_path, FileAccess.WRITE)
	if tf == null:
		await _teardown(scene, probe)
		_fail("cannot write telemetry.csv")
		return
	for row in _telemetry_rows:
		tf.store_line(row)
	tf.close()

	var manifest := {
		"tool_version": TOOL_VERSION,
		"seed": _seed,
		"total_ticks": TOTAL_TICKS,
		"keyframes": _keyframes,
		"output_paths": {
			"telemetry_csv": telemetry_path,
			"manifest_json": _output.path_join("manifest.json"),
			"movie": _output.path_join("capture.avi"),
		},
		"completed": true,
		"drift_seen": _drift_seen,
		"impact_seen": _impact_seen,
		"min_health": min_health,
		"start_health": start_health,
		"end_health": last_health,
		"errors": _errors,
	}
	var mf := FileAccess.open(_output.path_join("manifest.json"), FileAccess.WRITE)
	if mf == null:
		await _teardown(scene, probe)
		_fail("cannot write manifest.json")
		return
	mf.store_string(JSON.stringify(manifest, "\t"))
	mf.close()

	_completed = true
	await _teardown(scene, probe)

	if _errors.is_empty():
		print("OVERNIGHT_DRIVE_OK ticks=%d keyframes=%d" % [TOTAL_TICKS, _keyframes.size()])
		quit(0)
	else:
		printerr("OVERNIGHT_DRIVE_ERROR: %s" % str(_errors))
		quit(1)

func _validate() -> String:
	if _output.is_empty(): return "--output is required and must be an absolute path"
	if not _output.is_absolute_path(): return "--output must be an absolute path"
	if DisplayServer.get_name() == "headless": return "headless mode is not supported; run with a rendering display"
	if _seed < 0: return "--seed must be non-negative"
	return ""

func _apply_inputs_for_tick(tick: int) -> void:
	_release_actions()
	# Phase plan (deterministic, fixed budget 1320 ticks ~= 22s).
	# 1-240: straight launch/acceleration
	# 241-360: gentle right bend
	# 361-420: left bend/setup
	# 421-520: controlled drift (forward + steer + drift)
	# 521-620: brake / settle
	# 621-760: nudge into curb/wall and recover
	# 761-980: cruise straight/right recovery
	# 981-1200: controlled stop / coast
	# 1201-1320: hold stopped
	if tick <= 240:
		Input.action_press("move_forward")
	elif tick <= 360:
		Input.action_press("move_forward")
		Input.action_press("move_right")
	elif tick <= 420:
		Input.action_press("move_forward")
		Input.action_press("move_left")
	elif tick <= 520:
		Input.action_press("move_forward")
		Input.action_press("move_right")
		Input.action_press("drift")
	elif tick <= 620:
		# braking / settle
		Input.action_press("move_backward")
	elif tick <= 700:
		# drive into side to create a modest collision/near-miss recovery
		Input.action_press("move_forward")
		Input.action_press("move_left")
	elif tick <= 760:
		# recover
		Input.action_press("move_forward")
		Input.action_press("move_right")
	elif tick <= 980:
		Input.action_press("move_forward")
	elif tick <= 1080:
		Input.action_press("move_forward")
		Input.action_press("move_right")
		Input.action_press("move_forward") # no-op, keeps intent explicit
	elif tick <= 1200:
		# controlled stop
		Input.action_press("move_backward")
	else:
		# coast / stopped
		pass

func _forward_for_tick(tick: int) -> float:
	if tick <= 240: return 1.0
	if tick <= 360: return 1.0
	if tick <= 420: return 1.0
	if tick <= 520: return 1.0
	if tick <= 620: return -1.0
	if tick <= 700: return 1.0
	if tick <= 760: return 1.0
	if tick <= 980: return 1.0
	if tick <= 1080: return 1.0
	if tick <= 1200: return -1.0
	return 0.0

func _steer_for_tick(tick: int) -> float:
	if tick <= 240: return 0.0
	if tick <= 360: return 1.0
	if tick <= 420: return -1.0
	if tick <= 520: return 1.0
	if tick <= 620: return 0.0
	if tick <= 700: return -1.0
	if tick <= 760: return 1.0
	if tick <= 980: return 0.0
	if tick <= 1080: return 0.2
	if tick <= 1200: return 0.0
	return 0.0

func _is_keyframe_tick(tick: int) -> bool:
	return tick in [1, 180, 360, 480, 600, 720, 960, 1200, TOTAL_TICKS]

func _tag_for_tick(tick: int) -> String:
	match tick:
		1: return "start"
		180: return "launch"
		360: return "cruise_a"
		480: return "drift"
		600: return "brake"
		720: return "impact_or_recovery"
		960: return "cruise_b"
		1200: return "finish_approach"
		1320: return "finish"
		_: return "tick_%d" % tick

func _has_tag(tag: String) -> bool:
	for k in _keyframes:
		if str(k.get("tag", "")) == tag:
			return true
	return false

func _capture_keyframe(scene: Node, probe, kart: RigidBody3D, camera: Camera3D, tick: int, tag: String) -> void:
	await process_frame
	await process_frame
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	if image == null or image.is_empty():
		_errors.append("empty image at keyframe %d" % tick)
		return
	var path := _output.path_join("keyframe_%04d_%s.png" % [tick, tag])
	var save_err := image.save_png(path)
	if save_err != OK:
		_errors.append("failed saving keyframe %s: %s" % [path, save_err])
		return
	var obs := _observe(probe, scene)
	var speed := kart.linear_velocity.length()
	var pos := kart.global_position
	var record := {
		"tick": tick,
		"tag": tag,
		"path": path,
		"speed": speed,
		"pos": [pos.x, pos.y, pos.z],
		"drift_phase": str(obs.get("drift_phase", "none")),
		"health": float(obs.get("health", 100.0)),
		"phase": str(obs.get("actual_phase", obs.get("phase", ""))),
	}
	_keyframes.append(record)
	print("KEYFRAME %d %s speed=%.2f pos=%.2f,%.2f,%.2f" % [tick, tag, speed, pos.x, pos.y, pos.z])

func _observe(probe, scene: Node) -> Dictionary:
	if probe != null and is_instance_valid(probe) and probe.has_method("Observe"):
		var raw = probe.call("Observe", scene)
		if raw is Dictionary:
			return raw
	return {}

func _health(probe, scene: Node) -> float:
	var obs := _observe(probe, scene)
	return float(obs.get("health", 100.0))

func _physics_ticks(count: int) -> void:
	for _i in count:
		await physics_frame

func _release_actions() -> void:
	for action in ["move_forward", "move_backward", "move_left", "move_right", "drift", "boost"]:
		Input.action_release(action)

func _teardown(scene: Node, probe) -> void:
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
	var endless := root.get_node_or_null("EndlessRoadMode")
	if endless != null and endless.has_method("ResetRun"):
		endless.call("ResetRun")
	_stop_audio_players(root)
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

func _fail(msg: String) -> void:
	_errors.append(msg)
	push_error(msg)
	printerr("OVERNIGHT_DRIVE_ERROR: %s" % msg)
	quit(1)
