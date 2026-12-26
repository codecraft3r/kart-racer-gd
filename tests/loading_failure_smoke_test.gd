extends SceneTree

# Deterministic loading failure + recovery smoke test.
# - Points the loading screen at a missing scene to force a terminal load error.
# - Verifies the error UI is visible, accessible, and actionable.
# - Retries with a valid packed scene and confirms the transition completes.

const MISSING_SCENE := "res://__missing_loading_target__.tscn"

var failed := false


func _initialize() -> void:
	call_deferred("_run")


func _check(condition: bool, message: String) -> void:
	if condition:
		print("PASS: ", message)
	else:
		failed = true
		push_error("FAIL: " + message)


func _wait_frames(count: int) -> void:
	for _i in range(count):
		await process_frame


func _find_button(root: Node, node_name: String) -> Button:
	var node := root.find_child(node_name, true, false)
	return node as Button


func _make_recovery_scene_path() -> String:
	var dir_err := DirAccess.make_dir_recursive_absolute("user://")
	_check(dir_err == OK or DirAccess.dir_exists_absolute("user://"), "user:// is available for recovery scene")
	var packed := PackedScene.new()
	var node := Control.new()
	node.name = "RecoveryTarget"
	var pack_err := packed.pack(node)
	node.free()
	_check(pack_err == OK, "packed recovery scene")
	var path := "user://loading_failure_recovery_%d_%d.tscn" % [OS.get_process_id(), Time.get_ticks_usec()]
	var save_err := ResourceSaver.save(packed, path)
	_check(save_err == OK, "saved recovery scene")
	return path


func _run() -> void:
	var loader := load("res://loading_screen.tscn").instantiate() as Control
	_check(loader != null, "loading screen instantiated")
	if loader == null:
		quit(1)
		return

	loader.set("TargetScenePath", MISSING_SCENE)
	root.add_child(loader)
	current_scene = loader

	# Give the loader enough frames to request/load and surface the terminal error.
	var deadline := Time.get_ticks_msec() + 5000
	var error_panel: Control = null
	var error_label: Label = null
	var retry_button: Button = null
	var quit_button: Button = null
	while Time.get_ticks_msec() < deadline:
		error_panel = loader.find_child("ErrorPanel", true, false) as Control
		error_label = loader.find_child("ErrorMessage", true, false) as Label
		retry_button = _find_button(loader, "RetryButton")
		quit_button = _find_button(loader, "QuitButton")
		if error_panel != null and error_panel.visible and retry_button != null and quit_button != null:
			break
		await process_frame

	_check(error_panel != null, "error panel exists")
	_check(error_panel != null and error_panel.visible, "terminal error panel is visible")
	_check(error_label != null, "error message label exists")
	if error_label != null:
		_check(error_label.text.find("Couldn't load") != -1, "error message is user-facing")
		_check(error_label.get("accessibility_name") == "Loading error message", "error message has accessible name")
		_check(int(error_label.get("accessibility_live")) == 2, "error message is an assertive live region")

	var status_label := loader.find_child("StatusLabel", true, false) as Label
	var hint_label := loader.find_child("HintLabel", true, false) as Label
	if status_label != null:
		_check(status_label.text == "DISPATCH FAILED", "status label shows terminal failure")
	if hint_label != null:
		_check(hint_label.text == "SELECT RETRY OR QUIT", "hint label directs user to retry or quit")

	_check(retry_button != null, "retry button exists")
	_check(quit_button != null, "quit button exists")
	if retry_button != null:
		_check(retry_button.visible, "retry button is visible")
		_check(not retry_button.disabled, "retry button is enabled")
		_check(retry_button.focus_mode == Control.FOCUS_ALL, "retry button is focusable")
		_check(retry_button.text == "RETRY", "retry button label is clear")
		_check(str(retry_button.get("accessibility_name")) == "RETRY", "retry button has accessible name")
	if quit_button != null:
		_check(quit_button.visible, "quit button is visible")
		_check(not quit_button.disabled, "quit button is enabled")
		_check(quit_button.focus_mode == Control.FOCUS_ALL, "quit button is focusable")
		_check(quit_button.text == "QUIT", "quit button label is clear")
		_check(str(quit_button.get("accessibility_name")) == "QUIT", "quit button has accessible name")

	# Focus may be claimed by the button; at minimum the retry action must be the focused control.
	await _wait_frames(2)
	if retry_button != null:
		_check(retry_button.has_focus(), "retry button receives default focus")

	# Recovery: point at a valid scene, press Retry, and confirm the scene changes.
	var recovery_path := _make_recovery_scene_path()
	loader.set("TargetScenePath", recovery_path)

	if retry_button != null:
		retry_button.emit_signal("pressed")
	else:
		_check(false, "cannot trigger retry without button")

	var recovery_deadline := Time.get_ticks_msec() + 5000
	while Time.get_ticks_msec() < recovery_deadline:
		if current_scene != null and current_scene != loader and str(current_scene.name) == "RecoveryTarget":
			break
		await process_frame

	_check(current_scene != null and current_scene != loader, "retry recovered into a new scene")
	if current_scene != null:
		_check(str(current_scene.name) == "RecoveryTarget", "recovered scene is the valid target")
		_check(not is_instance_valid(loader) or loader.is_queued_for_deletion(), "failed loader was released after recovery")

	# Cleanup temp file best-effort (deterministic path, safe to leave if removal fails).
	if FileAccess.file_exists(recovery_path):
		var absolute_path := ProjectSettings.globalize_path(recovery_path)
		DirAccess.remove_absolute(absolute_path)

	if current_scene != null and is_instance_valid(current_scene):
		current_scene.queue_free()
		current_scene = null

	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	quit(1 if failed else 0)
