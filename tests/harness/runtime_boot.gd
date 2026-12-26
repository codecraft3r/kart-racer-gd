extends SceneTree

# Run the configured loader and game, then let native and managed resources drain
# before quitting. A hard frame-limit exit can interrupt the audio mixer.
func _initialize() -> void:
	call_deferred("_boot")

func _boot() -> void:
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var main := String(ProjectSettings.get_setting("application/run/main_scene"))
	var scene := (load(main) as PackedScene).instantiate()
	var folder := "res://artifacts/harness/boot/runtime-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	probe.call("ConfigureScene", scene, 1337, folder)
	root.add_child(scene)
	current_scene = scene
	for i in 180:
		await process_frame
	var deadline := Time.get_ticks_msec() + 20000
	while Time.get_ticks_msec() < deadline and (not current_scene or current_scene.scene_file_path == main):
		await process_frame
	var ready := current_scene != null and current_scene.find_child("StartRunButton", true, false) != null
	if not ready:
		push_error("Boot did not reach the playable title screen")
	var game := current_scene
	current_scene = null
	if is_instance_valid(game):
		game.queue_free()
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	if ready:
		print("PASS: shipped loader, 180 frames, title and explicit shutdown")
	quit(0 if ready else 1)
