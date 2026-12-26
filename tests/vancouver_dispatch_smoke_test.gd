extends SceneTree

# Use the real boarding, payment, UI and shift transitions. Placement skips transit.
var bad := 0
var level: Node
var shell: Node
var gm: Node
var mode: Node
var cab: RigidBody3D

func _initialize() -> void:
	call_deferred("_run")

func check(ok: bool, label: String) -> void:
	if ok:
		print("PASS: " + label)
	else:
		bad += 1
		push_error("FAIL: " + label)

func find_ride(beat: String) -> Area3D:
	for child in mode.get_children():
		if child is Area3D and not child.is_queued_for_deletion() and String(child.name).begins_with("PickupZone_") and child.get("OfferBeat") == beat:
			return child
	return null

func place(spot: Vector3) -> void:
	cab.linear_velocity = Vector3.ZERO
	cab.angular_velocity = Vector3.ZERO
	cab.global_transform = Transform3D(Basis.IDENTITY, spot + Vector3.UP * 0.44)
	cab.reset_physics_interpolation()
	cab.sleeping = false

func capture(label: String) -> void:
	if DisplayServer.get_name() == "headless" or not OS.get_cmdline_user_args().has("--capture-dispatch"):
		return
	for i in 5:
		await process_frame
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("res://artifacts/harness/nextfare/" + label + ".png")

func trip(beat: String, price: int, length: float) -> void:
	var zone := find_ride(beat)
	check(zone != null, "hail present " + beat)
	if zone == null:
		return
	var dest: Vector3 = zone.get("PlannedDestination")
	check(int(zone.get("OfferCash")) == price, "pre-boarding quote " + beat)
	check(absf(float(zone.get("RouteMetres")) - length) < 5.0, "actual street length " + beat)
	var where := zone.global_position
	for i in 120:
		if cab.call("HasPassenger"):
			break
		place(where)
		await physics_frame
	check(cab.call("HasPassenger"), "boarded " + beat)
	if not cab.call("HasPassenger"):
		return
	check(dest.distance_to(mode.get("ActiveDestination")) < 0.5, "destination honored " + beat)
	if beat == "coffee":
		check(mode.get("RequestTurn") != Vector3.ZERO, "coffee turn marked")
		await capture("coffee")
	if beat == "photo":
		check(mode.get("ActiveRequest") == "SLIDE", "photographer requests a slide")
		check(find_ride("drums") == null, "alternate route released")
	if beat in ["case", "press"]:
		check(mode.find_child("MinaAtArena",true,false) != null, "Mina returns at the arena")
	if beat == "drums":
		check(find_ride("photo") == null, "alternate route released")
	if beat != "coffee":
		check(cab.get("HasMeterHustleActive"), "prior drop grants hustle")
	var before := int(gm.call("GetPlayerMoney", 1))
	for i in 100:
		if not cab.call("HasPassenger"):
			break
		place(dest)
		await physics_frame
	check(not cab.call("HasPassenger"), "settled " + beat)
	var expected := price if beat == "coffee" else {160: 184, 270: 310, 230: 264, 340: 391}[price] as int
	# Skipping the turn must miss coffee and slide. Dead-centre stops and untouched gear pay.
	if beat in ["case", "drums", "press"]:
		expected += 40
	check(int(gm.call("GetPlayerMoney", 1)) - before == expected, "exact fare and service pay " + beat)
	await process_frame

func _run() -> void:
	level = preload("res://downtown_vancouver.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", level, 1337, "res://artifacts/harness/nextfare/test-%d" % Time.get_ticks_usec())
	shell = level.get_node("RetroNeonCabShell")
	mode = level.get_node("Modes/TaxiMode")
	gm = level.get_node("GameManager")
	cab = level.get_node("Kart")
	gm.set("SoloAiCount", 2)
	mode.set("CountdownSeconds", 0.0)
	root.add_child(level)
	current_scene = level
	await process_frame
	await physics_frame
	for route in ["drums", "photo"]:
		seed(1337)
		shell.call("StartRun")
		await physics_frame
		check(mode.get("DispatchEnabled"), "solo Vancouver story active")
		check(int(mode.get("CurrentCashQuota")) == 750, "first shift quota $750")
		check(float(gm.call("HustleSecondsLeft", 1)) == 0, "no free hustle at launch")
		await capture("start")
		await trip("coffee", 220, 587)
		check(find_ride("drums") != null and find_ride("photo") != null, "both hails at Harbour")
		var seconds := float(gm.call("HustleSecondsLeft", 1))
		paused = true
		for i in 10:
			await process_frame
		check(seconds > 14 and is_equal_approx(float(gm.call("HustleSecondsLeft", 1)), seconds), "pause preserves active time")
		paused = false
		await capture("fork")
		if route == "drums":
			await trip("drums", 160, 161)
			await trip("case", 340, 892)
		else:
			await trip("photo", 270, 538)
			await trip("press", 230, 335)
		check(int(mode.call("GetPhaseValue")) == 4, "arena reaches pit")
		check(int(mode.get("RequestsTaken")) == 3 and int(mode.get("RequestsMade")) == (2 if route == "drums" else 1), "request count " + route)
		var receipt := shell.find_child("FinalReceipt", true, false) as Label
		check(receipt != null and receipt.is_visible_in_tree() and receipt.text.contains("+$40"), "pit shows closing service receipt")
		var statement := shell.find_child("ResultsDivider", true, false) as Label
		check(statement != null and statement.is_visible_in_tree() and statement.text.contains("COURTESY") and statement.text.contains("RIDER ABOARD"), "Courtesy statement visible")
		var occupied := float(mode.get("CourtesyOccupiedSeconds"))
		check(occupied > 0 and occupied <= float(mode.get("CourtesyShiftSeconds")), "passenger clock within shift")
		await capture("pit-" + route)
		var bank := int(gm.call("GetPlayerMoney", 1))
		check(gm.call("ReserveNextFare", 1) and not gm.call("ReserveNextFare", 1), "one reservation")
		check(int(gm.call("GetPlayerMoney", 1)) == bank - 250 and int(mode.call("GetScore", 1)) == bank, "bank independent from quota")
		shell.call("AdvanceOrRestartRun")
		await physics_frame
		check(float(mode.get("CourtesyOccupiedSeconds")) == 0, "new shift resets passenger clock")
		check(find_ride("booked") != null and not gm.call("HasReservation", 1), "reserved job delivered exactly once")
		check(float(gm.call("HustleSecondsLeft", 1)) == 0, "hustle cleared for next shift")
		shell.call("ExitToMainMenu")
		await process_frame
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	level.queue_free()
	# Flush queued nodes first. Finalizing their managed playback wrappers can
	# enqueue native audio releases, so give the mixer its drain window after GC.
	await process_frame
	probe.call("CollectManagedResources")
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	await process_frame
	print("Dispatch test failures ", bad)
	quit(1 if bad else 0)
