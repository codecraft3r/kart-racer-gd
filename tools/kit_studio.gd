extends SceneTree

# Studio shots of the procedural city kit: stages each CityBlock / Roof mesh at
# native scale beyond the city and captures one beauty shot per variant in the
# game's own lighting and grading.
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/kit_studio.gd -- \
#   --output=<absolute directory> [--shift=2]

var out := ""
var shift := 2
var failed := false
const ORIGIN := Vector3(0.0, 0.0, -700.0)

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): out = arg.trim_prefix("--output=")
		if arg.begins_with("--shift="): shift = arg.trim_prefix("--shift=").to_int()
	call_deferred("_run")

func _run() -> void:
	if not out.is_absolute_path() or DisplayServer.get_name() == "headless" or DirAccess.make_dir_recursive_absolute(out) != OK:
		push_error("Use a rendered Godot session with --output=<absolute directory>")
		quit(1)
		return
	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", scene, 1337, out.path_join("profile"))
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await physics_frame
	var shell := scene.get_node("RetroNeonCabShell")
	var mode := scene.get_node("Modes/TaxiMode")
	var camera := scene.get_node("Camera3D") as Camera3D
	mode.set("CountdownSeconds", 0.0)
	scene.get_node("GameManager").set("SoloAiCount", 0)
	shell.call("StartRun")
	await physics_frame
	for i in 12: await process_frame
	camera.set_process(false)
	camera.set_physics_process(false)
	if shift >= 1 and shift <= 4:
		mode.call("ApplyShiftAtmosphere", shift)
	for i in 6: await process_frame

	var tb := scene.get_node("TrackBuilder") as Node3D
	var buildings: Array = []
	var props: Array = []
	for child in tb.get_children():
		if child is MultiMeshInstance3D and child.multimesh != null:
			if child.name.begins_with("CityBlock"): buildings.append(child)
			elif child.name.begins_with("Roof"): props.append(child)
	buildings.sort_custom(func(a, b): return String(a.name) < String(b.name))
	props.sort_custom(func(a, b): return String(a.name) < String(b.name))
	print("KitStudio buildings=", buildings.size(), " props=", props.size())

	# One staged mesh at a time; swap meshes on a single node for speed.
	var hod := MultiMeshInstance3D.new()
	hod.name = "KitStudioStage"
	var mm := MultiMesh.new()
	mm.transform_format = MultiMesh.TRANSFORM_3D
	mm.instance_count = 1
	mm.set_instance_transform(0, Transform3D(Basis(), ORIGIN))
	hod.multimesh = mm
	root.add_child(hod)

	for i in buildings.size():
		var src := buildings[i] as MultiMeshInstance3D
		mm.mesh = src.multimesh.mesh
		hod.material_override = src.material_override
		await process_frame
		var aabb = mm.mesh.get_aabb()
		var h: float = aabb.size.y
		var top: float = aabb.end.y
		var dist: float = maxf(26.0, h * 1.15 + 10.0)
		# Street three-quarter view.
		await _pose(camera, ORIGIN + Vector3(-dist * 0.30, 2.0, -dist), ORIGIN + Vector3(0.0, top * 0.52, 0.0), 52.0, "b%02d" % i)
		# Elevated three-quarter view for the crown.
		await _pose(camera, ORIGIN + Vector3(dist * 0.42, top * 0.92 + 4.0, -dist * 0.85), ORIGIN + Vector3(0.0, top * 0.62, 0.0), 46.0, "b%02d_high" % i)

	for i in props.size():
		var src := props[i] as MultiMeshInstance3D
		mm.mesh = src.multimesh.mesh
		hod.material_override = src.material_override
		await process_frame
		await _pose(camera, ORIGIN + Vector3(-4.6, 3.6, -7.4), ORIGIN + Vector3(0.0, 2.0, 0.0), 46.0, "p%02d" % i)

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
	cam.fov = fov
	cam.global_transform = Transform3D(Basis(), from).looking_at(to)
	await _shot(tag)

func _shot(tag: String) -> void:
	for i in 3: await process_frame
	await RenderingServer.frame_post_draw
	var frame := root.get_texture().get_image()
	if frame == null or frame.save_png(out.path_join(tag + ".png")) != OK:
		failed = true
	else:
		print("Captured ", tag, " at ", frame.get_size())
