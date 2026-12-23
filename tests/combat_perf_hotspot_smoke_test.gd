extends SceneTree

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var failures: Array[String] = []
	var probe := preload("res://tests/harness/CombatPerfHotspotProbe.cs").new()
	for failure in probe.call("CheckCombatPerfHotspots"):
		failures.append(str(failure))
		push_error("COMBAT_PERF_HOTSPOT_FAIL: %s" % failure)
	var alloc_probe := preload("res://tests/harness/CombatAllocationProbe.cs").new()
	for failure in alloc_probe.call("CheckWeaponStatsCacheReuse"):
		failures.append(str(failure))
		push_error("COMBAT_ALLOCATION_FAIL: %s" % failure)
	var harness := preload("res://tests/harness/HarnessProbe.cs").new()
	harness.call("ReleaseAudioManagerResources")
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	harness.call("CollectManagedResources")
	harness.free()
	if failures.is_empty():
		print("COMBAT_PERF_HOTSPOT_SMOKE_PASS")
		quit(0)
	else:
		print("COMBAT_PERF_HOTSPOT_SMOKE_FAIL count=%d" % failures.size())
		quit(1)
