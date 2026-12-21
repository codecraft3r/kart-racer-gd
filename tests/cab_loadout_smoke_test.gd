extends SceneTree

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var probe := preload("res://tests/harness/CabLoadoutProbe.cs").new()
	var failures: PackedStringArray = probe.call("CheckCabLoadout")
	for failure in failures:
		push_error("FAIL: " + failure)
	var harness := preload("res://tests/harness/HarnessProbe.cs").new()
	harness.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager")
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	harness.call("CollectManagedResources")
	harness.free()
	quit(0 if failures.is_empty() else 1)
