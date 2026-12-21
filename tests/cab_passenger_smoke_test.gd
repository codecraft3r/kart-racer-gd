extends SceneTree

# Use --fixed-fps 60 -- ... --cab-captures to also save the chase view at each stop.
var failed := false
var golden := "--golden" in OS.get_cmdline_user_args()
var captures := "--cab-captures" in OS.get_cmdline_user_args()
const OUTPUT := "res://artifacts/harness/cab-shift/"

func _initialize() -> void:
	if captures:
		DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUTPUT))
		DisplayServer.window_set_position(Vector2i(-32000, -32000))
	call_deferred("_run")

func _check(ok: bool, message: String) -> void:
	if ok:
		print("PASS: ", message)
	else:
		failed = true
		push_error("FAIL: " + message)

func _capture(stage: String) -> void:
	if captures:
		await RenderingServer.frame_post_draw
		_check(root.get_texture().get_image().save_png(OUTPUT + stage + ".png") == OK, "captured " + stage)

func _place(kart: RigidBody3D, spot: Vector3) -> void:
	kart.linear_velocity = Vector3.ZERO
	kart.angular_velocity = Vector3.ZERO
	kart.global_transform = Transform3D(Basis.IDENTITY, spot + Vector3.UP * 0.44)
	kart.reset_physics_interpolation()
	kart.sleeping = false

func _run() -> void:
	var route_seed := 1337
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--cab-seed="):
			route_seed = arg.get_slice("=", 1).to_int()
	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := OUTPUT + "profile-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	probe.call("ConfigureScene", scene, route_seed, profile)
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await process_frame
	var shell := scene.get_node("RetroNeonCabShell")
	var mode := scene.get_node("Modes/TaxiMode")
	var manager := scene.get_node("GameManager")
	var kart := scene.get_node("Kart") as RigidBody3D
	var stats := shell.find_child("VehicleSubtitleLabel", true, false) as Label
	_check(stats != null and stats.text.contains("METER HUSTLE"), "starter cab displays its fare perk")
	await _capture("garage")
	shell.find_child("NextCarButton", true, false).pressed.emit()
	await process_frame
	await process_frame
	_check(kart.get("VehicleOption") == 5 and stats != null and stats.text.contains("OLD-SCHOOL GRIT"),
		"garage skips locks and previews Crown perk")
	await _capture("crown")
	shell.find_child("PreviousCarButton", true, false).pressed.emit()
	manager.set("SoloAiCount", 0)
	mode.set("CountdownSeconds", 0.0)
	mode.set("WinningCashTarget", 100000)
	seed(route_seed)
	shell.call("StartRun")
	await physics_frame
	var zone := mode.find_child("PickupZone_*", false, false) as Area3D
	_check(zone != null, "a pickup is available")
	var gear_clear := true
	for gear in mode.get_children():
		if not (gear.name.begins_with("BumperCrate_") or gear.name.begins_with("WeaponPickup_")):
			continue
		for stop in mode.find_children("PickupZone_*", "Area3D", false, false):
			if gear.global_position.distance_to(stop.global_position) < 12:
				gear_clear = false
	_check(gear_clear, "weapons and bumper crates clear all boarding zones")
	var regular_only := true
	for stop in mode.find_children("PickupZone_*", "Area3D", false, false):
		regular_only = regular_only and not bool(stop.get("IsGolden"))
	_check(regular_only, "first shift has no golden bonus")
	var old_nonce := 0
	if golden:
		mode.call("AddCashScore", 1, 100000)
		await process_frame
		seed(route_seed)
		shell.call("AdvanceOrRestartRun")
		await process_frame
		await physics_frame
		zone = null
		for stop in mode.find_children("PickupZone_*", "Area3D", false, false):
			if bool(stop.get("IsGolden")) and not stop.is_queued_for_deletion():
				zone = stop
				break
		_check(zone != null and int(mode.call("GetShiftNumber")) == 2, "seeded second shift has a golden fare")
		old_nonce = int(_records(profile).get("CosmeticRollNonce", 0))
	if zone:
		await _visit(scene, shell, mode, kart, zone)
	shell.call("ExitToMainMenu")
	if golden:
		var data := _records(profile)
		_check(int(data.get("GoldenFaresDelivered", 0)) == 1, "exactly one golden delivery banked")
		_check(int(data.get("CosmeticRollNonce", 0)) == old_nonce + 1, "exactly one drop despite abort and flush")
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	quit(1 if failed else 0)

func _records(profile: String) -> Dictionary:
	var path := profile.path_join("pain_taxi_records.json")
	if not FileAccess.file_exists(path):
		return {}
	return JSON.parse_string(FileAccess.get_file_as_string(path))

func _visit(scene: Node, shell: Node, mode: Node, kart: RigidBody3D, zone: Area3D) -> void:
	var spot := zone.global_position
	var waiting := zone.find_child("WaitingPassenger0", true, false) as Node3D
	var origin := waiting.global_position
	var status := shell.find_child("StatusPill", true, false).get_child(0) as Label
	var prompt := shell.find_child("DrivingPrompt", true, false) as Label
	var bar := shell.find_child("PanicBar", true, false) as ProgressBar
	var fare := int([50, 150, 300][int(zone.get("Distance"))]) * int(zone.get("GroupSize"))
	if int(zone.get("Archetype")) == 1:
		fare = roundi(fare * 1.5)
	if golden:
		fare *= 2
		var tag := zone.find_child("FareHologramLabel", true, false) as Label3D
		_check(tag != null and tag.text.contains("GOLDEN FARE"), "golden fare has a double cash marker")
	zone.set("LoadTime", 1.5)
	_place(kart, spot + Vector3.FORWARD * 10)
	await create_timer(0.5).timeout
	_check(status.text.contains("$%d BASE" % fare), "HUD quotes the selected group's base fare")
	await _capture("hail")
	_place(kart, spot)
	await create_timer(0.75).timeout
	_check(waiting.global_position.distance_to(origin) > 0.25, "passenger approaches the door")
	_check(prompt.visible and prompt.text.contains("WAIT") and bar.visible and absf(bar.value - float(kart.get("BoardingProgress")) * 100) < 6 and bar.value > 0, "boarding shows a timed hold")
	await _capture("board")
	_place(kart, spot + Vector3.FORWARD * 10)
	await create_timer(0.7).timeout
	_check(waiting.is_visible_in_tree() and waiting.global_position.distance_to(origin) < 0.1, "aborted boarding returns the passenger to the curb")
	_check(is_zero_approx(kart.get("BoardingProgress")) and not kart.call("HasPassenger"), "aborted pickup resets the timer")
	_place(kart, spot)
	await create_timer(1.9).timeout
	_check(kart.call("HasPassenger"), "the same fare can reboard")
	if not kart.call("HasPassenger"):
		return
	await _capture("ride")
	var cabin := kart.get_node_or_null("VisualContainer/PassengerInCab") as Node3D
	_check(cabin != null, "the rider is in the cabin before drop-off")
	var destination: Vector3 = mode.call("GetPlayerDestination", 1)
	var clear := true
	for other in mode.find_children("PickupZone_*", "Area3D", false, false):
		if not other.is_queued_for_deletion() and other.global_position.distance_to(destination) < 11.0:
			clear = false
	_check(clear, "drop-off ring clears every live pickup ring")
	_place(kart, destination)
	await create_timer(0.24).timeout
	_check(status.text.contains("SETTLING") and bar.visible and absf(bar.value - float(mode.call("GetDropoffSettleProgress", 1)) * 100) < 10 and bar.value > 0, "drop-off shows a timed hold")
	await _capture("settle")
	var released := false
	for tick in 150:
		if not is_instance_valid(cabin):
			break
		if cabin.get_parent() == scene and cabin.is_visible_in_tree():
			released = true
			break
		await physics_frame
	_check(released, "passenger steps out on delivery")
	var rider := cabin
	if is_instance_valid(rider):
		var side := kart.global_basis.x
		var start := (rider.global_position - kart.global_position).dot(side)
		await create_timer(0.3).timeout
		var finish := (rider.global_position - kart.global_position).dot(side)
		_check(start * finish > 0 and absf(finish) > absf(start), "exit leads away from the door without crossing through the cab")
		await _capture("exit")
		var receipt := shell.find_child("PassengerSpeechPanel", true, false).get_child(0) as Label
		_check(receipt.text.contains("BASE $%d" % fare), "delivery receipt honors the quote")
		if golden:
			var reward := shell.find_child("FloatingCashLabel", true, false) as Label
			_check(reward.visible and reward.text.contains("GOLDEN FARE") and reward.text.count("\n") == 1, "golden receipt reveals bonus")
		await create_timer(2.0).timeout
		_check(not kart.call("HasPassenger") and is_zero_approx(kart.get("BoardingProgress")), "parked cab stays vacant after delivery")
		_check(not is_instance_valid(rider), "exiting passenger is released")
