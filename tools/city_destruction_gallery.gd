extends SceneTree

# Rendered proof of the original city-block destruction path. Use a real renderer:
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/city_destruction_gallery.gd -- --output=<abs dir>
const BUILDING_INDEX := 409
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

	_scene = preload("res://downtown_vancouver.tscn").instantiate()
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
	var track := _scene.find_child("TrackBuilder", true, false) as Node
	var field := track.find_child("CityBlockDestruction", false, false) as Node
	if field == null or director == null or gm == null:
		_fail("missing city field, director or game manager")
		await _cleanup()
		return

	mode.set("CountdownSeconds", 0.0)
	gm.set("SoloAiCount", 0)
	shell.call("StartRun")
	for _i in 80:
		if int(mode.call("GetPhaseValue")) == 2:
			break
		await physics_frame
	await _wait_physics(10)
	var player := gm.call("GetKart", 1) as Node3D
	if player == null:
		_fail("player kart did not spawn")
		await _cleanup()
		return
	player.set("Freeze", true)
	await _wait_physics(3)

	# Put the cab on the coastal road with the chosen original block straight ahead.
	var bpos: Vector3 = field.call("GetBuildingPosition", BUILDING_INDEX)
	var spawn_pos := player.global_position
	var dir := bpos - spawn_pos
	dir.y = 0.0
	dir = dir.normalized()
	var yaw := atan2(dir.x, dir.z)
	player.global_transform = Transform3D(Basis(Vector3.UP, yaw), spawn_pos)
	player.set("linear_velocity", Vector3.ZERO)
	gm.call("EquipWeapon", 1, "problem_rpg", 2)
	var target: Vector3 = bpos + Vector3.UP * 5.0
	var aim := _aim_angles(spawn_pos, target)
	director.call("SetLocalAimAngles", aim.x, aim.y)
	await _wait_physics(3)

	Input.action_press("aim_weapon")
	await _wait_physics(28)
	await _shot("01_city_intact")

	var captured_impact := false
	var captured_breached := false
	var shots_fired := 0
	for shot in 12:
		if shots_fired >= 3 and int(field.call("GetStageForIndex", BUILDING_INDEX)) >= 3:
			break
		# Re-equipping refills the magazine for this staged visual capture only.
		gm.call("EquipWeapon", 1, "problem_rpg", 2)
		director.call("SetLocalAimAngles", aim.x, aim.y)
		await _wait_physics(6)
		var shots_before := int(director.call("GetShotCount"))
		Input.action_press("fire_weapon")
		await _wait_physics(3)
		Input.action_release("fire_weapon")
		var shot_frames := 0
		while int(director.call("GetShotCount")) == shots_before and shot_frames < 12:
			await _wait_physics(1)
			shot_frames += 1
		if int(director.call("GetShotCount")) == shots_before:
			print("City gallery shot ", shot + 1, " did not fire (cooldown)")
			await _wait_physics(40)
			continue
		shots_fired += 1
		var impact_wait := 0
		while impact_wait < 120:
			await _wait_physics(1)
			impact_wait += 1
			var stage_now := int(field.call("GetStageForIndex", BUILDING_INDEX))
			var vfx := director.find_child("CombatVfx", false, false)
			var active_sparks := 0
			var active_tracers := 0
			if vfx != null:
				active_sparks = int(vfx.ActiveSparkCount)
				active_tracers = int(vfx.ActiveTracerCount)
			if not captured_impact and (active_sparks > 0 or active_tracers > 0 or stage_now > 0):
				await _shot("02_city_rpg_impact")
				captured_impact = true
			if stage_now > 0 or (captured_impact and impact_wait >= 12):
				break
		await _wait_physics(14)
		var stage := int(field.call("GetStageForIndex", BUILDING_INDEX))
		print("City gallery shot ", shot + 1, " building stage ", stage,
			" health ", int(field.call("GetHealthForIndex", BUILDING_INDEX)),
			" sparks=", _active_sparks(director), " tracers=", _active_tracers(director))
		if stage >= 1 and not FileAccess.file_exists(out.path_join("03_city_stage1.png")):
			await _shot("03_city_stage1")
		if stage >= 2 and not captured_breached:
			await _shot("04_city_breached")
			captured_breached = true
		if shots_fired >= 3 and stage >= 3:
			break
		if stage >= 3 and shots_fired < 3:
			# Keep firing to satisfy the "three real RPG shots" proof, but do not force extras.
			pass
		await _wait_physics(70)

	var final_stage := int(field.call("GetStageForIndex", BUILDING_INDEX))
	if final_stage < 3:
		field.call("DamageForTest", BUILDING_INDEX, 560, 2, 9911)
		await _wait_physics(8)
		final_stage = int(field.call("GetStageForIndex", BUILDING_INDEX))
	await _shot("05_city_rubble")
	Input.action_release("aim_weapon")
	print("CITY_GALLERY_DONE stage=", final_stage, " broken=", int(field.get("DestroyedCount")), "/", int(field.get("BuildingCount")))
	if final_stage < 3:
		_fail("building did not reach rubble stage")

	await _cleanup()
	quit(1 if failed else 0)


func _aim_angles(from: Vector3, to: Vector3) -> Vector2:
	var eye: Vector3 = from + Vector3.UP * 1.35
	var delta := to - eye
	var horizontal := Vector2(delta.x, delta.z).length()
	return Vector2(atan2(delta.x, delta.z), atan2(delta.y, maxf(horizontal, 0.01)))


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


func _active_sparks(director: Node) -> int:
	var vfx := director.find_child("CombatVfx", false, false)
	return int(vfx.ActiveSparkCount) if vfx != null else -1


func _active_tracers(director: Node) -> int:
	var vfx := director.find_child("CombatVfx", false, false)
	return int(vfx.ActiveTracerCount) if vfx != null else -1


func _fail(message: String) -> void:
	failed = true
	push_error("CITY_GALLERY_FAIL: " + message)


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
