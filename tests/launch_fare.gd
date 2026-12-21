extends SceneTree

# Optional headless drive of the real first fare on the east coastal launch
# straight, using only move_forward/move_backward input.
# Run: godot --headless --fixed-fps 60 --path . --script res://tests/launch_fare.gd

const MAIN_SCENE := "res://default_3d.tscn"
const LOCAL_PLAYER_ID := 1
var route_seed := 1337
var cab_option := 0
const PHYSICS_FPS := 60
const DRIVE_FRAME_CUTOFF := 1500
const APPROACH_LOOKAHEAD := 0.65
const MAX_APPROACH_SPEED := 16.0
const BOARD_RADIUS := 4.0
const STOP_SPEED := 0.4

var _scene_root: Node
var _probe: Node
var _failed := false

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--coast-seed="):
			route_seed = int(arg.get_slice("=", 1))
		elif arg.begins_with("--coach="):
			cab_option = clampi(int(arg.get_slice("=", 1)), 0, 5)
	Engine.physics_ticks_per_second = PHYSICS_FPS
	Engine.max_physics_steps_per_frame = 1
	call_deferred("_run")

func _run() -> void:
	var packed_scene := load(MAIN_SCENE) as PackedScene
	if packed_scene == null:
		_expect(false, "Unable to load %s" % MAIN_SCENE)
		await _finish()
		return

	_scene_root = packed_scene.instantiate()
	_probe = preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/launch-fare-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	_probe.call("ConfigureScene", _scene_root, route_seed, profile)
	get_root().add_child(_scene_root)
	await process_frame
	await physics_frame

	var shell: Node = _scene_root.get_node_or_null("RetroNeonCabShell")
	var mode: Node = _scene_root.get_node_or_null("Modes/TaxiMode")
	var manager: Node = _scene_root.get_node_or_null("GameManager")
	var kart: RigidBody3D = _scene_root.get_node_or_null("Kart")
	if not _expect(shell != null and mode != null and manager != null and kart != null, "solo scene dependencies exist"):
		await _finish()
		return

	# Rivals are the only nondeterministic bodies that could block the boarding ring.
	manager.set("SoloAiCount", 0)
	mode.set("WinningCashTarget", 100000)
	# Skip the countdown so the drive begins on a known fixed tick.
	mode.set("CountdownSeconds", 0.0)
	seed(route_seed)
	shell.call("StartRun")
	await physics_frame
	if not _expect(int(mode.call("GetPhaseValue")) == 2 and bool(kart.call("GetControlsEnabled")), "solo shift starts with controls unlocked"):
		await _finish()
		return

	kart.call("SetVehicleOption", cab_option)
	print("Opening input test, seed %d cab %d" % [route_seed, cab_option])
	var start: Vector3 = kart.global_position
	var target_zone: Area3D = _opening_fare(mode, start)
	if not _expect(target_zone != null, "opening fare waits ahead on the east coastal launch straight"):
		await _finish()
		return
	_expect(absf(target_zone.global_position.x - start.x) < 0.5 and target_zone.global_position.z > start.z + 7.0,
		"opening fare is straight ahead on the east avenue")

	var card := shell.find_child("RideTag", true, false) as Control
	var radar := shell.find_child("StreetRadar", true, false) as Control
	var receipt := shell.find_child("PassengerSpeechPanel", true, false) as Control
	_expect(card != null and not card.visible, "destination card stays out of the pickup view")
	var pickups_before := int(mode.call("GetActivePickupCount"))
	var boarded := await _drive_and_board(kart, target_zone)
	_expect(boarded, "throttle/brake input boards the first passenger")
	if boarded:
		await process_frame
		_expect(bool(kart.call("HasPassenger")), "boarding hires the current customer")
		var rider := kart.get_node_or_null("VisualContainer/PassengerInCab") as Node3D
		_expect(rider != null and rider.position.x < 0.0, "customer sits on the passenger side")
		if cab_option == 0 and rider != null:
			var head := rider.transform * Vector3(0, 1.4, 0)
			_expect(head.y > 1.06 and head.y < 1.3, "open cab passenger is visible beside the driver")
		_expect(mode.call("GetPlayerDestination", LOCAL_PLAYER_ID) != Vector3.ZERO, "current customer receives a drop-off destination")
		var hud: Dictionary = shell.call("ObserveHarnessState")
		_expect(bool(hud.get("has_passenger", false)), "HUD reports the current taxi customer")
		_expect(str(hud.get("passenger_state", "")) == "hired", "HUD customer state is hired")
		var status_pill := shell.find_child("StatusPill", true, false)
		var status: Label = status_pill.get_child(0) as Label if status_pill != null else null
		var hired_hud := false
		for _frame in 10:
			if status != null and (status.text.contains("PANIC") or status.text.contains("VIP") or status.text.contains("THRILL")):
				hired_hud = true
				break
			await process_frame
		_expect(hired_hud, "HUD status shows the hired customer")
		_expect(card != null and card.is_visible_in_tree(), "boarding reveals the destination card")
		_expect(radar != null and receipt != null and not radar.get_global_rect().intersects(receipt.get_global_rect()),
			"passenger dialogue and receipts clear the street map")
		_expect(int(mode.call("GetActivePickupCount")) == pickups_before, "boarding refills the fare pool")

	await _finish()

func _opening_fare(mode: Node, from: Vector3) -> Area3D:
	var best: Area3D = null
	var best_z := INF
	for child in mode.get_children():
		if child is Area3D and child.name.begins_with("PickupZone_") and not child.is_queued_for_deletion():
			var zone := child as Area3D
			var point := zone.global_position
			if absf(point.x - from.x) < 0.5 and point.z > from.z + 1.0 and point.z < best_z:
				best = zone
				best_z = point.z
	return best

func _drive_and_board(kart: RigidBody3D, zone: Area3D) -> bool:
	var target: Vector3 = zone.global_position
	for _frame in DRIVE_FRAME_CUTOFF:
		if bool(kart.call("HasPassenger")):
			return true
		var position: Vector3 = kart.global_position
		var distance := Vector2(target.x - position.x, target.z - position.z).length()
		var speed := kart.linear_velocity.length()
		if distance > BOARD_RADIUS:
			var desired := minf(MAX_APPROACH_SPEED, distance * APPROACH_LOOKAHEAD)
			_set_action("move_forward", speed < desired)
			_set_action("move_backward", speed > desired + 1.0)
		else:
			_set_action("move_forward", false)
			_set_action("move_backward", speed > STOP_SPEED)
		await physics_frame
	_expect(false, "first fare did not board within %d fixed physics frames" % DRIVE_FRAME_CUTOFF)
	return false

func _set_action(action: String, pressed: bool) -> void:
	if pressed and not Input.is_action_pressed(action):
		Input.action_press(action)
	elif not pressed and Input.is_action_pressed(action):
		Input.action_release(action)

func _expect(condition: bool, message: String) -> bool:
	if condition:
		print("PASS: %s" % message)
		return true
	_failed = true
	push_error("FAIL: %s" % message)
	return false

func _finish() -> void:
	_set_action("move_forward", false)
	_set_action("move_backward", false)
	await _cleanup()
	if not _failed:
		print("Launch fare drive smoke test passed.")
	quit(1 if _failed else 0)

func _cleanup() -> void:
	if _scene_root == null or not is_instance_valid(_scene_root):
		return
	var shell := _scene_root.get_node_or_null("RetroNeonCabShell") as Node
	if shell != null and shell.has_method("ExitToMainMenu"):
		shell.call("ExitToMainMenu")
	var director := get_root().find_child("EndlessRoadDirector", true, false) as Node
	if director != null and director.has_method("Deactivate"):
		director.call("Deactivate")
	var mode := get_root().get_node_or_null("EndlessRoadMode") as Node
	if mode != null and mode.has_method("ResetRun"):
		mode.call("ResetRun")
	if is_instance_valid(_probe): _probe.call("ReleaseAudioManagerResources")
	var audio_manager := get_root().get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	var scene_to_free := _scene_root
	_scene_root = null
	scene_to_free.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()
