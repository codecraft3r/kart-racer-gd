extends SceneTree

# Rendered combat review frames. Use a real rendering session:
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/weapon_gallery.gd -- --output=<absolute dir>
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
	for _i in 60:
		if int(mode.call("GetPhaseValue")) == 2:
			break
		await physics_frame
	await _wait_physics(8)

	var player := gm.call("GetKart", 1) as Node3D
	var rival := gm.call("GetKart", 100) as Node3D
	for kart in [player, rival]:
		if kart != null:
			kart.set("Freeze", true)
	await _wait_physics(3)
	var forward: Vector3 = player.global_transform.basis.z.normalized()
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))

	# Gun-Out: Rattle Can tracking a Rival directly ahead.
	gm.call("EquipWeapon", 1, "rattle_mg", 1)
	if rival != null:
		_place(rival, player.global_position, forward, 9.5)
	await _wait_physics(4)
	Input.action_press("aim_weapon")
	await _wait_physics(18)
	Input.action_press("fire_weapon")
	await _wait_physics(3)
	await _shot("01_gunout_rattle")
	Input.action_release("fire_weapon")
	Input.action_release("aim_weapon")
	await _wait_physics(24)

	# Street Stance: exit beside the parked cab with a neon breakable ahead.
	if rival != null:
		_park(rival)
	gm.call("EquipWeapon", 1, "side_flak", 1)
	forward = player.global_transform.basis.z.normalized()
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	var prop_pos: Vector3 = player.global_position + forward * 5.5
	prop_pos.y = 0.08
	director.call("SpawnWorldBreakable", 3, prop_pos, 180.0)
	Input.action_press("leave_vehicle")
	for _i in 150:
		await physics_frame
		if int(director.call("GetLocalStanceKind")) == 3:
			break
	Input.action_release("leave_vehicle")
	forward = player.global_transform.basis.z.normalized()
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	await _wait_physics(24)
	await _shot("02_street_stance")
	Input.action_press("fire_weapon")
	await _wait_physics(3)
	await _shot("03_street_fire")
	Input.action_release("fire_weapon")
	await _wait_physics(18)

	# Return and fire an RPG at a nearby hydrant for the impact/debris frame.
	Input.action_press("leave_vehicle")
	await _wait_physics(3)
	Input.action_release("leave_vehicle")
	for _i in 100:
		await physics_frame
		if int(director.call("GetLocalStanceKind")) == 0:
			break
	await _wait_physics(8)
	forward = player.global_transform.basis.z.normalized()
	director.call("SetLocalAimYaw", atan2(forward.x, forward.z))
	gm.call("EquipWeapon", 1, "problem_rpg", 1)
	prop_pos = player.global_position + forward * 8.0
	prop_pos.y = 0.08
	director.call("SpawnWorldBreakable", 0, prop_pos, 0.0)
	await _wait_physics(4)
	Input.action_press("aim_weapon")
	await _wait_physics(12)
	Input.action_press("fire_weapon")
	await _wait_physics(3)
	Input.action_release("fire_weapon")
	await _wait_physics(13)
	await _shot("04_rpg_impact")
	await _wait_physics(10)
	await _shot("05_rpg_debris")
	Input.action_release("aim_weapon")

	await _cleanup()
	quit(1 if failed else 0)


func _place(target: Node3D, origin_pos: Vector3, forward: Vector3, distance: float) -> void:
	target.set("linear_velocity", Vector3.ZERO)
	var pos: Vector3 = origin_pos + forward * distance
	pos.y = origin_pos.y
	target.global_position = pos


func _park(target: Node3D) -> void:
	target.set("linear_velocity", Vector3.ZERO)
	target.global_position = Vector3(420.0, 0.5, 420.0)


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


func _cleanup() -> void:
	for action in ["aim_weapon", "fire_weapon", "leave_vehicle", "use_gadget", "reload_weapon"]:
		Input.action_release(action)
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null:
			shell.call("ExitToMainMenu")
		_scene.queue_free()
	current_scene = null
	_probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	_probe.call("CollectManagedResources")
	_probe.free()
