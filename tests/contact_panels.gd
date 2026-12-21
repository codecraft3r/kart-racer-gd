extends SceneTree

# Focused fixed-FPS Jolt integration probe for real contact-panel damage and
# repair. A stock kart is launched by physics into a controlled static box,
# first with the box ahead of the nose, then behind the tail, and finally
# against each side at speed. Nothing calls ApplyCabImpact directly: every
# detach must arrive through Kart's BodyEntered handler. Panel state is
# inspected only through public Kart methods
# (GetMissingPanels, GetCabDents, ResetForRun, RestoreCab).
# Run: godot --headless --fixed-fps 60 --path . --script res://tests/contact_panels.gd

const KART_SCENE := "res://kart.tscn"
const PHYSICS_FPS := 60
const SPAWN_Y := 0.23
const IMPACT_SPEED := 16.0
const BOX_DISTANCE := 3.0
const SIDE_IMPACT_SPEED := 24.0
const SIDE_GLANCE_FORWARD := 6.0
const MAX_IMPACT_FRAMES := 120
const SETTLE_FRAMES := 2

# Kart-space travel. The nose (headlights, front bumper) is +Z in this project.
const NOSE_DIR := Vector3(0.0, 0.0, 1.0)
const TAIL_DIR := Vector3(0.0, 0.0, -1.0)

# Mask bits are 1 << partId from CabDamage: 1 front bumper, 2 rear bumper,
# 3 hood, 4 trunk, 5/6 doors, 7 roof sign, 8 windscreen, 9 back glass,
# 10/11 side glass.
const VALID_PANEL_MASK := 0xFFE
const BIT_FRONT_BUMPER := 1 << 1
const BIT_REAR_BUMPER := 1 << 2
const BIT_HOOD := 1 << 3
const BIT_TRUNK := 1 << 4
const BIT_DOOR_NEG_X := 1 << 5
const BIT_DOOR_POS_X := 1 << 6
const BIT_FRONT_GLASS := 1 << 8
const BIT_BACK_GLASS := 1 << 9
const BIT_GLASS_NEG_X := 1 << 10
const BIT_GLASS_POS_X := 1 << 11

# GetCabDents is Vector4(front X, back Y, -X side Z, +X side W).
const DENT_NEG_X := 2
const DENT_POS_X := 3

var _failures: PackedStringArray = []
var _ground: StaticBody3D
var _box: StaticBody3D
var _kart: RigidBody3D
var _probe: Node


func _initialize() -> void:
	Engine.physics_ticks_per_second = PHYSICS_FPS
	Engine.max_physics_steps_per_frame = 1
	call_deferred("_run")


func _run() -> void:
	_configure_profile()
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
	_kart.name = "ContactPanelKart"
	get_root().add_child(_kart)
	await process_frame
	await physics_frame

	if not (_kart.has_method("GetMissingPanels") and _kart.has_method("GetCabDents")
			and _kart.has_method("ResetForRun") and _kart.has_method("RestoreCab")
			and _kart.has_method("SetVehicleOption")):
		_fail("Kart is missing a public panel or repair method.")
		await _finish()
		return

	_kart.call("SetVehicleOption", 0)
	var engine := str(ProjectSettings.get_setting("physics/3d/physics_engine"))
	_check(engine.contains("Jolt"), "3D physics is Jolt (%s)." % engine)
	print("CONTACT_PANELS: fixed %d Hz, kart %s" % [PHYSICS_FPS, _kart.name])

	await _exercise_glance()
	await _exercise_direction("Front box", NOSE_DIR, 0,
		BIT_FRONT_BUMPER | BIT_FRONT_GLASS,
		BIT_REAR_BUMPER | BIT_TRUNK | BIT_BACK_GLASS)
	await _exercise_direction("Rear box", TAIL_DIR, 1,
		BIT_REAR_BUMPER | BIT_BACK_GLASS,
		BIT_FRONT_BUMPER | BIT_HOOD | BIT_FRONT_GLASS)
	await _exercise_side("Right side glance", Vector3.RIGHT, DENT_POS_X,
		BIT_DOOR_POS_X | BIT_GLASS_POS_X,
		BIT_DOOR_NEG_X | BIT_GLASS_NEG_X | BIT_FRONT_BUMPER | BIT_REAR_BUMPER | BIT_HOOD | BIT_TRUNK | BIT_FRONT_GLASS | BIT_BACK_GLASS)
	await _exercise_side("Left side glance", Vector3.LEFT, DENT_NEG_X,
		BIT_DOOR_NEG_X | BIT_GLASS_NEG_X,
		BIT_DOOR_POS_X | BIT_GLASS_POS_X | BIT_FRONT_BUMPER | BIT_REAR_BUMPER | BIT_HOOD | BIT_TRUNK | BIT_FRONT_GLASS | BIT_BACK_GLASS)

	await _finish()


func _exercise_glance() -> void:
	# A shallow contact may dent but must never report a missing panel.
	var spawn := Transform3D(Basis.IDENTITY, Vector3(0.0, SPAWN_Y, 0.0))
	_kart.call("ResetForRun", spawn)
	# Start just clear of the bumper so coasting drag cannot stop the kart short.
	_box.global_position = Vector3(0.0, 0.8, 2.0)
	await _settle()
	_kart.sleeping = false
	_kart.linear_velocity = NOSE_DIR * 5.0
	for _tick in MAX_IMPACT_FRAMES:
		await physics_frame
		if _as_vector4(_kart.call("GetCabDents")).x > 0.0:
			break
	_kart.linear_velocity = Vector3.ZERO
	var mask := int(_kart.call("GetMissingPanels"))
	var dents := _as_vector4(_kart.call("GetCabDents"))
	_check(mask == 0, "Low-speed contact leaves every panel attached (mask=0x%X)." % mask)
	_check(dents.x > 0.0, "Low-speed contact still records a cosmetic front dent (%s)." % dents)
	await _expect_repaired("Low-speed contact", spawn)


func _exercise_direction(label: String, travel: Vector3, dent_axis: int, expected: int, rejected: int) -> void:
	var spawn := Transform3D(Basis.IDENTITY, Vector3(0.0, SPAWN_Y, 0.0))
	_kart.call("ResetForRun", spawn)
	_box.global_position = Vector3(0.0, 0.8, 0.0) + travel * BOX_DISTANCE
	await _settle()
	_check(int(_kart.call("GetMissingPanels")) == 0 and _as_vector4(_kart.call("GetCabDents")) == Vector4.ZERO,
		"%s: starts with every panel attached and no dents." % label)

	var mask := await _ram(travel)
	var dents := _as_vector4(_kart.call("GetCabDents"))
	_check(mask != 0, "%s: physical impact detaches a panel (mask=0x%X at %s)." % [label, mask, _kart.global_position])
	_check((mask & expected) == expected,
		"%s: contact direction detaches the expected panels (mask=0x%X expected=0x%X)." % [label, mask, expected])
	_check((mask & rejected) == 0,
		"%s: opposite-end panels stay attached (mask=0x%X rejected=0x%X)." % [label, mask, rejected])
	_check((mask & ~VALID_PANEL_MASK) == 0, "%s: mask only reports known part bits (mask=0x%X)." % [label, mask])
	_check(_dent_in_range(dents), "%s: dents are finite and normalized (%s)." % [label, dents])
	_check(dents[dent_axis] > 0.0, "%s: dent lands on the contacted end (%s)." % [label, dents])
	var other_axis := 1 - dent_axis
	_check(dents[other_axis] == 0.0 and dents.z == 0.0 and dents.w == 0.0,
		"%s: dents stay localized to the contacted end (%s)." % [label, dents])

	await _expect_repaired(label, spawn)

	# Re-enter the same box after repair: stress and feedback must be fresh.
	var again := await _ram(travel)
	_check((again & expected) == expected, "%s: re-entry after repair detaches again (mask=0x%X)." % [label, again])
	_check((again & rejected) == 0, "%s: re-entry keeps opposite-end panels attached (mask=0x%X)." % [label, again])
	_check((again & ~VALID_PANEL_MASK) == 0, "%s: re-entry mask only reports known part bits (mask=0x%X)." % [label, again])
	await _expect_repaired(label + " re-entry", spawn)


func _exercise_side(label: String, side: Vector3, dent_axis: int, expected: int, rejected: int) -> void:
	# Turn the box so its thin face is a wall beside the cab: local +X becomes
	# the impact normal while the long face still spans the doors.
	var spawn := Transform3D(Basis.IDENTITY, Vector3(0.0, SPAWN_Y, 0.0))
	_kart.call("ResetForRun", spawn)
	_box.global_transform = Transform3D(Basis(Vector3.UP, PI * 0.5),
		Vector3(0.0, 0.8, 0.0) + side * BOX_DISTANCE)
	await _settle()
	_check(int(_kart.call("GetMissingPanels")) == 0 and _as_vector4(_kart.call("GetCabDents")) == Vector4.ZERO,
		"%s: starts with every panel attached and no dents." % label)

	# Drive in obliquely: fast enough to detach the side panels while the
	# forward component makes it a glance down the doors instead of a square hit.
	var mask := await _ram(side, SIDE_IMPACT_SPEED, SIDE_GLANCE_FORWARD)
	var dents := _as_vector4(_kart.call("GetCabDents"))
	_check(mask != 0, "%s: physical impact detaches a side panel (mask=0x%X at %s)." % [label, mask, _kart.global_position])
	_check((mask & expected) == expected,
		"%s: contact side detaches the expected panels (mask=0x%X expected=0x%X)." % [label, mask, expected])
	_check((mask & rejected) == 0,
		"%s: other panels stay attached (mask=0x%X rejected=0x%X)." % [label, mask, rejected])
	_check((mask & ~VALID_PANEL_MASK) == 0, "%s: mask only reports known part bits (mask=0x%X)." % [label, mask])
	_check(_dent_in_range(dents), "%s: dents are finite and normalized (%s)." % [label, dents])
	_check(dents[dent_axis] > 0.0, "%s: dent lands on the contacted side (%s)." % [label, dents])
	_check(_dent_isolated(dents, dent_axis), "%s: dents stay localized to the contacted side (%s)." % [label, dents])

	await _expect_repaired(label, spawn)

	# Re-enter the same box after repair: stress and feedback must be fresh.
	var again := await _ram(side, SIDE_IMPACT_SPEED, SIDE_GLANCE_FORWARD)
	_check((again & expected) == expected, "%s: re-entry after repair detaches again (mask=0x%X)." % [label, again])
	_check((again & rejected) == 0, "%s: re-entry keeps other panels attached (mask=0x%X)." % [label, again])
	_check((again & ~VALID_PANEL_MASK) == 0, "%s: re-entry mask only reports known part bits (mask=0x%X)." % [label, again])
	await _expect_repaired(label + " re-entry", spawn)
	_box.rotation = Vector3.ZERO


func _expect_repaired(label: String, spawn: Transform3D) -> void:
	_kart.call("ResetForRun", spawn)
	_check(_kart.linear_velocity.length() < 0.01, "%s: ResetForRun clears velocity." % label)
	await physics_frame
	_check(int(_kart.call("GetMissingPanels")) == 0, "%s: ResetForRun repairs every missing panel." % label)
	_check(_as_vector4(_kart.call("GetCabDents")) == Vector4.ZERO, "%s: ResetForRun clears dents." % label)
	_check(_kart.global_position.distance_to(spawn.origin) < 0.1, "%s: ResetForRun returns the kart to spawn." % label)
	# A second repair while already repaired must be safe and idempotent.
	_kart.call("RestoreCab")
	await physics_frame
	_check(int(_kart.call("GetMissingPanels")) == 0, "%s: repairing twice is safe." % label)
	_check(_as_vector4(_kart.call("GetCabDents")) == Vector4.ZERO, "%s: second repair keeps dents clear." % label)
	for _frame in 2:
		await physics_frame
	_check(int(_kart.call("GetMissingPanels")) == 0, "%s: repaired panels stay attached." % label)


func _ram(travel: Vector3, speed: float = IMPACT_SPEED, forward_drift: float = 0.0) -> int:
	_kart.sleeping = false
	_kart.linear_velocity = travel * speed + NOSE_DIR * forward_drift
	_kart.angular_velocity = Vector3.ZERO
	var mask := 0
	for _tick in MAX_IMPACT_FRAMES:
		await physics_frame
		mask = int(_kart.call("GetMissingPanels"))
		if mask != 0:
			break
	_kart.linear_velocity = Vector3.ZERO
	_kart.angular_velocity = Vector3.ZERO
	return mask


func _settle() -> void:
	for _frame in SETTLE_FRAMES:
		await physics_frame


func _build_collision_world() -> void:
	# The kart ignores a body literally named Ground, so the floor never counts
	# as a crash while the controlled box does.
	_ground = StaticBody3D.new()
	_ground.name = "Ground"
	var ground_shape := CollisionShape3D.new()
	var ground_box := BoxShape3D.new()
	ground_box.size = Vector3(120.0, 0.5, 120.0)
	ground_shape.shape = ground_box
	_ground.add_child(ground_shape)
	get_root().add_child(_ground)
	_ground.position = Vector3(0.0, -0.25, 0.0)

	_box = StaticBody3D.new()
	_box.name = "ContactBox"
	var box_shape := CollisionShape3D.new()
	var box := BoxShape3D.new()
	box.size = Vector3(8.0, 1.6, 0.5)
	box_shape.shape = box
	_box.add_child(box_shape)
	get_root().add_child(_box)
	# Park it away from the spawn until a direction run places it.
	_box.global_position = Vector3(0.0, 0.8, 100.0)


func _configure_profile() -> void:
	var probe_script := load("res://tests/harness/HarnessProbe.cs") as Script
	if probe_script == null:
		_fail("Unable to load HarnessProbe.cs for profile isolation.")
		return
	_probe = probe_script.new() as Node
	var profile := "res://artifacts/harness/contact-panels-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	_probe.call("ConfigureScene", null, -1, profile)
	_check(DirAccess.dir_exists_absolute(ProjectSettings.globalize_path(profile)),
		"harness profile is isolated at %s." % profile)


func _as_vector4(value: Variant) -> Vector4:
	if typeof(value) == TYPE_VECTOR4:
		return value as Vector4
	return Vector4.ZERO


func _dent_isolated(dents: Vector4, axis: int) -> bool:
	for index in 4:
		if index != axis and dents[index] != 0.0:
			return false
	return true


func _dent_in_range(dents: Vector4) -> bool:
	for value in [dents.x, dents.y, dents.z, dents.w]:
		if not is_finite(value) or value < 0.0 or value > 1.0:
			return false
	return true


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
		_kart.queue_free()
	if _box != null and is_instance_valid(_box):
		_box.queue_free()
	if _ground != null and is_instance_valid(_ground):
		_ground.queue_free()

	# Same release path as launch_fare.gd: drop audio resources, drain, collect.
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	var audio_manager := get_root().get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()

	if _failures.is_empty():
		print("PASS: contact panel probe passed.")
		quit(0)
	else:
		print("FAIL: %d contact panel checks failed." % _failures.size())
		quit(1)
