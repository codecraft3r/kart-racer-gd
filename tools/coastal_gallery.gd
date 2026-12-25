extends SceneTree

# Render the real city at all four shift lighting states in a disposable profile.
# godot --path . --audio-driver Dummy --fixed-fps 60 --resolution 1280x720 \
#   --script res://tools/coastal_gallery.gd -- --output=<absolute directory>
var out := ""
var seed_value := 1337
var cab := 0
var failed := false
var quick := false

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): out = arg.trim_prefix("--output=")
		if arg.begins_with("--seed="): seed_value = arg.trim_prefix("--seed=").to_int()
		if arg.begins_with("--cab="): cab = arg.trim_prefix("--cab=").to_int()
		if arg == "--quick": quick = true
	call_deferred("_run")

func _run() -> void:
	if not out.is_absolute_path() or DisplayServer.get_name() == "headless" or DirAccess.make_dir_recursive_absolute(out) != OK:
		push_error("Use a rendered Godot session with --output=<absolute directory>")
		quit(1)
		return
	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", scene, seed_value, out.path_join("profile"))
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await physics_frame
	var shell := scene.get_node("RetroNeonCabShell")
	var mode := scene.get_node("Modes/TaxiMode")
	var kart := scene.get_node("Kart") as RigidBody3D
	var camera := scene.get_node("Camera3D") as Camera3D
	mode.set("CountdownSeconds", 0.0)
	scene.get_node("GameManager").set("SoloAiCount", 0)
	seed(seed_value)
	shell.call("StartRun")
	await physics_frame
	kart.call("SetVehicleOption", cab)
	for i in 12: await process_frame
	var contact := kart.find_child("RoadContact", true, false) as MeshInstance3D
	print("Cab option ", kart.get("VehicleOption"), " AI ", kart.get("IsAI"), " pos ", kart.global_position)
	if contact:
		print("Contact ", contact.global_transform, " visible ", contact.is_visible_in_tree(), " layers ", contact.layers, " mask ", camera.cull_mask)
	else:
		push_error("Missing player contact patch")
		failed = true
	var start := kart.global_position
	var chase := camera.global_transform
	camera.set_process(false)
	camera.set_physics_process(false)
	for shift in range(1, 5):
		mode.call("ApplyShiftAtmosphere", shift)
		for i in 6: await process_frame
		camera.global_transform = chase
		await _shot("shift%d" % shift)
		camera.global_position = start + Vector3(3.6, 1.18, -4.2)
		camera.look_at(start + Vector3(0,.64,.0))
		await _shot("rear%d" % shift)
		if quick: break
		camera.global_position = start + Vector3(-4.0, 1.25, 3.84)
		camera.look_at(start + Vector3(0,.54,.0))
		await _shot("front%d" % shift)
		# Elevated view from over the water toward the hotel row and taxi bay.
		camera.global_position = start + Vector3(28, 15, -8)
		camera.look_at(start + Vector3(-3, 4.2, 13))
		await _shot("bay%d" % shift)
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
	for i in 4: await process_frame
	await RenderingServer.frame_post_draw
	var frame := root.get_texture().get_image()
	if frame == null or frame.save_png(out.path_join(tag + ".png")) != OK:
		failed = true
	else:
		print("Captured ", tag, " at ", frame.get_size())
