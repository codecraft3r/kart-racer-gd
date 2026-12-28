extends SceneTree

const KART_SCENE := "res://kart.tscn"
const VEHICLE_OPTION_COUNT := 6

# Local impact points (task spec): +Z forward 1.4 nose, -1.4 tail, +/-0.72 sides, y 0.25.
const NOSE_LOCAL := Vector3(0.0, 0.25, 1.4)
const TAIL_LOCAL := Vector3(0.0, 0.25, -1.4)
const RIGHT_SIDE_LOCAL := Vector3(0.72, 0.25, 0.0)
const LEFT_SIDE_LOCAL := Vector3(-0.72, 0.25, 0.0)

# Mask bits: 1<<partId where 1 front bumper 2 rear 3 hood 4 trunk 5 -X door 6 +X door
# 7 roof sign 8 front glass 9 back glass 10 -X glass 11 +X glass.
const BIT_FRONT_BUMPER := 1 << 1
const BIT_REAR := 1 << 2
const BIT_HOOD := 1 << 3
const BIT_TRUNK := 1 << 4
const BIT_DOOR_NEG_X := 1 << 5
const BIT_DOOR_POS_X := 1 << 6
const BIT_ROOF_SIGN := 1 << 7
const BIT_FRONT_GLASS := 1 << 8
const BIT_BACK_GLASS := 1 << 9
const BIT_GLASS_NEG_X := 1 << 10
const BIT_GLASS_POS_X := 1 << 11

const HARD_SPEED := 33.0
const STRONG_REAR_SPEED := 33.0
const LOW_SPEED := 4.0

var _failures: PackedStringArray = []


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	var packed := load(KART_SCENE) as PackedScene
	if packed == null:
		_fail("Unable to load %s." % KART_SCENE)
		await _finish()
		return

	var kart_a := _spawn_kart(packed, "KartA")
	var kart_b := _spawn_kart(packed, "KartB")
	if kart_a == null or kart_b == null:
		_fail("Could not instantiate two kart instances for isolation checks.")
		await _finish([kart_a, kart_b])
		return

	await process_frame
	await physics_frame

	_check(bool(kart_a.has_method("SetVehicleOption")), "Kart exposes SetVehicleOption")
	_check(bool(kart_a.has_method("ApplyCabImpact")), "Kart exposes ApplyCabImpact")
	_check(bool(kart_a.has_method("RestoreCab")), "Kart exposes RestoreCab")
	_check(bool(kart_a.has_method("GetMissingPanels")), "Kart exposes GetMissingPanels")
	_check(bool(kart_a.has_method("GetCabDents")), "Kart exposes GetCabDents")
	if not _failures.is_empty():
		# API missing means the forthcoming feature is not present; report clearly.
		await _finish([kart_a, kart_b])
		return

	# Instance isolation baseline: damage kart A only, kart B must stay clean.
	kart_a.call("SetVehicleOption", 0)
	kart_b.call("SetVehicleOption", 0)
	kart_a.call("RestoreCab")
	kart_b.call("RestoreCab")
	await process_frame

	_check(int(kart_a.call("GetMissingPanels")) == 0, "Kart A starts clean")
	_check(int(kart_b.call("GetMissingPanels")) == 0, "Kart B starts clean")
	_check(_is_vector4(kart_a.call("GetCabDents")), "GetCabDents returns a Vector4")

	# All six options must accept selection and damage/reset through the public API.
	for option_index in range(VEHICLE_OPTION_COUNT):
		_exercise_option(kart_a, option_index)
		await process_frame

	_apply_local_impact(kart_a, LEFT_SIDE_LOCAL, 14.0)
	var body := kart_a.get_node("VisualContainer/VehicleOptionVisual") as MeshInstance3D
	var first: Vector2 = body.material_override.get_shader_parameter("door_swing")
	for tick in 5:
		await process_frame
	var later: Vector2 = body.material_override.get_shader_parameter("door_swing")
	_check(later.x > 0.0 and later.x <= 1.18 and later.y == 0.0, "Only the damaged door opens within its hinge limits")
	if is_equal_approx(first.x, .36):
		_check(later.x == first.x, "Reduced Motion holds the loose door still")
	else:
		_check(later.x != first.x, "Loose door swings on its hinge")
	_check(kart_b.call("GetLooseDoors") == 0, "Hinge state belongs to one car")

	# Focused scenario checks on a known option.
	kart_a.call("SetVehicleOption", 0)
	_check(kart_a.call("GetLooseDoors") == 0, "Changing vehicles resets hinge state")
	kart_a.call("RestoreCab")
	await process_frame
	_check(int(kart_a.call("GetMissingPanels")) == 0, "Option 0 reset before scenario checks")

	# Low-speed impact should not remove panels.
	var clean_dents := _as_vector4(kart_a.call("GetCabDents"))
	_apply_local_impact(kart_a, NOSE_LOCAL, LOW_SPEED)
	await process_frame
	var low_mask := int(kart_a.call("GetMissingPanels"))
	_check((low_mask & BIT_FRONT_BUMPER) == 0, "Low-speed front hit does not remove front bumper")
	_check((low_mask & BIT_HOOD) == 0, "Low-speed front hit does not remove hood")
	_check((low_mask & BIT_FRONT_GLASS) == 0, "Low-speed front hit does not remove front glass")
	# Dents may record light contact, but must remain a valid Vector4.
	_check(_is_vector4(kart_a.call("GetCabDents")), "Low-speed hit keeps dents as Vector4")

	# Hard front hit removes bumper and hood.
	kart_a.call("RestoreCab")
	_apply_local_impact(kart_a, NOSE_LOCAL, HARD_SPEED)
	await process_frame
	var front_mask := int(kart_a.call("GetMissingPanels"))
	_check((front_mask & BIT_FRONT_BUMPER) != 0, "Hard 33 m/s front hit removes front bumper")
	_check((front_mask & BIT_HOOD) != 0, "Hard 33 m/s front hit removes hood")
	var front_dents := _as_vector4(kart_a.call("GetCabDents"))
	_check(front_dents != clean_dents, "Hard front hit changes cab dents")

	# Repeated hits are safe and idempotent for the damaged panels.
	_apply_local_impact(kart_a, NOSE_LOCAL, HARD_SPEED)
	await process_frame
	var repeat_mask := int(kart_a.call("GetMissingPanels"))
	_check((repeat_mask & BIT_FRONT_BUMPER) != 0, "Repeated front hit keeps bumper missing")
	_check((repeat_mask & BIT_HOOD) != 0, "Repeated front hit keeps hood missing")
	_check(_is_vector4(kart_a.call("GetCabDents")), "Repeated front hit keeps dents valid")

	# Reset clears damage.
	kart_a.call("RestoreCab")
	await process_frame
	_check(int(kart_a.call("GetMissingPanels")) == 0, "RestoreCab clears missing panel mask")
	_check(_as_vector4(kart_a.call("GetCabDents")) == clean_dents, "RestoreCab restores cab dents")

	# Right side hit removes door.
	_apply_local_impact(kart_a, RIGHT_SIDE_LOCAL, HARD_SPEED)
	await process_frame
	var side_mask := int(kart_a.call("GetMissingPanels"))
	_check((side_mask & BIT_DOOR_POS_X) != 0, "Right side hit removes +X door")

	# Strong rear hit removes trunk.
	kart_a.call("RestoreCab")
	_apply_local_impact(kart_a, TAIL_LOCAL, STRONG_REAR_SPEED)
	await process_frame
	var rear_mask := int(kart_a.call("GetMissingPanels"))
	_check((rear_mask & BIT_TRUNK) != 0, "Strong rear hit removes trunk")

	# Rotated world contact: world-space point computed from rotated transform.
	kart_a.call("RestoreCab")
	kart_a.global_position = Vector3(8.0, 0.0, -6.0)
	kart_a.global_rotation = Vector3(0.0, PI * 0.5, 0.0)
	await process_frame
	var rotated_nose_world := kart_a.global_transform * NOSE_LOCAL
	kart_a.call("ApplyCabImpact", rotated_nose_world, HARD_SPEED)
	await process_frame
	var rotated_mask := int(kart_a.call("GetMissingPanels"))
	_check((rotated_mask & BIT_FRONT_BUMPER) != 0, "Rotated world front hit removes bumper")
	_check((rotated_mask & BIT_HOOD) != 0, "Rotated world front hit removes hood")

	# Instance isolation: kart B must remain unaffected by all kart A damage.
	var b_mask := int(kart_b.call("GetMissingPanels"))
	var b_dents := _as_vector4(kart_b.call("GetCabDents"))
	_check(b_mask == 0, "Second kart missing-panel mask remains clean")
	_check(b_dents == clean_dents, "Second kart dents remain clean")

	await _finish([kart_a, kart_b])


func _exercise_option(kart: Node3D, option_index: int) -> void:
	kart.call("SetVehicleOption", option_index)
	kart.call("RestoreCab")
	var mask := int(kart.call("GetMissingPanels"))
	_check(mask == 0, "Option %d restores to clean mask" % option_index)
	var dents := _as_vector4(kart.call("GetCabDents"))
	_check(_is_vector4(dents), "Option %d reports dents as Vector4" % option_index)

	# Two 13 m/s hits accumulate 60 stress, opening just one latch.
	var body := kart.get_node("VisualContainer/VehicleOptionVisual") as MeshInstance3D
	var finish := body.material_override as ShaderMaterial
	var mount: Vector2 = body.mesh.get_meta("door_mount")
	_check(mount.x > .6 and mount.y > .4 and finish.get_shader_parameter("door_mount") == mount,
		"Option %d uses its own front door seam" % option_index)
	_apply_local_impact(kart, RIGHT_SIDE_LOCAL, 13.0)
	_check(kart.call("GetLooseDoors") == 0, "A first moderate hit leaves the latch closed")
	_apply_local_impact(kart, RIGHT_SIDE_LOCAL, 13.0)
	var swing: Vector2 = finish.get_shader_parameter("door_swing")
	_check(kart.call("GetLooseDoors") == BIT_DOOR_POS_X and swing.x == 0.0 and swing.y > 0.0,
		"Option %d opens only the hit door at half stress" % option_index)
	_check((int(kart.call("GetMissingPanels")) & BIT_DOOR_POS_X) == 0, "Loose door remains attached")
	_apply_local_impact(kart, LEFT_SIDE_LOCAL, 14.0)
	_check(kart.call("GetLooseDoors") == (BIT_DOOR_POS_X | BIT_DOOR_NEG_X), "Door hinges fail independently")
	_apply_local_impact(kart, RIGHT_SIDE_LOCAL, 14.0)
	_check(kart.call("GetLooseDoors") == BIT_DOOR_NEG_X and (int(kart.call("GetMissingPanels")) & BIT_DOOR_POS_X) != 0,
		"The second threshold tears off only the overloaded door")
	var fragment := body.mesh.get_meta("part_6") as Mesh
	var detached := false
	for piece: MeshInstance3D in kart.get_node("CabDebris").get_children():
		if piece.visible and piece.mesh == fragment:
			var relative := body.global_transform.affine_inverse() * piece.global_transform
			detached = relative.basis.z.x < -.05 and piece.material_override.get_shader_parameter("door_swing") == Vector2.ZERO
	_check(detached, "Released door inherits the open pose exactly once")
	kart.call("RestoreCab")
	_check(kart.call("GetLooseDoors") == 0 and finish.get_shader_parameter("door_swing") == Vector2.ZERO,
		"Repair relatches both doors and resets the hinge pose")

	# Hard front impact at the spec nose point.
	_apply_local_impact(kart, NOSE_LOCAL, HARD_SPEED)
	var damaged_mask := int(kart.call("GetMissingPanels"))
	_check((damaged_mask & BIT_FRONT_BUMPER) != 0, "Option %d hard front hit removes bumper" % option_index)
	_check((damaged_mask & BIT_HOOD) != 0, "Option %d hard front hit removes hood" % option_index)

	# Repeated hit on the same option stays stable.
	_apply_local_impact(kart, NOSE_LOCAL, HARD_SPEED)
	var repeated_mask := int(kart.call("GetMissingPanels"))
	_check((repeated_mask & BIT_FRONT_BUMPER) != 0, "Option %d repeated hit keeps bumper missing" % option_index)
	_check((repeated_mask & BIT_HOOD) != 0, "Option %d repeated hit keeps hood missing" % option_index)

	# Reset after option damage.
	kart.call("RestoreCab")
	var reset_mask := int(kart.call("GetMissingPanels"))
	_check(reset_mask == 0, "Option %d RestoreCab clears mask" % option_index)


func _spawn_kart(packed: PackedScene, label: String) -> RigidBody3D:
	var kart := packed.instantiate() as RigidBody3D
	if kart == null:
		_fail("%s did not instantiate as RigidBody3D." % label)
		return null
	kart.name = label
	kart.freeze = true
	kart.freeze_mode = RigidBody3D.FREEZE_MODE_STATIC
	get_root().add_child(kart)
	return kart


func _apply_local_impact(kart: Node3D, local_point: Vector3, speed: float) -> void:
	var world_point: Vector3 = kart.global_transform * local_point
	kart.call("ApplyCabImpact", world_point, speed)


func _is_vector4(value: Variant) -> bool:
	return typeof(value) == TYPE_VECTOR4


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


func _finish(karts: Array = []) -> void:
	for kart in karts:
		if kart != null and is_instance_valid(kart):
			kart.free()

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
		print("PASS: fleet damage smoke test passed (%d options)." % VEHICLE_OPTION_COUNT)
		quit(0)
	else:
		print("FAIL: %d fleet damage checks failed." % _failures.size())
		quit(1)
