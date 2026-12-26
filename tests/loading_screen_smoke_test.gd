extends SceneTree

# Boot with the project's real entry scene and wait for a usable title screen.
# The render path also checks that animated loading art makes it to the display.
const OUTPUT := "res://artifacts/harness/boot/"
var failed := false
var capture := "--capture-boot" in OS.get_cmdline_user_args()

func _initialize() -> void:
	call_deferred("_run")

func _check(condition: bool, message: String) -> void:
	if condition:
		print("PASS: ", message)
	else:
		failed = true
		push_error("FAIL: " + message)

func _shot(name: String) -> void:
	await RenderingServer.frame_post_draw
	_check(root.get_texture().get_image().save_png(OUTPUT + name + ".png") == OK, "captured " + name)

func _run() -> void:
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var path: String = ProjectSettings.get_setting("application/run/main_scene")
	var boot := (load(path) as PackedScene).instantiate()
	probe.call("ConfigureScene", boot, 1337, OUTPUT + "profile-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()])
	root.add_child(boot)
	current_scene = boot
	for layer_name in ["SignHalo", "LogoHalo", "BarEdgeFlare"]:
		var halo := boot.find_child(layer_name, true, false) as ColorRect
		_check(halo != null and halo.material is ShaderMaterial, layer_name + " retains its radial fade")
	var artwork := {}
	for layer in boot.find_children("*", "TextureRect", true, false):
		if layer.texture and layer.texture.get_width() > 0:
			artwork[layer.texture.resource_path.get_file()] = true
	for image in ["explosion.webp", "hero_taxi.webp", "taxi_sign.webp", "logo.webp", "frame.webp", "loading_bar_frame.webp"]:
		_check(artwork.has(image), "loading art ready " + image)
	var deadline := Time.get_ticks_msec() + 20000
	if capture:
		await create_timer(0.75).timeout
		await _shot("loading")
	while Time.get_ticks_msec() < deadline:
		if current_scene != null and current_scene.scene_file_path == "res://downtown_vancouver.tscn":
			break
		await process_frame
	await process_frame
	await process_frame
	var game := current_scene
	_check(game != null and game.scene_file_path == "res://downtown_vancouver.tscn", "threaded load reached the shipped Vancouver game")
	if game != null:
		var start := game.find_child("StartRunButton", true, false) as Button
		_check(start != null and start.is_visible_in_tree() and not start.disabled, "start button is usable")
		_check(paused, "title suspends simulation")
		_check(not is_instance_valid(boot), "loader was released")
		if capture:
			await _shot("ready")
		current_scene = null
		game.queue_free()
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	quit(1 if failed else 0)
