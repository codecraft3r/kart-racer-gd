extends SceneTree

# Exercise the real score sensor on the clear first chunk, away from random traffic.
const MAIN_SCENE := "res://default_3d.tscn"
const DRIVE_SPEED := 30.0
const PASS_LATERAL := 1.95

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var packed := load(MAIN_SCENE) as PackedScene
	if packed == null:
		_fail("Unable to load default_3d.tscn")
		return
	var scene_root: Node = packed.instantiate()
	var profile := preload("res://tests/harness/HarnessProbe.cs").new()
	profile.call("ConfigureScene", scene_root, 1337, "res://artifacts/harness/pass-%d" % OS.get_process_id())
	profile.free()
	get_root().add_child(scene_root)
	current_scene = scene_root
	await process_frame
	await process_frame

	var mode: Node = get_root().get_node_or_null("EndlessRoadMode")
	if mode == null:
		_fail("EndlessRoadMode not found (autoload)")
		return

	# The shell pauses the tree on the main menu; the mode's tick needs it unpaused.
	paused = false
	# Start through the shell: the bare RestartRun path resets the mode without the
	# streamer, so no chunks or traffic ever spawn.
	var shell: Node = scene_root.get_node_or_null("RetroNeonCabShell")
	if shell == null:
		_fail("RetroNeonCabShell not found")
		return
	shell.call("StartEndlessRoadWithSeed", 1337)
	if not await _wait_for_state(mode, 2, 8000): # Running
		_fail("Never reached Running (state=%s)" % str(int(mode.get("State"))))
		return

	var kart := scene_root.get_node("Kart") as RigidBody3D
	var traffic := preload("res://world/EndlessRoadTraffic.cs").new() as AnimatableBody3D
	traffic.set("SpeedMps", 15.0)
	traffic.position = Vector3(0.0, 0.45, 22.0)
	scene_root.add_child(traffic)
	await physics_frame
	var settings = mode.get("Settings")
	var near_miss_award := float(settings.get("BoostAwardNearMiss"))
	mode.set("Boost", 0.0)

	# A driver staying level for longer than the old cooldown must earn nothing.
	for i in 72:
		kart.global_position = traffic.global_position + Vector3(PASS_LATERAL, -0.26, 0.0)
		kart.linear_velocity = Vector3(0.0, 0.0, 15.0)
		await physics_frame
	if int(mode.get("NearMissCount")) != 0 or int(mode.get("Score")) != 0:
		_fail("Pacing another car scored a pass")
		return

	# Sit in the wake for a full award, then pull out and drive past.
	for i in 65:
		kart.global_position = traffic.global_position + Vector3(0.0, -0.26, -6.0)
		kart.linear_velocity = Vector3(0.0, 0.0, 15.0)
		await physics_frame
	if int(mode.get("Score")) != 18 or float(mode.get("Boost")) < float(settings.get("BoostAwardDraft")):
		_fail("Expected one draft payout, got score %d boost %.3f" % [mode.get("Score"), mode.get("Boost")])
		return
	var before := int(mode.get("Score"))
	var boost_before := float(mode.get("Boost"))
	kart.global_position = traffic.global_position + Vector3(-PASS_LATERAL, -0.26, -5.0)
	for i in 44:
		kart.linear_velocity = Vector3(0.0, 0.0, DRIVE_SPEED)
		await physics_frame
	if int(mode.get("NearMissCount")) != 1 or int(mode.get("Score")) != before + 95 * 2:
		_fail("Expected one clean pass at x2, got count %d score %d, gap %.2f" % [
			mode.get("NearMissCount"), mode.get("Score"), traffic.global_position.z - kart.global_position.z])
		return
	if float(mode.get("Boost")) - boost_before < near_miss_award - 0.001:
		_fail("Clean pass did not return the expected boost")
		return

	# Contact during an overtake must cancel the candidate, including a glancing hit.
	kart.global_position = traffic.global_position + Vector3(PASS_LATERAL, -0.26, -4.5)
	for i in 42:
		var gap := 4.5 - i * 0.25
		var lateral := 1.2 if absf(gap) < 1.5 else PASS_LATERAL
		kart.global_position = traffic.global_position + Vector3(lateral, -0.26, -gap)
		kart.linear_velocity = Vector3(0.0, 0.0, DRIVE_SPEED)
		await physics_frame
	if int(mode.get("NearMissCount")) != 1:
		_fail("A collision was rewarded as a clean pass")
		return
	print("OK EndlessRoad boost loop passed (draft, clean overtake, pacing and contact)")
	await _cleanup(scene_root, mode)
	_finish()

func _wait_for_state(mode: Node, wanted: int, timeout_ms: int) -> bool:
	var start := Time.get_ticks_msec()
	while Time.get_ticks_msec() - start < timeout_ms:
		await process_frame
		if int(mode.get("State")) == wanted:
			return true
		if int(mode.get("State")) == 4 or int(mode.get("State")) == 5: # GameOver / Results
			return false
	return false

func _cleanup(scene_root: Node, mode: Node) -> void:
	var shell := scene_root.get_node_or_null("RetroNeonCabShell") as Node
	if shell != null and shell.has_method("ExitToMainMenu"):
		shell.call("ExitToMainMenu")
	var director := get_root().find_child("EndlessRoadDirector", true, false) as Node
	if director != null and director.has_method("Deactivate"):
		director.call("Deactivate")
	if mode != null and mode.has_method("ResetRun"):
		mode.call("ResetRun")
	# Hardened audio teardown, matching the other smoke tests: stop and release every player
	# before freeing the manager, then drain the managed finalizer waves. Without this, audio
	# playbacks can still be alive at exit and the runner reports leaked resources.
	var probe_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var probe := probe_script.new() as Node if probe_script != null else null
	if probe != null:
		get_root().add_child(probe)
		probe.call("ReleaseAudioManagerResources")
	var audio_manager := get_root().get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	var scene_to_free := scene_root
	if current_scene == scene_to_free:
		current_scene = null
	scene_to_free.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	if probe != null:
		probe.call("CollectManagedResources")
		probe.free()

func _fail(message: String) -> void:
	push_error("FAIL: %s" % message)
	quit(1)

func _finish() -> void:
	if get_meta("failed", false):
		quit(1)
	else:
		quit(0)
