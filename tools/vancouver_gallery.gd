extends SceneTree

# Render the playable 1:1 Downtown Vancouver map at key real locations.
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/vancouver_gallery.gd -- --output=<absolute directory> [--shift=2]

var out := ""
var seed_value := 1337
var shift := 2
var failed := false
var hide_water := false
var hide_ground := false
var quick := false
var debug_road := false
var hide_shops := false

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): out = arg.trim_prefix("--output=")
		if arg.begins_with("--seed="): seed_value = arg.trim_prefix("--seed=").to_int()
		if arg.begins_with("--shift="): shift = arg.trim_prefix("--shift=").to_int()
		if arg == "--hide-water": hide_water = true
		if arg == "--hide-ground": hide_ground = true
		if arg == "--quick": quick = true
		if arg == "--debug-road": debug_road = true
		if arg == "--hide-shops": hide_shops = true
	call_deferred("_run")

func _run() -> void:
	if not out.is_absolute_path() or DisplayServer.get_name() == "headless" or DirAccess.make_dir_recursive_absolute(out) != OK:
		push_error("Use a rendered Godot session with --output=<absolute directory>")
		quit(1)
		return
	var scene := preload("res://downtown_vancouver.tscn").instantiate()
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
	camera.far = 6500.0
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
	if hide_water: tb.get_node("DowntownVancouverWater").visible = false
	if hide_ground: scene.get_node("Ground").visible = false
	if debug_road:
		tb.get_node("DowntownVancouverLand").visible = false
		tb.get_node("DowntownVancouverWater").visible = false
		var red := StandardMaterial3D.new()
		red.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		red.albedo_color = Color(1.0, 0.12, 0.18)
		red.cull_mode = BaseMaterial3D.CULL_DISABLED
		tb.get_node("DowntownVancouverRoads").material_override = red
	if hide_shops:
		for child in tb.get_children():
			if String(child.name).begins_with("RepairShop_Vancouver"):
				child.visible = false
	var start: Transform3D = tb.call("GetCoastalStart")
	print("VANCOUVER spawn ", start.origin, " yaw ", start.basis.get_euler().y)
	var map_data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://assets/maps/downtown_vancouver.json"))
	var landmarks := {}
	for item in map_data.get("landmarks", []):
		landmarks[item["kind"]] = Vector3(float(item["x"]), 0.0, float(item["z"]))

	await _pose(camera, Vector3(120.0, 840.0, -1450.0), Vector3(0.0, 20.0, 0.0), 62.0, "whole-island")
	var chase := Transform3D(Basis(), start.origin + Vector3(0.0, 2.5, -6.8)).looking_at(start.origin + Vector3(0.0, 1.0, 12.0))
	await _pose_xf(camera, chase, 68.0, "burrard-spawn")
	if quick:
		await _finish(scene, shell, probe)
		return
	await _shot(camera, Vector3(-34.0, 115.0, -70.0), Vector3(0.0, 12.0, 60.0), 62.0, "downtown-avenue")
	if landmarks.has("canada_place"):
		var p: Vector3 = landmarks["canada_place"]
		await _shot(camera, p + Vector3(62.0, 31.0, 72.0), p + Vector3(0.0, 9.0, 0.0), 54.0, "canada-place")
	if landmarks.has("harbour_centre"):
		var p: Vector3 = landmarks["harbour_centre"]
		await _shot(camera, p + Vector3(-90.0, 66.0, 120.0), p + Vector3(0.0, 34.0, 0.0), 55.0, "harbour-centre")
	if landmarks.has("bc_place"):
		var p: Vector3 = landmarks["bc_place"]
		await _shot(camera, p + Vector3(-120.0, 88.0, 146.0), p + Vector3(0.0, 16.0, 0.0), 55.0, "bc-place")
	if landmarks.has("science_world"):
		var p: Vector3 = landmarks["science_world"]
		await _shot(camera, p + Vector3(-85.0, 41.0, 108.0), p + Vector3(0.0, 17.0, 0.0), 52.0, "science-world")
	if landmarks.has("steam_clock"):
		var p: Vector3 = landmarks["steam_clock"]
		await _shot(camera, p + Vector3(12.5, 4.7, 3.5), p + Vector3(0.0, 4.4, 0.0), 52.0, "gastown")
	var bays: Array = map_data.get("repair_bays", [])
	if bays.size() > 0:
		var bay: Dictionary = bays[0]
		var b := Vector3(float(bay["x"]), 0.0, float(bay["z"]))
		var yaw := float(bay["yaw"])
		var toward_road := Vector3(-sin(yaw), 0.0, -cos(yaw))
		var road_offset := float(bay.get("road_offset", 19.0))
		await _shot(camera, b + toward_road * road_offset + Vector3(0.0, 3.8, 0.0), b + Vector3(0.0, 2.4, 0.0), 58.0, "pit-bay")

	await _finish(scene, shell, probe)

func _finish(scene: Node, shell: Node, probe: Variant) -> void:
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
	await _pose_xf(cam, Transform3D(Basis(), from).looking_at(to), fov, tag)

func _pose_xf(cam: Camera3D, xf: Transform3D, fov: float, tag: String) -> void:
	cam.fov = fov
	cam.global_transform = xf
	await _shot(cam, xf.origin, xf.origin + (-xf.basis.z), fov, tag)

func _shot(cam: Camera3D, from: Vector3, to: Vector3, fov: float, tag: String) -> void:
	cam.fov = fov
	cam.global_transform = Transform3D(Basis(), from).looking_at(to)
	for i in 4: await process_frame
	await RenderingServer.frame_post_draw
	var frame := root.get_texture().get_image()
	if frame == null or frame.save_png(out.path_join(tag + ".png")) != OK:
		failed = true
	else:
		print("Captured ", tag, " at ", frame.get_size())
