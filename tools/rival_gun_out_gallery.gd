extends SceneTree

# Rendered proof of Rival Gun-Out posture and shared AI firing.
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/rival_gun_out_gallery.gd -- --output=<abs dir>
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
		_fail("missing player or Rival")
		await _cleanup()
		return
	player.set("Freeze", true)
	rival.set("Freeze", true)
	var player_home := player.global_position
	var forward: Vector3 = player.global_transform.basis.z.normalized()
	var right: Vector3 = player.global_transform.basis.x.normalized()
	var rival_home := player_home + forward * 13.0 - right * 5.0
	rival_home.y = 0.5
	var rival_yaw := atan2(player_home.x - rival_home.x, player_home.z - rival_home.z)
	rival.global_position = rival_home
	rival.rotation = Vector3(0.0, rival_yaw, 0.0)
	player.set("linear_velocity", Vector3.ZERO)
	player.set("linear_velocity", Vector3.ZERO)
	# Hide only the local cab mesh so the Rival's Gun-Out posture is unobstructed.
	player.visible = false
	gm.call("EquipWeapon", 100, "rattle_mg", 1)
	var controller := _find_ai_controller(rival)
	if controller == null:
		_fail("Rival has no Gun-Out controller")
		await _cleanup()
		return
	await _wait_physics(28)
	var shots_before := int(director.call("GetAiShotCount"))
	var captured_aim := false
	var captured_fire := false
	for _i in 140:
		rival.global_position = rival_home
		rival.rotation = Vector3(0.0, rival_yaw, 0.0)
		rival.set("linear_velocity", Vector3.ZERO)
		await _wait_physics(1)
		var state := int(controller.call("GetGunOutState"))
		if not captured_aim and state == 2:
			await _shot("01_rival_gunout_aim")
			captured_aim = true
		if int(director.call("GetAiShotCount")) > shots_before:
			await _shot("02_rival_gunout_fire")
			captured_fire = true
			break
	print("RIVAL_GALLERY_DONE aim=", captured_aim, " fire=", captured_fire, " ai_shots=", int(director.call("GetAiShotCount")) - shots_before)
	if not captured_aim or not captured_fire:
		_fail("did not capture Rival aim/fire")
	await _cleanup()
	quit(1 if failed else 0)


func _find_ai_controller(rival: Node) -> Node:
	for child in rival.get_children():
		if child.has_method("GetGunOutState"):
			return child
	return null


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
	push_error("RIVAL_GALLERY_FAIL: " + message)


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
