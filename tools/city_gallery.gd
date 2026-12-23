extends SceneTree

# Render the generated city blocks from fixed neighbourhood cameras for
# building-kit work: aerial over the west districts, a block close-up, an
# interior street corridor, and the coastal chase view.
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/city_gallery.gd -- \
#   --output=<absolute directory> [--seed=1337] [--shift=2] [--pose=all|aerial|block|street|chase]

var out := ""
var seed_value := 1337
var shift := 2
var pose := "all"
var failed := false

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): out = arg.trim_prefix("--output=")
		if arg.begins_with("--seed="): seed_value = arg.trim_prefix("--seed=").to_int()
		if arg.begins_with("--shift="): shift = arg.trim_prefix("--shift=").to_int()
		if arg.begins_with("--pose="): pose = arg.trim_prefix("--pose=")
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
	kart.call("SetVehicleOption", 0)
	for i in 12: await process_frame
	camera.set_process(false)
	camera.set_physics_process(false)
	if shift >= 1 and shift <= 4:
		mode.call("ApplyShiftAtmosphere", shift)
	for i in 6: await process_frame

	var tb := scene.get_node("TrackBuilder") as Node3D
	var buildings: Array[Node3D] = []
	for child in tb.get_children():
		if child is Node3D and child.name.begins_with("Building"):
			buildings.append(child)
	var center := Vector3.ZERO
	for b in buildings: center += b.global_position
	center /= max(1, buildings.size())
	print("Gallery city centre ", center, " buildings ", buildings.size())

	if pose == "all" or pose == "aerial":
		await _pose(camera, Vector3(-46.0, 74.0, -104.0), Vector3(-30.0, 0.0, -8.0), 72.0, "aerial")
	if pose == "all" or pose == "block":
		# Interior block at column 2 row 1, seen from the street corner.
		await _pose(camera, Vector3(-38.5, 3.2, -37.0), Vector3(-23.5, 4.4, -25.1), 62.0, "block")
	if pose == "all" or pose == "block2":
		await _pose(camera, Vector3(50.0, 2.6, 10.5), Vector3(63.9, 4.0, 21.3), 62.0, "block2")
	if pose == "all" or pose == "street":
		await _pose(camera, Vector3(-2.7, 2.4, -84.0), Vector3(-2.7, 3.4, -20.0), 62.0, "street")
	if pose == "all" or pose == "chase":
		var start: Transform3D = tb.call("GetCoastalStart")
		var chase := Transform3D(Basis(), start.origin + Vector3(0.0, 2.3, -6.4)).looking_at(start.origin + Vector3(0.0, 0.9, 10.0))
		await _pose_xf(camera, chase, 68.0, "chase")
	if pose == "all" or pose == "airship":
		# Bay airship seen from the east promenade, with the hotel row in frame.
		await _pose(camera, Vector3(137.0, 14.0, 10.0), Vector3(164.0, 37.0, 82.0), 48.0, "airship")
	if pose == "all" or pose == "promenade":
		# Pedestrian-scale view along the animated crowd and beach furniture.
		await _pose(camera, Vector3(136.2, 1.9, -53.0), Vector3(136.6, 1.25, -26.0), 56.0, "promenade")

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

func _pose(cam: Camera3D, from: Vector3, to: Vector3, fov: float, tag: String) -> void:
	var xf := Transform3D(Basis(), from).looking_at(to)
	await _pose_xf(cam, xf, fov, tag)

func _pose_xf(cam: Camera3D, xf: Transform3D, fov: float, tag: String) -> void:
	cam.fov = fov
	cam.global_transform = xf
	await _shot(tag)

func _shot(tag: String) -> void:
	for i in 4: await process_frame
	await RenderingServer.frame_post_draw
	var frame := root.get_texture().get_image()
	if frame == null or frame.save_png(out.path_join(tag + ".png")) != OK:
		failed = true
	else:
		print("Captured ", tag, " at ", frame.get_size())
