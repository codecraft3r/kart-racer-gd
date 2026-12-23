extends SceneTree

# Capture the native front end without driving the city.
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --resolution 1280x720 --script res://tools/visual_frontend.gd -- --output=<absolute directory>
var out := ""
var seed_value := 1337
var failed := false

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): out = arg.trim_prefix("--output=")
		if arg.begins_with("--seed="): seed_value = arg.trim_prefix("--seed=").to_int()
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
	for i in 20: await process_frame
	await _shot("01-main-menu")
	var shell := scene.get_node("RetroNeonCabShell")
	shell.call("OpenSettings", "main")
	for i in 8: await process_frame
	await _shot("02-settings")
	shell.call("CloseSettings")
	for i in 6: await process_frame
	shell.call("OpenCredits")
	for i in 8: await process_frame
	await _shot("03-credits")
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
