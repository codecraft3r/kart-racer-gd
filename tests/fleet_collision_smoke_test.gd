extends SceneTree

# Physical fleet collision smoke test.
# Each cab is driven into a static wall by real physics (an initial linear
# velocity only) and the damage is read back through GetMissingPanels. Nothing
# here calls ApplyCabImpact directly: the impact must arrive through Kart's
# BodyEntered handler. Every run then resets through ResetForRun, the same path a
# real run uses.

const KART_SCENE := "res://kart.tscn"
const VEHICLE_OPTION_COUNT := 6
const DRIVE_SPEED := 25.0
const WALL_DISTANCE := 9.0
const SPAWN_Y := 0.23
const MAX_DRIVE_FRAMES := 240  # 4 s at 60 Hz; the wall is ~7.4 m away at 25 m/s.
const YAW_90 := PI * 0.5

# Mask bits: 1 << partId (1 front bumper, 2 rear bumper, 3 hood, 4 trunk,
# 5 -X door, 6 +X door, 7 roof sign, 8 front glass, 9 back glass,
# 10 -X glass, 11 +X glass).
const BIT_FRONT_BUMPER := 1 << 1
const BIT_REAR_BUMPER := 1 << 2
const BIT_TRUNK := 1 << 4
const BIT_DOOR_NEG_X := 1 << 5
const BIT_DOOR_POS_X := 1 << 6
const BIT_BACK_GLASS := 1 << 9
const BIT_GLASS_NEG_X := 1 << 10
const BIT_GLASS_POS_X := 1 << 11

var _failures: PackedStringArray = []
var _ground: StaticBody3D
var _wall: StaticBody3D
var _kart: RigidBody3D
var _impact_count := 0


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	var packed := load(KART_SCENE) as PackedScene
	if packed == null:
		_fail("Unable to load %s." % KART_SCENE)
		await _finish()
		return

	_build_collision_world()
	_kart = packed.instantiate() as RigidBody3D
	if _kart == null:
		_fail("%s did not instantiate as RigidBody3D." % KART_SCENE)
		await _finish()
		return
	_kart.name = "CollisionTestKart"
	get_root().add_child(_kart)
	await process_frame
	await physics_frame

	if not (_kart.has_method("GetMissingPanels") and _kart.has_method("ResetForRun") \
			and _kart.has_method("SetVehicleOption")):
		_fail("Kart is missing GetMissingPanels, ResetForRun or SetVehicleOption.")
		await _finish()
		return

	# Every cab gets a straight-on physical wall hit.
	for option_index in range(VEHICLE_OPTION_COUNT):
		await _exercise_cab(option_index, 0.0)

	# Rotated runs: wall contacts are converted to cab-local space, so the same
	# localized bumper damage must appear when the cab drives along +X.
	await _exercise_cab(0, YAW_90)
	await _exercise_cab(5, YAW_90)
	# Right-hand contact at two different closing speeds, then reverse.
	await _panel_hit("Shallow scrape", Vector3.RIGHT, 5.5, 0, 3)
	await _panel_hit("Broken latch", Vector3.RIGHT, 14.5, BIT_GLASS_POS_X, 3, BIT_DOOR_POS_X)
	await _panel_hit("Broadside", Vector3.RIGHT, 29.0, BIT_DOOR_POS_X | BIT_GLASS_POS_X, 3)
	await _panel_hit("Reversing", Vector3.FORWARD, 27.0, BIT_REAR_BUMPER, 1)

	await _finish()


func _panel_hit(label: String, direction: Vector3, speed: float, expected: int, dent: int, loose: int = 0) -> void:
	var spawn := Transform3D(Basis.IDENTITY, Vector3(0, SPAWN_Y, 0))
	var side := direction == Vector3.RIGHT
	var angle := YAW_90 if side else 0.0
	# A short run-up keeps lateral grip from stopping a slow scrape before contact.
	var distance := 1.17 if side else 2.2
	_wall.global_transform = Transform3D(Basis(Vector3.UP, angle), Vector3.UP * 2 + direction * distance)
	_kart.call("SetVehicleOption", 0)
	_kart.call("ResetForRun", spawn)
	await physics_frame
	_kart.linear_velocity = direction * speed
	var dents := Vector4.ZERO
	for tick in 30:
		await physics_frame
		dents = _as_vector4(_kart.call("GetCabDents"))
		if dents != Vector4.ZERO:
			break
	var mask := int(_kart.call("GetMissingPanels"))
	_check(int(_kart.call("GetLooseDoors")) == loose and (mask & loose) == 0,
		"%s leaves the expected doors swinging and attached." % label)
	_check(dents[dent] > 0, "%s dents the contacted panel, measured %s." % [label, dents])
	if expected == 0:
		_check(mask == 0, "%s leaves every panel attached." % label)
	else:
		_check((mask & expected) == expected, "%s detaches the expected panels, mask=0x%X." % [label, mask])
	var safe := (BIT_FRONT_BUMPER | BIT_DOOR_NEG_X) | (BIT_REAR_BUMPER if side else BIT_DOOR_POS_X)
	_check((mask & safe) == 0, "%s leaves the opposite panels attached." % label)
	if dents != Vector4.ZERO:
		_impact_count += 1
	await _reset_and_check(label, spawn)


func _exercise_cab(option_index: int, yaw: float) -> void:
	var spawn := Transform3D(Basis(Vector3.UP, yaw), Vector3(0.0, SPAWN_Y, 0.0))
	var forward := spawn.basis.z
	# Face the wall square to the cab so the hit always lands on the front.
	_wall.global_transform = Transform3D(Basis(Vector3.UP, yaw), Vector3(0.0, 2.0, 0.0) + forward * WALL_DISTANCE)

	_kart.call("SetVehicleOption", option_index)
	_kart.call("ResetForRun", spawn)
	# One tick settles the cab on the ground and commits the moved wall.
	await physics_frame

	var label := "Cab %d yaw %d" % [option_index, int(round(rad_to_deg(yaw)))]
	_kart.linear_velocity = forward * DRIVE_SPEED
	_kart.angular_velocity = Vector3.ZERO

	var frames := 0
	var peak_speed := 0.0
	var mask := 0
	while frames < MAX_DRIVE_FRAMES:
		await physics_frame
		frames += 1
		peak_speed = maxf(peak_speed, _kart.linear_velocity.length())
		mask = int(_kart.call("GetMissingPanels"))
		if mask != 0:
			break

	if mask == 0:
		_fail("%s: no cab damage from the physical wall hit within %d frames (peak %.1f m/s, position %s)." %
			[label, MAX_DRIVE_FRAMES, peak_speed, _kart.global_position])
	else:
		_impact_count += 1
		_check((mask & BIT_FRONT_BUMPER) != 0, "%s: front bumper released by the wall hit (mask=0x%X)." % [label, mask])
		_check((mask & BIT_REAR_BUMPER) == 0, "%s: rear bumper stays attached." % label)
		_check((mask & BIT_TRUNK) == 0, "%s: trunk stays attached." % label)
		_check((mask & BIT_DOOR_NEG_X) == 0, "%s: -X door stays attached." % label)
		_check((mask & BIT_DOOR_POS_X) == 0, "%s: +X door stays attached." % label)
		_check((mask & BIT_BACK_GLASS) == 0, "%s: back glass stays attached." % label)
		_check((mask & BIT_GLASS_NEG_X) == 0, "%s: -X side glass stays attached." % label)
		_check((mask & BIT_GLASS_POS_X) == 0, "%s: +X side glass stays attached." % label)
		var dents := _as_vector4(_kart.call("GetCabDents"))
		_check(dents.x > 0.0, "%s: front dent recorded." % label)
		_check(dents.y == 0.0 and dents.z == 0.0 and dents.w == 0.0, "%s: dents stay localized to the front." % label)

	await _reset_and_check(label, spawn)


func _reset_and_check(label: String, spawn: Transform3D) -> void:
	_kart.call("ResetForRun", spawn)
	_check(int(_kart.call("GetLooseDoors")) == 0, "%s: ResetForRun relatches both doors." % label)
	_check(int(_kart.call("GetMissingPanels")) == 0, "%s: ResetForRun clears the missing-panel mask." % label)
	_check(_as_vector4(_kart.call("GetCabDents")) == Vector4.ZERO, "%s: ResetForRun clears cab dents." % label)
	_check(_kart.global_position.is_equal_approx(spawn.origin), "%s: ResetForRun returns the cab to the spawn." % label)
	_check(_kart.linear_velocity.length() < 0.01, "%s: ResetForRun clears the velocity." % label)
	# physics_frame fires before the step, so two ticks guarantee a solved frame.
	await physics_frame
	await physics_frame
	_check(_kart.global_position.distance_to(spawn.origin) < 0.1, "%s: cab stays at the spawn after reset." % label)


func _build_collision_world() -> void:
	# The kart ignores a body literally named Ground, so the floor never counts
	# as a crash while the wall does.
	_ground = StaticBody3D.new()
	_ground.name = "Ground"
	var ground_shape := CollisionShape3D.new()
	var ground_box := BoxShape3D.new()
	ground_box.size = Vector3(120.0, 0.5, 120.0)
	ground_shape.shape = ground_box
	_ground.add_child(ground_shape)
	_ground.position = Vector3(0.0, -0.25, 0.0)
	get_root().add_child(_ground)

	_wall = StaticBody3D.new()
	_wall.name = "TestWall"
	var wall_shape := CollisionShape3D.new()
	var wall_box := BoxShape3D.new()
	wall_box.size = Vector3(8.0, 4.0, 0.5)
	wall_shape.shape = wall_box
	_wall.add_child(wall_shape)
	get_root().add_child(_wall)
	_wall.global_position = Vector3(0.0, 2.0, WALL_DISTANCE)


func _as_vector4(value: Variant) -> Vector4:
	if typeof(value) == TYPE_VECTOR4:
		return value as Vector4
	return Vector4.ZERO


func _check(condition: bool, message: String) -> void:
	if condition:
		print("PASS: %s" % message)
	else:
		_fail(message)


func _fail(message: String) -> void:
	_failures.append(message)
	push_error("FAIL: %s" % message)


func _finish() -> void:
	if _kart != null and is_instance_valid(_kart):
		_kart.free()
	if _wall != null and is_instance_valid(_wall):
		_wall.free()
	if _ground != null and is_instance_valid(_ground):
		_ground.free()

	# Audio cleanup via existing harness. Release the singleton's resources, then
	# free the autoload node if present so the drain can observe final shutdown.
	var probe_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var probe := probe_script.new() as Node if probe_script != null else null
	if probe != null:
		probe.call("ReleaseAudioManagerResources")

	var audio := get_root().get_node_or_null("AudioManager") as Node
	if audio != null:
		audio.queue_free()

	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)

	if probe != null:
		probe.call("CollectManagedResources")
		probe.free()

	if _failures.is_empty():
		print("PASS: fleet collision smoke test passed (%d cabs, %d physical impacts)." % [VEHICLE_OPTION_COUNT, _impact_count])
		quit(0)
	else:
		print("FAIL: %d fleet collision checks failed." % _failures.size())
		quit(1)
