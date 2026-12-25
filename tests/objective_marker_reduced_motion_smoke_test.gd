extends SceneTree

# World pickup markers keep their visibility and exact resting height when
# reduced motion is enabled, then resume their gentle bob when it is disabled.
var _bad := 0

func _initialize() -> void:
	call_deferred("_run")

func _ok(cond: bool, msg: String) -> void:
	if cond:
		print("PASS: " + msg)
	else:
		_bad += 1
		push_error("FAIL: " + msg)

func _run() -> void:
	var level := preload("res://downtown_vancouver.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/objective-marker-%d" % Time.get_ticks_usec()
	probe.call("ConfigureScene", level, 1337, profile)
	root.add_child(level)
	current_scene = level
	await process_frame
	await physics_frame
	var shell := level.get_node("RetroNeonCabShell")
	var mode := level.get_node("Modes/TaxiMode")
	var manager := level.get_node("GameManager")
	manager.set("SoloAiCount", 0)
	mode.set("CountdownSeconds", 0.0)
	seed(1337)
	shell.call("StartRun")
	for _i in 4:
		await physics_frame

	var marker: Node3D = null
	for child in mode.find_children("HolographicArrow", "Node3D", true, false):
		if (child as Node3D).visible:
			marker = child as Node3D
			break
	_ok(marker != null, "the objective pickup exposes a visible world marker")
	if marker == null:
		await _cleanup(level, probe)
		return

	probe.call("SetReducedMotion", true)
	await physics_frame
	await physics_frame
	var resting_y := marker.position.y
	var stable := true
	for _i in 45:
		await physics_frame
		if absf(marker.position.y - resting_y) > 0.001:
			stable = false
	_ok(stable and marker.visible, "reduced motion freezes the marker at its resting height")

	probe.call("SetReducedMotion", false)
	var low := marker.position.y
	var high := marker.position.y
	for _i in 90:
		await physics_frame
		low = minf(low, marker.position.y)
		high = maxf(high, marker.position.y)
	_ok(high - low > 0.12 and marker.visible, "normal motion restores the marker bob")

	await _cleanup(level, probe)

func _cleanup(level: Node, probe: Object) -> void:
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	level.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	if _bad == 0:
		print("PASS: objective marker reduced-motion smoke test")
	else:
		push_error("Objective marker reduced-motion smoke test failed: %d" % _bad)
	quit(1 if _bad > 0 else 0)
