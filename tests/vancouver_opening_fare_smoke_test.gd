extends SceneTree

# Confirms the solo opening fare spawns ahead of the Burrard start transform.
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
	var profile := "res://artifacts/harness/opening-fare-%d" % Time.get_ticks_usec()
	probe.call("ConfigureScene", level, 1337, profile)
	var tb := level.get_node("TrackBuilder") as Node3D
	var taxi_mode := level.get_node("Modes/TaxiMode")
	var shell := level.get_node("RetroNeonCabShell")
	var manager := level.get_node("GameManager")
	manager.set("SoloAiCount", 0)
	taxi_mode.set("CountdownSeconds", 0.0)
	taxi_mode.set("WinningCashTarget", 100000)
	root.add_child(level)
	current_scene = level
	await process_frame
	await physics_frame
	seed(1337)
	shell.call("StartRun")
	await physics_frame
	await physics_frame

	_ok(tb != null, "TrackBuilder exists")
	_ok(taxi_mode != null, "TaxiMode exists")
	if tb == null or taxi_mode == null:
		await _cleanup(level, probe)
		return

	var start: Transform3D = tb.call("GetCoastalStart")
	var forward: Vector3 = start.basis.z
	forward.y = 0.0
	_ok(forward.length_squared() > 0.0001, "coastal start has a horizontal forward axis")
	if forward.length_squared() <= 0.0001:
		await _cleanup(level, probe)
		return
	forward = forward.normalized()
	var right: Vector3 = Vector3.UP.cross(forward).normalized()

	var opening_zone: Area3D = null
	var opening_index := 2147483647
	var other_zones: Array = []
	for child in taxi_mode.get_children():
		if not (child is Area3D):
			continue
		var child_name := String(child.name)
		if not child_name.begins_with("PickupZone_"):
			continue
		var suffix := child_name.trim_prefix("PickupZone_")
		if not suffix.is_valid_int():
			continue
		var index := int(suffix)
		if index < opening_index:
			opening_index = index
			opening_zone = child as Area3D
	for child in taxi_mode.get_children():
		if child is Area3D and String(child.name).begins_with("PickupZone_") and not child.is_queued_for_deletion():
			if child != opening_zone:
				other_zones.append(child)

	_ok(opening_zone != null, "opening pickup zone exists")
	if opening_zone == null:
		await _cleanup(level, probe)
		return

	var delta: Vector3 = opening_zone.global_position - start.origin
	delta.y = 0.0
	var forward_distance := delta.dot(forward)
	var lateral_distance := absf(delta.dot(right))
	_ok(forward_distance >= 12.0 and forward_distance <= 150.0, "opening fare is ahead of spawn within 12-150 m (forward=%.2f)" % forward_distance)
	_ok(lateral_distance <= 12.0, "opening fare stays in spawn corridor (lateral=%.2f)" % lateral_distance)
	_ok(forward_distance > 0.0, "opening fare is forward-aligned")

	var intersections: Array = tb.call("GetIntersectionPositionsArray")
	var matched_intersection := false
	for point in intersections:
		if (point as Vector3).distance_to(opening_zone.global_position) <= 0.5:
			matched_intersection = true
			break
	_ok(matched_intersection, "opening fare sits on a TrackBuilder intersection")

	# Rivals should compete over the other fares so the six-AI launch does not
	# collapse into a pileup on the reserved opener. Player/non-rival scoring
	# and the single-zone fallback stay unchanged.
	var rival_target: Vector3 = taxi_mode.call("GetStrategicPickupPosition", start.origin, 101)
	_ok(other_zones.size() >= 1, "at least one alternative fare exists for rivals")
	if other_zones.size() >= 1:
		_ok(rival_target.distance_to(opening_zone.global_position) > 1.0, "rival skips reserved opening fare when alternatives exist")
		var matched_other := false
		for zone in other_zones:
			if rival_target.distance_to((zone as Node3D).global_position) <= 0.05:
				matched_other = true
				break
		_ok(matched_other, "rival selects one of the other strategic active fares")
		var opening_distance := opening_zone.global_position.distance_to(start.origin)
		var nearest_other := 1.0e30
		for zone in other_zones:
			nearest_other = minf(nearest_other, (zone as Node3D).global_position.distance_to(start.origin))
		_ok(opening_distance + 15.0 <= nearest_other, "opening fare is clearly the nearest player objective")

	var expected_score := -1.0e30
	var expected_target := Vector3.ZERO
	for child in taxi_mode.get_children():
		if not (child is Area3D) or not String(child.name).begins_with("PickupZone_") or child.is_queued_for_deletion():
			continue
		var zone := child as Area3D
		var dist := start.origin.distance_to(zone.global_position)
		var value := 100.0
		match int(zone.get("Wealth")):
			1: value = 200.0
			2: value = 350.0
		if int(zone.get("Archetype")) == 1:
			value *= 1.4
		var score := value - dist * 0.85
		if score > expected_score:
			expected_score = score
			expected_target = zone.global_position
	var prior_target: Vector3 = taxi_mode.call("GetStrategicPickupPosition", start.origin, 0)
	_ok(prior_target.distance_to(expected_target) <= 0.05, "non-rival strategic pickup scoring is unchanged")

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
		print("PASS: Vancouver opening fare smoke test")
	else:
		push_error("Vancouver opening fare smoke test failed: %d" % _bad)
	quit(1 if _bad > 0 else 0)
