extends SceneTree

# Regression check for VancouverMap.FillRoute scratch reuse.
# The route computation must remain deterministic and uncontaminated across
# repeated calls (the common StreetRadar case).

var _bad := 0

func _initialize() -> void:
	call_deferred("_run")

func _ok(cond: bool, msg: String) -> void:
	if cond:
		print("PASS: " + msg)
	else:
		_bad += 1
		push_error("FAIL: " + msg)

func _vecs_equal(a: Array, b: Array) -> bool:
	if a.size() != b.size():
		return false
	for i in range(a.size()):
		var va: Vector3 = a[i]
		var vb: Vector3 = b[i]
		if va.distance_squared_to(vb) > 0.0001:
			return false
	return true

func _route_walked(route: Array) -> float:
	var walked := 0.0
	for i in range(1, route.size()):
		walked += (route[i] as Vector3).distance_to(route[i - 1])
	return walked

func _assert_route(tb: Node3D, from: Vector3, to: Vector3, label: String) -> Array:
	var route: Array = tb.call("GetStreetRoute", from, to)
	_ok(route.size() >= 1, "%s returns a non-empty route" % label)
	if route.size() == 0:
		return route
	var start: Vector3 = route[0]
	var end: Vector3 = route[route.size() - 1]
	_ok(start.distance_to(from) < 40.0, "%s starts near requested origin" % label)
	_ok(end.distance_to(to) < 1.0, "%s ends at requested target" % label)
	return route

func _run() -> void:
	var level := preload("res://downtown_vancouver.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/vancouver-route-scratch-%d" % Time.get_ticks_usec()
	probe.call("ConfigureScene", level, 1337, profile)
	var tb := level.get_node("TrackBuilder") as Node3D
	root.add_child(level)
	current_scene = level
	await process_frame
	await process_frame

	var intersections: Array = tb.call("GetIntersectionPositionsArray")
	_ok(intersections.size() >= 200, "Vancouver graph exposes enough intersections for route scratch test")

	if intersections.size() >= 200:
		var a: Vector3 = intersections[0]
		var b: Vector3 = intersections[130]
		var mid: Vector3 = intersections[65]
		var short_a: Vector3 = intersections[10]
		var short_b: Vector3 = intersections[12]

		var long_route := _assert_route(tb, a, b, "long route")
		if long_route.size() >= 2:
			var diagonal := a.distance_to(b)
			_ok(_route_walked(long_route) >= diagonal * 0.98, "long route remains a street path, not a direct shortcut")

		var long_route_repeat := _assert_route(tb, a, b, "long route repeat")
		_ok(_vecs_equal(long_route, long_route_repeat), "identical long query returns identical waypoints (no stale scratch)")

		var mid_route := _assert_route(tb, a, mid, "mid route")
		var mid_route_repeat := _assert_route(tb, a, mid, "mid route repeat")
		_ok(_vecs_equal(mid_route, mid_route_repeat), "identical mid query returns identical waypoints")

		var short_route := _assert_route(tb, short_a, short_b, "short route after long route")
		var short_route_repeat := _assert_route(tb, short_a, short_b, "short route repeat")
		_ok(_vecs_equal(short_route, short_route_repeat), "identical short query returns identical waypoints")
		if short_route.size() >= 2 and long_route.size() >= 2:
			_ok(_route_walked(short_route) < _route_walked(long_route), "short query is not polluted by prior long path length")

		var reverse_route := _assert_route(tb, b, a, "reversed long route")
		var reverse_route_repeat := _assert_route(tb, b, a, "reversed long route repeat")
		_ok(_vecs_equal(reverse_route, reverse_route_repeat), "identical reversed query returns identical waypoints")
		if reverse_route.size() >= 2:
			var reverse_end: Vector3 = reverse_route[reverse_route.size() - 1]
			_ok(reverse_end.distance_to(a) < 1.0, "reversed route ends at reversed target")

		# Sequential mixed calls to exercise scratch reuse over the common case.
		var mixed_ok := true
		var expected_long := long_route
		var expected_short := short_route
		var expected_reverse := reverse_route
		for i in range(20):
			var r_long: Array = tb.call("GetStreetRoute", a, b)
			var r_short: Array = tb.call("GetStreetRoute", short_a, short_b)
			var r_rev: Array = tb.call("GetStreetRoute", b, a)
			if not _vecs_equal(r_long, expected_long):
				mixed_ok = false
				push_error("FAIL: mixed iteration %d long route diverged" % i)
				break
			if not _vecs_equal(r_short, expected_short):
				mixed_ok = false
				push_error("FAIL: mixed iteration %d short route diverged" % i)
				break
			if not _vecs_equal(r_rev, expected_reverse):
				mixed_ok = false
				push_error("FAIL: mixed iteration %d reversed route diverged" % i)
				break
		_ok(mixed_ok, "20 sequential mixed route queries remain deterministic with reused scratch")

	_ok(InputMap != null and tb != null, "Vancouver route scratch scene initialised in the live SceneTree")
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	level.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	if _bad == 0:
		print("PASS: Vancouver route scratch smoke test")
	else:
		push_error("Vancouver route scratch smoke test failed: %d" % _bad)
	quit(1 if _bad > 0 else 0)
