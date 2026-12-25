extends SceneTree

# Drives the real cab through the opening boulevard and captures live chase frames.
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/visual_drive_tour.gd -- --output=<absolute directory>

var out := ""
var seed_value := 1337
var shift := 1
var failed := false
var map_name := "city"

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): out = arg.trim_prefix("--output=")
		if arg.begins_with("--seed="): seed_value = arg.trim_prefix("--seed=").to_int()
		if arg.begins_with("--shift="): shift = arg.trim_prefix("--shift=").to_int()
		if arg.begins_with("--map="): map_name = arg.trim_prefix("--map=")
	call_deferred("_run")

func _run() -> void:
	if not out.is_absolute_path() or DisplayServer.get_name() == "headless" or DirAccess.make_dir_recursive_absolute(out) != OK:
		push_error("Use a rendered Godot session with --output=<absolute directory>")
		quit(1)
		return
	var scene_path := "res://downtown_vancouver.tscn" if map_name == "vancouver" else "res://default_3d.tscn"
	var scene := (load(scene_path) as PackedScene).instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", scene, seed_value, out.path_join("profile"))
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await physics_frame
	var shell := scene.get_node("RetroNeonCabShell")
	var mode := scene.get_node("Modes/TaxiMode")
	var kart := scene.get_node("Kart") as RigidBody3D
	mode.set("CountdownSeconds", 0.0)
	scene.get_node("GameManager").set("SoloAiCount", 0)
	seed(seed_value)
	shell.call("StartRun")
	await physics_frame
	for i in 12: await process_frame
	if shift >= 1 and shift <= 4:
		mode.call("ApplyShiftAtmosphere", shift)
		for i in 4: await process_frame
	await _shot("00-standby")

	Input.action_press("move_forward")
	for i in 70: await physics_frame
	await _shot("01-launch")
	for i in 90: await physics_frame
	await _shot("02-cruise")
	Input.action_press("move_right")
	Input.action_press("drift")
	for i in 22: await physics_frame
	await _shot("03-drift")
	Input.action_release("move_right")
	Input.action_release("drift")
	Input.action_release("move_forward")
	for i in 9: await physics_frame
	print("DRIVE speed=", snappedf((kart as RigidBody3D).linear_velocity.length(), 0.1),
		" pos=", kart.global_position, " camera_fov=", (scene.get_node("Camera3D") as Camera3D).fov)

	shell.call("ExitToMainMenu")
	await process_frame
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	quit(1 if failed else 0)

func _shot(tag: String) -> void:
	for i in 3: await process_frame
	await RenderingServer.frame_post_draw
	var frame := root.get_texture().get_image()
	if frame == null or frame.save_png(out.path_join(tag + ".png")) != OK:
		failed = true
	else:
		print("Captured ", tag, " at ", frame.get_size())
