extends SceneTree

# Optional headless drive of one complete solo fare on shipped Downtown Vancouver
# for seed 1337 cab 0, using only input controls (orchestrator audit evidence).

const MAIN_SCENE := "res://downtown_vancouver.tscn"
const LOCAL_PLAYER_ID := 1
var route_seed := 1337
var cab_option := 0
const PHYSICS_FPS := 60
const DRIVE_FRAME_CUTOFF := 1500
const DELIVERY_FRAME_CUTOFF := 12000
const APPROACH_LOOKAHEAD := 0.65
const MAX_APPROACH_SPEED := 16.0
const BOARD_RADIUS := 4.0
const STOP_SPEED := 0.4
const CRUISE_MIN_SPEED := 9.0
const CRUISE_MAX_SPEED := 13.0
const WAYPOINT_RADIUS := 4.5
const DESTINATION_STOP_RADIUS := 4.5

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
	var profile := "res://artifacts/harness/drive-delivery-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	_probe.call("ConfigureScene", _scene_root, route_seed, profile)
	get_root().add_child(_scene_root)
	await process_frame
	await physics_frame

	var shell: Node = _scene_root.get_node_or_null("RetroNeonCabShell")
	var mode: Node = _scene_root.get_node_or_null("Modes/TaxiMode")
	var manager: Node = _scene_root.get_node_or_null("GameManager")
	var track: Node = _scene_root.get_node_or_null("TrackBuilder")
	var kart: RigidBody3D = _scene_root.get_node_or_null("Kart")
	if not _expect(shell != null and mode != null and manager != null and track != null and kart != null,
			"solo scene dependencies exist"):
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
	if not _expect(int(mode.call("GetPhaseValue")) == 2 and bool(kart.call("GetControlsEnabled")),
			"solo shift starts with controls unlocked"):
		await _finish()
		return

	kart.call("SetVehicleOption", cab_option)
	print("Drive delivery test, seed %d cab %d" % [route_seed, cab_option])
	var start: Vector3 = kart.global_position
	var target_zone: Area3D = _opening_fare(mode, kart)
	if not _expect(target_zone != null, "opening fare waits ahead on the Burrard launch straight"):
		await _finish()
		return
	var forward: Vector3 = kart.global_transform.basis.z
	forward.y = 0.0
	forward = forward.normalized()
	var to_fare := target_zone.global_position - start
	to_fare.y = 0.0
	_expect(to_fare.dot(forward) > 6.0 and absf(to_fare.dot(Vector3.UP.cross(forward))) < 8.0,
		"opening fare is forward-aligned on Burrard")

	var boarded := await _drive_to_pickup(kart, target_zone)
	_expect(boarded, "throttle/brake input boards the first passenger")
	if not boarded:
		await _finish()
		return

	await process_frame
	_expect(bool(kart.call("HasPassenger")), "boarding hires the current customer")
	var destination: Vector3 = mode.call("GetPlayerDestination", LOCAL_PLAYER_ID)
	if not _expect(destination != Vector3.ZERO, "current customer receives a drop-off destination"):
		await _finish()
		return

	var route_points: PackedVector3Array = _probe.call("BuildRoute", track, kart.global_position, destination)
	print("Route from ", kart.global_position, " via ", route_points)
	if not _expect(route_points.size() > 0, "BuildRoute returns at least one waypoint"):
		await _finish()
		return
	# Ensure the destination is the final stop target.
	var last: Vector3 = route_points[route_points.size() - 1]
	if last.distance_to(destination) > 1.0:
		route_points.append(destination)

	var delivered := await _drive_route(kart, mode, route_points, destination)
	_expect(delivered, "input-driven route delivers the passenger")
	if delivered:
		await process_frame
		_expect(not bool(kart.call("HasPassenger")), "passenger is no longer in the cab after delivery")
		_expect(int(mode.call("GetScore", LOCAL_PLAYER_ID)) > 0, "completed delivery earned cash")
		var hud: Dictionary = shell.call("ObserveHarnessState") if shell.has_method("ObserveHarnessState") else {}
		if not hud.is_empty():
			_expect(not bool(hud.get("has_passenger", true)), "HUD reports no active passenger after delivery")

	await _finish()

func _opening_fare(mode: Node, kart: RigidBody3D) -> Area3D:
	var from: Vector3 = kart.global_position
	var forward: Vector3 = kart.global_transform.basis.z
	forward.y = 0.0
	forward = forward.normalized()
	var right: Vector3 = Vector3.UP.cross(forward).normalized()
	var best: Area3D = null
	var best_forward := INF
	for child in mode.get_children():
		if child is Area3D and child.name.begins_with("PickupZone_") and not child.is_queued_for_deletion():
			var zone := child as Area3D
			var delta: Vector3 = zone.global_position - from
			delta.y = 0.0
			var ahead := delta.dot(forward)
			var lateral := absf(delta.dot(right))
			if ahead > 6.0 and lateral < 8.0 and ahead < best_forward:
				best = zone
				best_forward = ahead
	return best

func _drive_to_pickup(kart: RigidBody3D, zone: Area3D) -> bool:
	var target: Vector3 = zone.global_position
	for _frame in DRIVE_FRAME_CUTOFF:
		if bool(kart.call("HasPassenger")):
			_release_drive_inputs()
			return true
		var position: Vector3 = kart.global_position
		var distance := Vector2(target.x - position.x, target.z - position.z).length()
		var speed := kart.linear_velocity.length()
		if distance > BOARD_RADIUS:
			var desired := minf(MAX_APPROACH_SPEED, distance * APPROACH_LOOKAHEAD)
			_steer_toward(kart, target)
			_set_action("move_forward", speed < desired)
			_set_action("move_backward", speed > desired + 1.0)
		else:
			_set_action("move_left", false)
			_set_action("move_right", false)
			_set_action("move_forward", false)
			_set_action("move_backward", speed > STOP_SPEED)
		await physics_frame
	_expect(false, "first fare did not board within %d fixed physics frames" % DRIVE_FRAME_CUTOFF)
	_release_drive_inputs()
	return false

func _drive_route(kart: RigidBody3D, mode: Node, route: PackedVector3Array, destination: Vector3) -> bool:
	var wp_index := 0
	# Skip waypoints already behind/at the cab so the route starts ahead.
	while wp_index < route.size():
		var wp: Vector3 = route[wp_index]
		var d := Vector2(wp.x - kart.global_position.x, wp.z - kart.global_position.z).length()
		if d > WAYPOINT_RADIUS or wp_index == route.size() - 1:
			break
		wp_index += 1

	var cruise_frames := 0
	var cruise_band_frames := 0
	var min_cruise_speed := INF
	var max_cruise_speed := 0.0
	var last_log_frame := -1000
	for frame in DELIVERY_FRAME_CUTOFF:
		if not bool(kart.call("HasPassenger")):
			_release_drive_inputs()
			_expect(cruise_band_frames > 0, "cruised in the 9-13 m/s band during road navigation")
			_expect(min_cruise_speed <= CRUISE_MAX_SPEED + 0.5 and max_cruise_speed >= CRUISE_MIN_SPEED - 0.5,
				"observed cruise speeds stayed around the 9-13 m/s target (min %.2f max %.2f)" % [min_cruise_speed, max_cruise_speed])
			return true

		# Advance past intermediate waypoints when reached.
		while wp_index < route.size() - 1:
			var wp: Vector3 = route[wp_index]
			var d := Vector2(wp.x - kart.global_position.x, wp.z - kart.global_position.z).length()
			if d <= WAYPOINT_RADIUS:
				wp_index += 1
			else:
				break

		var target: Vector3 = route[wp_index]
		var is_last := wp_index == route.size() - 1
		var to_target := Vector2(target.x - kart.global_position.x, target.z - kart.global_position.z)
		var distance := to_target.length()
		var speed := Vector2(kart.linear_velocity.x, kart.linear_velocity.z).length()

		# Steering uses only move_left/move_right input.
		_steer_toward(kart, target)

		if is_last and distance <= DESTINATION_STOP_RADIUS:
			# Brake for the destination and hold position for settle.
			_set_action("move_forward", false)
			_set_action("move_backward", speed > STOP_SPEED)
			_set_action("move_left", false)
			_set_action("move_right", false)
		else:
			# Navigate orthogonal roads at 9-13 m/s.
			var want_brake := speed > CRUISE_MAX_SPEED
			var want_forward := speed < CRUISE_MIN_SPEED
			# If we're in band, keep light throttle to avoid drifting under.
			if not want_brake and not want_forward:
				want_forward = speed < 11.0
			_set_action("move_forward", want_forward)
			_set_action("move_backward", want_brake)
			cruise_frames += 1
			min_cruise_speed = minf(min_cruise_speed, speed)
			max_cruise_speed = maxf(max_cruise_speed, speed)
			if speed >= CRUISE_MIN_SPEED and speed <= CRUISE_MAX_SPEED:
				cruise_band_frames += 1

		if frame - last_log_frame >= 300:
			last_log_frame = frame
			print("drive frame=%d wp=%d/%d dist=%.2f speed=%.2f pos=%s" % [
				frame, wp_index + 1, route.size(), distance, speed, kart.global_position])

		await physics_frame

	_release_drive_inputs()
	_expect(false, "passenger was not delivered within %d fixed physics frames (wp=%d/%d pos=%s dest=%s)" % [
		DELIVERY_FRAME_CUTOFF, wp_index + 1, route.size(), kart.global_position, destination])
	_expect(cruise_band_frames > 0, "cruised in the 9-13 m/s band during road navigation")
	return false

func _steer_toward(kart: RigidBody3D, target: Vector3) -> void:
	var local := kart.global_transform.affine_inverse() * target
	local.y = 0.0
	# This cab faces +Z. Positive local X is left from the chase camera.
	var angle := atan2(local.x, local.z)
	var steer := angle - kart.angular_velocity.y * 0.14
	_set_action("move_left", steer > 0.045)
	_set_action("move_right", steer < -0.045)

func _set_action(action: String, pressed: bool) -> void:
	if pressed and not Input.is_action_pressed(action):
		Input.action_press(action)
	elif not pressed and Input.is_action_pressed(action):
		Input.action_release(action)

func _release_drive_inputs() -> void:
	_set_action("move_forward", false)
	_set_action("move_backward", false)
	_set_action("move_left", false)
	_set_action("move_right", false)

func _expect(condition: bool, message: String) -> bool:
	if condition:
		print("PASS: %s" % message)
		return true
	_failed = true
	push_error("FAIL: %s" % message)
	return false

func _finish() -> void:
	_release_drive_inputs()
	await _cleanup()
	if not _failed:
		print("Drive delivery test passed.")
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
