extends SceneTree

# Captures the live downtown countdown/GO beat for presentation evidence.
# Usage: godot --path . --rendering-driver opengl3 --audio-driver Dummy \
#   --fixed-fps 60 --resolution 1280x720 --script res://tools/overnight_countdown.gd \
#   -- --output=<absolute dir> [--seed=1337]

const MAIN_SCENE := "res://downtown_vancouver.tscn"
const DEFAULT_SEED := 1337

var _output := ""
var _seed := DEFAULT_SEED
var _events: Array[Dictionary] = []
var _errors: Array[String] = []

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): _output = arg.trim_prefix("--output=").strip_edges()
		elif arg.begins_with("--seed="): _seed = int(arg.trim_prefix("--seed="))
	call_deferred("_run")

func _run() -> void:
	if _output.is_empty() or not _output.is_absolute_path():
		printerr("OVERNIGHT_COUNTDOWN_ERROR: --output must be an absolute path")
		quit(1)
		return
	if DisplayServer.get_name() == "headless":
		printerr("OVERNIGHT_COUNTDOWN_ERROR: rendered window required")
		quit(1)
		return
	if DirAccess.make_dir_recursive_absolute(_output) != OK:
		printerr("OVERNIGHT_COUNTDOWN_ERROR: cannot create output")
		quit(1)
		return

	seed(_seed)
	var packed := load(MAIN_SCENE) as PackedScene
	var scene := packed.instantiate()
	var track := scene.get_node_or_null("TrackBuilder")
	if track == null:
		_fail("TrackBuilder missing")
		return
	track.set("Seed", _seed)
	var probe_script := load("res://tests/harness/HarnessProbe.cs")
	var probe = probe_script.new()
	var profile_dir := _output.path_join("profile")
	DirAccess.make_dir_recursive_absolute(profile_dir)
	probe.call("ConfigureScene", scene, _seed, profile_dir)
	scene.add_child(probe)
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await physics_frame

	var shell := scene.get_node_or_null("RetroNeonCabShell")
	var mode := scene.get_node_or_null("Modes/TaxiMode")
	var manager := scene.get_node_or_null("GameManager")
	if shell == null or mode == null or manager == null:
		await _teardown(scene, probe)
		_fail("required nodes missing")
		return
	manager.set("SoloAiCount", 0)
	mode.set("CountdownSeconds", 3.0)
	shell.call("StartRun")
	await process_frame
	var label := shell.find_child("CountdownLabel", true, false) as Label
	if label == null:
		await _teardown(scene, probe)
		_fail("CountdownLabel missing")
		return

	var last_text := ""
	var go_seen_at := -1
	for tick in 420:
		await physics_frame
		var visible_now := label.visible and not label.text.is_empty()
		var text_now := label.text if visible_now else ""
		if text_now != last_text:
			var entry := {
				"tick": tick,
				"text": text_now,
				"visible": visible_now,
				"scale": [label.scale.x, label.scale.y],
				"alpha": label.modulate.a,
			}
			if visible_now:
				await process_frame
				await RenderingServer.frame_post_draw
				var image := root.get_texture().get_image()
				var filename := "%02d_countdown_%s.png" % [_events.size(), text_now.to_lower()]
				var path := _output.path_join(filename)
				var err := image.save_png(path) if image != null and not image.is_empty() else FAILED
				entry["path"] = path
				entry["saved"] = err == OK
				print("COUNTDOWN %d '%s' saved=%s scale=%.2f" % [tick, text_now, str(err == OK), label.scale.x])
			if text_now == "GO":
				go_seen_at = tick
			_events.append(entry)
			last_text = text_now
		if go_seen_at >= 0 and not visible_now and tick > go_seen_at + 3:
			break

	var seen_three := false
	var seen_two := false
	var seen_one := false
	var seen_go := false
	for event in _events:
		match String(event.get("text", "")):
			"3": seen_three = true
			"2": seen_two = true
			"1": seen_one = true
			"GO": seen_go = true
	if not (seen_three and seen_two and seen_one and seen_go):
		_errors.append("countdown sequence incomplete: %s" % str(_events))
	if label.visible and label.text == "GO":
		_errors.append("GO label did not clear")

	var manifest := {
		"tool": "overnight_countdown_v1",
		"seed": _seed,
		"main_scene": MAIN_SCENE,
		"events": _events,
		"errors": _errors,
		"completed": _errors.is_empty(),
	}
	var manifest_file := FileAccess.open(_output.path_join("manifest.json"), FileAccess.WRITE)
	if manifest_file != null:
		manifest_file.store_string(JSON.stringify(manifest, "\t"))
		manifest_file.close()
	await _teardown(scene, probe)
	if _errors.is_empty():
		print("OVERNIGHT_COUNTDOWN_OK %d events" % _events.size())
		quit(0)
	else:
		printerr("OVERNIGHT_COUNTDOWN_ERROR: %s" % str(_errors))
		quit(1)

func _fail(message: String) -> void:
	printerr("OVERNIGHT_COUNTDOWN_ERROR: %s" % message)
	quit(1)

func _teardown(scene: Node, probe) -> void:
	if is_instance_valid(scene):
		var shell := scene.find_child("RetroNeonCabShell", true, false)
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
		if current_scene == scene:
			current_scene = null
		scene.queue_free()
	var cleanup_probe = preload("res://tests/harness/HarnessProbe.cs").new()
	cleanup_probe.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager")
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	cleanup_probe.call("CollectManagedResources")
	cleanup_probe.free()
	if probe != null and is_instance_valid(probe):
		probe = null
	await process_frame
