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
	if DisplayServer.get_name() == "headless" or not OS.get_cmdline_user_args().has("--capture-afterhours"):
		return
	for i in 5:
		await process_frame
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("res://artifacts/harness/afterhours/" + label + ".png")

func board(beat: String) -> void:
	var zone := find_ride(beat)
	check(zone != null, "opening " + beat)
	if zone == null: return
	var spot := zone.global_position
	for i in 120:
		if cab.call("HasPassenger"): break
		place(spot)
		await physics_frame
	check(cab.call("HasPassenger"), "boarded " + beat)

func settle() -> void:
	var dest: Vector3 = mode.get("ActiveDestination")
	for i in 100:
		if not cab.call("HasPassenger"): break
		place(dest)
		await physics_frame
	check(not cab.call("HasPassenger"), "paid delivery")
	await process_frame

func pit() -> void:
	mode.call("AddCashScore", 1, mode.get("CurrentCashQuota"))
	await process_frame
	check(int(mode.call("GetPhaseValue")) == 4, "reached Pit Stop")

func advance() -> void:
	shell.call("AdvanceOrRestartRun")
	await physics_frame

func fresh() -> void:
	shell.call("ExitToMainMenu")
	await process_frame
	seed(1337)
	shell.call("StartRun")
	await physics_frame

func race_gate(express: bool) -> void:
	await fresh()
	await pit()
	await advance()
	check(find_ride("gold") != null, "midnight gold option")
	await pit()
	await advance()
	check(mode.get("RainShift") and find_ride("regular").has_node("RainAwning"), "shelter in rain")
	await board("gold")
	var gate: Vector3 = mode.get("RainGate")
	var dir: Vector3 = mode.get("RainDirection")
	check(gate != Vector3.ZERO and dir.length() > .9 and mode.get("RainBonus") == 0, "express is unearned on boarding")
	var side := dir.cross(Vector3.UP).normalized()
	var road := gate - dir*24 + Vector3.UP*.16
	if not express: road -= side*5
	cab.global_transform = Transform3D(Basis(Vector3.UP,atan2(dir.x,dir.z)),road)
	cab.linear_velocity=dir*17
	cab.angular_velocity=Vector3.ZERO
	cab.reset_physics_interpolation()
	Input.action_press("move_forward")
	for t in 95:
		await physics_frame
		if express and t==12: await capture("rain")
		if (cab.global_position-gate).dot(dir)>4: break
	Input.action_release("move_forward")
	var expected := 65 if express else 0
	check(int(mode.get("RainBonus"))==expected, "gate award %d" % expected)
	print("RAIN ", gate, " ", mode.get("RainHint"), " difference ",cab.global_position-gate)
	await settle()
	var receipt: String = mode.get("DispatchReceipt")
	check(receipt.contains("+$65 EXPRESS")==express, "one express line or safe bypass")
	check(int(mode.get("RainBonus")) == 0 and mode.get("RainGate")==Vector3.ZERO, "cleared rain state")
	print("RAIN RECEIPT ",receipt)

func _run() -> void:
	level = preload("res://downtown_vancouver.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", level, 1337, "res://artifacts/harness/afterhours/test-%d" % Time.get_ticks_usec())
	shell = level.get_node("RetroNeonCabShell")
	mode = level.get_node("Modes/TaxiMode")
	gm = level.get_node("GameManager")
	cab = level.get_node("Kart")
	gm.set("SoloAiCount", 0)
	mode.set("CountdownSeconds", 0.0)
	root.add_child(level)
	current_scene = level
	await process_frame
	await physics_frame
	for outcome in ["success","panic","late"]:
		var success: bool = outcome=="success"
		await fresh()
		gm.call("AwardPayout",1,1500)
		await pit()
		check(not gm.call("TryAcceptRush",1),"first install required")
		shell.call("BuyPitSkillSlot",0)
		var button := shell.find_child("PitRush",true,false) as Button
		check(button.is_visible_in_tree() and not button.disabled, "rush offered after one install")
		await capture("rush-offer")
		button.emit_signal("pressed")
		check(gm.call("HasRush",1) and not gm.call("TryAcceptRush",1) and not gm.call("ReserveNextFare",1), "no duplicate or competing job")
		shell.call("BuyPitSkillSlot",1)
		check(gm.call("GetPassiveSkillCount",1)==2 and not gm.call("CanInstallPassive",1), "exactly two installs")
		await advance()
		check(not gm.call("HasRush",1) and mode.get("RushPending") and mode.get("CurrentCashQuota")==1150, "rush consumed once with stakes")
		await board("rush")
		var clock: int=mode.get("RushSecondsLeft")
		paused=true
		for i in 8: await process_frame
		paused=false
		check(clock==mode.get("RushSecondsLeft"), "pause freezes contract")
		await capture("rush-drive")
		if outcome=="late":
			for i in 2140: await physics_frame
			check(mode.get("RequestState")=="MISSED", "timeout forfeits fast service")
		elif not success:
			cab.call("SetPanic",55.0)
			for i in 3: await physics_frame
		await settle()
		check(int(mode.get("CurrentCashQuota"))==(1000 if success else 1150),"rush result affects quota")
		check(not mode.get("RushPending") and mode.get("DispatchReceipt").contains("RUSH MET" if success else "RUSH MISSED"),"contract resolved and receipt printed")
	await race_gate(true)
	await race_gate(false)
	await fresh()
	gm.call("ApplyVehicleDamage",1,75)
	check(gm.call("GetPlayerHealth",1)<40, "damaged cab")
	var target: Vector3 = Vector3(-749,0,-511)
	var points=level.get_node("TrackBuilder").get("IntersectionPositions")
	if points!=null and points.size()>0:
		for p in points:
			if p.distance_to(target)<50:
				target=p
				break
	for i in 380:
		place(target)
		await physics_frame
		if mode.get("ReliefAvailable"): break
	var relief := find_ride("relief")
	check(relief!=null, "broke driver gets a local recovery fare")
	if relief:
		check(relief.get("OfferCash")==120 and relief.get("RouteMetres")<=230 and relief.global_position.distance_to(target)<182,"reachable short service job")
		await board("relief")
		await settle()
		check(gm.call("GetPlayerMoney",1)>=120,"repair funded")
	shell.call("ExitToMainMenu")
	await process_frame
	var road=root.get_node("EndlessRoadMode")
	road.set("CountdownSeconds",0.0)
	check(shell.call("TryStartSharedRoad","PAIN TAXI ROAD PTX-1337 seed 1337 cab NEON CAB stock 800m 333pts split 750m 31.27s"),"shared road")
	await process_frame
	check(shell.get("TargetSplitMeters")==750, "shared split wins over points")
	await capture("shared")
	shell.call("ExitToMainMenu")
	await process_frame
	shell.call("StartEndlessRoadWithSeed",540)
	await process_frame
	check(shell.get("TargetSplitMeters")!=750, "new seed clears previous target")
	shell.call("ExitToMainMenu")
	await process_frame
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	level.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	print("After hours failures ", bad)
	quit(1 if bad else 0)
