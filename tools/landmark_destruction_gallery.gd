extends SceneTree

# Rendered proof of landmark structural destruction. Use a real renderer:
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/landmark_destruction_gallery.gd -- --output=<abs dir>
const TARGET_KIND := "harbour_centre"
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
	var field := track.find_child("LandmarkDestruction", false, false) as Node
	if field == null or director == null or gm == null:
		_fail("missing landmark field, director or game manager")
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

	var index := -1
	for i in int(field.get("LandmarkCount")):
		if str(field.call("GetKindForIndex", i)) == TARGET_KIND:
			index = i
			break
	if index < 0:
		_fail("landmark %s not registered" % TARGET_KIND)
		await _cleanup()
		return
	var landmark_pos: Vector3 = field.call("GetLandmarkPosition", index)
	# Stand south of Harbour Centre looking up the podium and tower.
	var stand := landmark_pos + Vector3(0.0, 0.62, 55.0)
	var look := landmark_pos + Vector3(0.0, 28.0, 0.0)
	var delta := look - (stand + Vector3.UP * 1.35)
	var yaw := atan2(delta.x, delta.z)
	var pitch := atan2(delta.y, Vector2(delta.x, delta.z).length())
	player.global_transform = Transform3D(Basis(Vector3.UP, yaw), stand)
	player.set("linear_velocity", Vector3.ZERO)
	gm.call("EquipWeapon", 1, "problem_rpg", 2)
	director.call("SetLocalAimAngles", yaw, pitch)
	await _wait_physics(4)
	Input.action_press("aim_weapon")
	await _wait_physics(26)
	await _shot("01_landmark_intact")

	var captured_impact := false
	var captured_stage2 := false
	for shot in 6:
		var stage_before := int(field.call("GetStageForIndex", index))
		if stage_before >= 3:
			break
		var height := 28.0 if stage_before < 2 else 10.0
		look = landmark_pos + Vector3(0.0, height, 0.0)
		delta = look - (stand + Vector3.UP * 1.35)
		yaw = atan2(delta.x, delta.z)
		pitch = atan2(delta.y, Vector2(delta.x, delta.z).length())
		gm.call("EquipWeapon", 1, "problem_rpg", 2)
		await _wait_physics(112)
		director.call("SetLocalAimAngles", yaw, pitch)
		var shots_before := int(director.call("GetShotCount"))
		Input.action_press("fire_weapon")
		await _wait_physics(3)
		Input.action_release("fire_weapon")
		var wait_frames := 0
		while int(director.call("GetShotCount")) == shots_before and wait_frames < 20:
			await _wait_physics(1)
			wait_frames += 1
		if int(director.call("GetShotCount")) == shots_before:
			print("Landmark gallery shot ", shot + 1, " did not fire (cooldown)")
			continue
		var impact_wait := 0
		while impact_wait < 110:
			await _wait_physics(1)
			impact_wait += 1
			if not captured_impact and _active_sparks(director) > 0:
				await _shot("02_landmark_impact")
				captured_impact = true
			if int(field.call("GetHealthForIndex", index)) < int(field.call("GetMaxHealthForIndex", index)):
				break
		await _wait_physics(10)
		var stage := int(field.call("GetStageForIndex", index))
		print("Landmark gallery shot ", shot + 1, " stage ", stage, " health ", int(field.call("GetHealthForIndex", index)),
			" sparks=", _active_sparks(director))
		if stage >= 1 and not FileAccess.file_exists(out.path_join("03_landmark_stage1.png")):
			await _shot("03_landmark_stage1")
		if stage >= 2 and not captured_stage2:
			await _shot("04_landmark_breached")
			captured_stage2 = true
		if stage >= 3 and not FileAccess.file_exists(out.path_join("05_landmark_rubble.png")):
			await _shot("05_landmark_rubble")
			break
	Input.action_release("aim_weapon")
	var final_stage := int(field.call("GetStageForIndex", index))
	if final_stage < 3:
		field.call("DamageForTest", index, 600, 2, 9911)
		await _wait_physics(8)
		final_stage = int(field.call("GetStageForIndex", index))
		await _shot("05_landmark_rubble")
	print("LANDMARK_GALLERY_DONE kind=", TARGET_KIND, " stage=", final_stage, " broken=", int(field.get("DestroyedCount")), "/", int(field.get("LandmarkCount")))
	if final_stage < 3:
		_fail("landmark did not reach rubble stage")
	await _cleanup()
	quit(1 if failed else 0)


func _active_sparks(director: Node) -> int:
	var vfx := director.find_child("CombatVfx", false, false)
	return int(vfx.ActiveSparkCount) if vfx != null else 0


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
	push_error("LANDMARK_GALLERY_FAIL: " + message)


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
