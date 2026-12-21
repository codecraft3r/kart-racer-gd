extends SceneTree

# Headless real repair-bay proof: body-only panel damage is charged once, then a second idle visit charges nothing.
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
	kart.global_transform = Transform3D(Basis.IDENTITY, spot + Vector3.UP * 0.5)
	kart.reset_physics_interpolation()
	kart.sleeping = false

func _is_clean(kart: RigidBody3D) -> bool:
	var dents: Vector4 = kart.call("GetCabDents")
	return int(kart.call("GetMissingPanels")) == 0 and dents == Vector4.ZERO

func _run() -> void:
	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/panel-service-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	probe.call("ConfigureScene", scene, 1337, profile)
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await process_frame

	var shell := scene.get_node("RetroNeonCabShell")
	var mode := scene.get_node("Modes/TaxiMode")
	var manager := scene.get_node("GameManager")
	var kart := scene.get_node("Kart") as RigidBody3D
	var track := scene.get_node("TrackBuilder")
	manager.set("SoloAiCount", 0)
	mode.set("CountdownSeconds", 0.0)
	mode.set("WinningCashTarget", 100000)
	seed(1337)
	shell.call("StartRun")
	await physics_frame
	await physics_frame

	var money_before_award := int(manager.call("GetPlayerMoney", 1))
	manager.call("AwardPayout", 1, 1000)
	await process_frame
	_check(int(manager.call("GetPlayerMoney", 1)) >= money_before_award + 1000, "awarded enough money for repair")
	_check(int(manager.call("GetPlayerHealth", 1)) == 100, "cab starts at full health")

	# Body-only panel damage: hard front impact dents/pops panels without changing GM health.
	var nose := kart.global_transform * Vector3(0.0, 0.25, 1.4)
	kart.call("ApplyCabImpact", nose, 33.0)
	await process_frame
	_check(int(kart.call("GetMissingPanels")) != 0, "impact created a missing panel")
	_check(kart.call("GetCabDents") != Vector4.ZERO, "impact created cab dent (body-only damage present)")
	_check(int(manager.call("GetPlayerHealth", 1)) == 100, "body-only impact keeps full HP")

	var shop = track.call("GetNearestRepairShop", kart.global_position)
	_check(shop != null, "real repair shop exists")
	if shop == null:
		await _cleanup(scene, probe)
		return

	var money_before := int(manager.call("GetPlayerMoney", 1))
	_place(kart, shop.global_position)
	var charged := false
	for _i in 240:
		await physics_frame
		_place(kart, shop.global_position) # keep stopped cab inside the real bay
		if not _is_clean(kart):
			continue
		if int(manager.call("GetPlayerMoney", 1)) < money_before:
			charged = true
			break
	_check(charged, "repair bay charged and restored the cab")
	_check(_is_clean(kart), "after charge there is no missing panel and no dent")
	var money_after := int(manager.call("GetPlayerMoney", 1))
	var charge := money_before - money_after
	_check(charge == int(shop.get("BaseServiceFee")), "body-only service charges the base fee once (charged %d)" % charge)
	_check(int(manager.call("GetPlayerHealth", 1)) == 100, "repair keeps full HP")

	# Negative check: second idle visit in the same repaired state must not charge again.
	_place(kart, track.call("GetDepotPosition"))
	for _i in 10:
		await physics_frame
	_place(kart, shop.global_position)
	for _i in 205:
		await physics_frame
		_place(kart, shop.global_position)
	await process_frame
	_check(int(manager.call("GetPlayerMoney", 1)) == money_after, "second idle visit charges nothing")
	_check(_is_clean(kart), "cab remains clean after second idle visit")
	_check(int(manager.call("GetPlayerHealth", 1)) == 100, "HP remains full after second idle visit")

	shell.call("ExitToMainMenu")
	await process_frame
	await _cleanup(scene, probe)

func _cleanup(scene: Node, probe: Node) -> void:
	var am := root.get_node_or_null("AudioManager")
	if is_instance_valid(probe):
		probe.call("ReleaseAudioManagerResources")
	if am != null:
		am.queue_free()
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	if is_instance_valid(probe):
		probe.call("CollectManagedResources")
		probe.free()
	quit(1 if failed else 0)
