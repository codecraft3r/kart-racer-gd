extends SceneTree

# Rendered proof of weapon-driven Rival cab destruction. Use a real renderer:
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/vehicle_destruction_gallery.gd -- --output=<abs dir>
const AudioDrain := preload("res://tests/harness/audio_drain.gd")

var out := ""
var failed := false
var _probe: Node
var _scene: Node


func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="):
			out = arg.trim_prefix("--output=")
	call_deferred("_run")


func _run() -> void:
	if not out.is_absolute_path() or DisplayServer.get_name() == "headless" or DirAccess.make_dir_recursive_absolute(out) != OK:
		push_error("Use a rendered Godot session with --output=<absolute directory>")
		quit(1)
		return

	_scene = preload("res://default_3d.tscn").instantiate()
	_probe = preload("res://tests/harness/HarnessProbe.cs").new()
	_probe.call("ConfigureScene", _scene, 1337, out.path_join("profile"))
	root.add_child(_probe)
	root.add_child(_scene)
	current_scene = _scene
	await process_frame
	await physics_frame

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	var mode := _scene.find_child("TaxiMode", true, false) as Node
	var gm := _scene.find_child("GameManager", true, false) as Node
	var director := _scene.find_child("CombatDirector", true, false) as Node
	mode.set("CountdownSeconds", 0.0)
	gm.set("SoloAiCount", 1)
	shell.call("StartRun")
	for _i in 80:
		if int(mode.call("GetPhaseValue")) == 2:
			break
		await physics_frame
	await _wait_physics(12)
	var player := gm.call("GetKart", 1) as Node3D
	var rival := gm.call("GetKart", 100) as Node3D
	if player == null or rival == null:
		_fail("player or Rival kart did not spawn")
		await _cleanup()
		return
	player.set("Freeze", true)
	rival.set("Freeze", true)
	await _wait_physics(3)
	var forward: Vector3 = player.global_transform.basis.z.normalized()
	rival.global_position = player.global_position + forward * 9.5
	rival.set("linear_velocity", Vector3.ZERO)
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	gm.call("EquipWeapon", 1, "rattle_mg", 1)
	await _wait_physics(4)
	Input.action_press("aim_weapon")
	await _wait_physics(22)
	await _shot("01_rival_cab_intact")
	Input.action_press("fire_weapon")

	var captured := {1: false, 2: false, 3: false}
	var deadline := Time.get_ticks_msec() + 12000
	while Time.get_ticks_msec() < deadline:
		await _wait_physics(1)
		var stage := int(rival.call("GetVehicleDestructionStage"))
		if stage >= 1 and not captured[1]:
			await _shot("02_rival_cab_stage1")
			captured[1] = true
		if stage >= 2 and not captured[2]:
			await _shot("03_rival_cab_stage2")
			captured[2] = true
		if stage >= 3 and not captured[3]:
			await _shot("04_rival_cab_stage3")
			captured[3] = true
			break
	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")
	await _wait_physics(8)
	var final_stage := int(rival.call("GetVehicleDestructionStage"))
	print("VEHICLE_GALLERY_DONE stage=", final_stage, " captured=", captured)
	if final_stage < 3:
		_fail("Rival did not reach wreck stage under Rattle Can fire")
	await _cleanup()
	quit(1 if failed else 0)


func _wait_physics(count: int) -> void:
	for _i in count:
		await physics_frame


func _shot(tag: String) -> void:
	for _i in 2:
		await process_frame
	await RenderingServer.frame_post_draw
	var frame := root.get_texture().get_image()
	if frame == null or frame.save_png(out.path_join(tag + ".png")) != OK:
		failed = true
		push_error("Failed to capture " + tag)
	else:
		print("Captured ", tag, " at ", frame.get_size())


func _fail(message: String) -> void:
	failed = true
	push_error("VEHICLE_GALLERY_FAIL: " + message)


func _cleanup() -> void:
	for action in ["aim_weapon", "fire_weapon", "leave_vehicle", "use_gadget", "reload_weapon"]:
		Input.action_release(action)
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
		_scene.queue_free()
	current_scene = null
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await AudioDrain.wait_for_release(self)
	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()
