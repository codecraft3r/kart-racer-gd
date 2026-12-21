extends SceneTree

# Regression: passenger seat placement/release across all six cabs.
# Real cases: switch cab during a ride, and ResetForRun while hired.
# Asserts: never duplicates, clears correctly. No sound.

var failed := false

func _initialize() -> void:
	call_deferred("_run")

func _check(ok: bool, message: String) -> void:
	if ok:
		print("PASS: ", message)
	else:
		failed = true
		push_error("FAIL: " + message)

func _place(kart: RigidBody3D, spot: Vector3) -> void:
	kart.linear_velocity = Vector3.ZERO
	kart.angular_velocity = Vector3.ZERO
	kart.global_transform = Transform3D(Basis.IDENTITY, spot + Vector3.UP * 0.44)
	kart.reset_physics_interpolation()
	kart.sleeping = false

func _live_nodes(nodes: Array) -> Array:
	var live: Array = []
	for n in nodes:
		if is_instance_valid(n) and not n.is_queued_for_deletion():
			live.append(n)
	return live

func _cabin_passengers(kart: Node) -> Array:
	var visual := kart.get_node_or_null("VisualContainer")
	if visual == null:
		return []
	return _live_nodes(visual.find_children("PassengerInCab", "", true, false))

func _count_named(root_node: Node, node_name: String) -> int:
	return _live_nodes(root_node.find_children(node_name, "", true, false)).size()

func _await_boarded(kart: RigidBody3D, zone: Area3D, spot: Vector3) -> bool:
	zone.set("LoadTime", 0.2)
	_place(kart, spot)
	for _i in 120:
		await physics_frame
		if bool(kart.call("HasPassenger")):
			return true
		# keep the kart settled on the zone so boarding can complete
		if kart.global_position.distance_to(spot + Vector3.UP * 0.44) > 1.5:
			_place(kart, spot)
	return bool(kart.call("HasPassenger"))

func _run() -> void:
	var route_seed := 1337
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--cab-seed="):
			route_seed = arg.get_slice("=", 1).to_int()

	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/seated-passenger-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	probe.call("ConfigureScene", scene, route_seed, profile)
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await process_frame

	var shell := scene.get_node("RetroNeonCabShell")
	var mode := scene.get_node("Modes/TaxiMode")
	var manager := scene.get_node("GameManager")
	var kart := scene.get_node("Kart") as RigidBody3D

	manager.set("SoloAiCount", 0)
	mode.set("CountdownSeconds", 0.0)
	mode.set("WinningCashTarget", 100000)
	seed(route_seed)
	shell.call("StartRun")
	await physics_frame
	await physics_frame

	var zone := mode.find_child("PickupZone_*", false, false) as Area3D
	_check(zone != null, "a pickup is available for the seat regression")
	if zone == null:
		await _cleanup(scene, probe)
		quit(1)
		return

	var spot := zone.global_position
	var boarded := await _await_boarded(kart, zone, spot)
	_check(boarded, "passenger boards so cab-switch/reset cases start from a hired ride")
	if not boarded:
		await _cleanup(scene, probe)
		quit(1)
		return

	var option_count := int(kart.call("GetVehicleOptionCount"))
	_check(option_count == 6, "regression covers all six cabs")
	for i in option_count:
		kart.call("SetVehicleOption", i)
		await process_frame
		var in_cab := _cabin_passengers(kart)
		_check(bool(kart.call("HasPassenger")), "cab %d keeps the active fare during a ride switch" % i)
		_check(in_cab.size() == 1, "cab %d shows exactly one seated passenger while hired" % i)
		if in_cab.size() == 1:
			var rider := in_cab[0] as Node3D
			_check(rider != null and is_instance_valid(rider) and rider.is_inside_tree(), "cab %d seated passenger stays valid" % i)
			_check(rider.get_parent() == kart.get_node("VisualContainer"), "cab %d seated passenger is attached to the active cab visual" % i)

	_check(_count_named(kart, "PassengerInCab") == 1, "no duplicate cabin passenger nodes after switching through all cabs")

	# Real case: ResetForRun while hired (e.g. respawn/continue/reset flow).
	var reset_spot := Vector3(0, 0.65, 0)
	kart.call("ResetForRun", Transform3D(Basis.IDENTITY, reset_spot))
	await process_frame
	await physics_frame

	_check(not bool(kart.call("HasPassenger")), "ResetForRun while hired clears the active passenger")
	_check(is_zero_approx(float(kart.get("BoardingProgress"))), "ResetForRun while hired clears boarding progress")
	_check(_cabin_passengers(kart).is_empty(), "ResetForRun while hired removes the seated cabin passenger")
	_check(_count_named(kart, "PassengerInCab") == 0, "no duplicate/stale cabin passenger remains on the kart after ResetForRun")

	# Switching cabs after a hired-reset must not resurrect or duplicate a passenger.
	for i in option_count:
		kart.call("SetVehicleOption", i)
		await process_frame
		_check(not bool(kart.call("HasPassenger")), "cab %d stays empty after hired ResetForRun" % i)
		_check(_cabin_passengers(kart).is_empty(), "cab %d has no ghost passenger after hired ResetForRun" % i)
	_check(_count_named(kart, "PassengerInCab") == 0, "no passenger duplicates after post-reset cab switches")

	# Host/join can reuse this very scene after a solo shift.
	manager.call("SyncPlayerState", 1, 400, 400, 29)
	_check(manager.call("GetPlayerHealth", 1) == 29, "solo kart has state before switching modes")
	manager.call("PrepareNetworkSession")
	_check(manager.call("GetRegisteredPlayerCount") == 0, "solo kart leaves the peer registry")
	_check(manager.call("GetPlayerHealth", 1) == 100 and manager.call("GetPlayerMoney", 1) == 0,
			"network host starts with stock health and wallet")
	await _cleanup(scene, probe)
	quit(1 if failed else 0)

func _cleanup(scene: Node, probe: Node) -> void:
	probe.call("ReleaseAudioManagerResources")
	var audio := root.get_node_or_null("AudioManager")
	if audio != null:
		audio.queue_free()
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
