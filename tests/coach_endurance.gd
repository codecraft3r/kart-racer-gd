extends SceneTree

# Optional headless endurance scenario for the cab fleet.
#
# Every cycle visits all vehicle options, detaches all 11 cab damage groups,
# repairs the cab, then drives and resets it. The first cycle is warmup: its
# node and effect counts become the baseline. Each later cycle must return to
# that baseline after a short cooldown, proving the fleet does not leak nodes
# or keep stale damage between runs.
#
# Run:
#   godot --headless --path . --script res://tests/coach_endurance.gd
#   godot --headless --path . --script res://tests/coach_endurance.gd -- --iterations=10
#
# --iterations is the number of full fleet cycles (default 3; the first is warmup).

const KART_SCENE := "res://kart.tscn"
const DEFAULT_CYCLES := 3
const DEFAULT_VEHICLE_OPTION_COUNT := 6
const DRIVE_SPEED := 8.0
const DRIVE_FRAMES := 10
const COOLDOWN_FRAMES := 12
const SPAWN_Y := 0.23
const HARD_SPEED := 33.0

const NOSE_LOCAL := Vector3(0.0, 0.25, 1.4)
const TAIL_LOCAL := Vector3(0.0, 0.25, -1.4)
const RIGHT_SIDE_LOCAL := Vector3(0.72, 0.25, 0.0)
const LEFT_SIDE_LOCAL := Vector3(-0.72, 0.25, 0.0)
const ROOF_LOCAL := Vector3(0.0, 1.05, 0.2)

# Mask bits: 1 << partId where 1 front bumper 2 rear 3 hood 4 trunk 5 -X door
# 6 +X door 7 roof sign 8 front glass 9 back glass 10 -X glass 11 +X glass.
const ALL_DAMAGE_GROUPS_MASK := 0xFFE

var _failures: PackedStringArray = []
var _kart: RigidBody3D
var _ground: StaticBody3D
var _probe: Node
var _profile_directory := ""
var _spawn := Transform3D(Basis.IDENTITY, Vector3(0.0, SPAWN_Y, 0.0))
var _cycles := DEFAULT_CYCLES
var _option_count := DEFAULT_VEHICLE_OPTION_COUNT


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	_cycles = _parse_iterations()
	print("COACH_ENDURANCE: cycles=%d (first cycle is warmup)" % _cycles)

	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/coach-endurance-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()])
	var make_error := DirAccess.make_dir_recursive_absolute(_profile_directory)
	_check(make_error == OK, "could create isolated profile directory: %s" % make_error)

	var probe_script: Script = load("res://tests/harness/HarnessProbe.cs")
	_check(probe_script != null, "could load HarnessProbe.cs")
	if probe_script != null:
		_probe = probe_script.new() as Node
		if _probe != null:
			root.add_child(_probe)
			_probe.call("ConfigureScene", null, -1, _profile_directory)
			_check(bool(_probe.call("CheckGroundBlending")), "flat seams and slope changes preserve unit ground normals")

	var packed := load(KART_SCENE) as PackedScene
	_check(packed != null, "could load %s" % KART_SCENE)
	if packed == null:
		await _finish()
		return

	_build_collision_world()
	_kart = packed.instantiate() as RigidBody3D
	_check(_kart != null, "%s instantiates as RigidBody3D" % KART_SCENE)
	if _kart == null:
		await _finish()
		return
	_kart.name = "EnduranceKart"
	_kart.freeze = true
	_kart.freeze_mode = RigidBody3D.FREEZE_MODE_STATIC
	root.add_child(_kart)
	await process_frame
	await physics_frame

	var api_ok := true
	for required in ["SetVehicleOption", "ApplyCabImpact", "RestoreCab",
			"GetMissingPanels", "GetCabDents", "ResetForRun", "SetControlsEnabled"]:
		if not _kart.has_method(required):
			api_ok = false
			_fail("Kart does not expose %s." % required)
	if not api_ok:
		await _finish()
		return

	if _kart.has_method("GetVehicleOptionCount"):
		_option_count = maxi(int(_kart.call("GetVehicleOptionCount")), 1)

	var baseline: Dictionary = {}
	for cycle in _cycles:
		for option_index in _option_count:
			await _run_iteration(cycle, option_index, _option_count)
		await _cooldown()
		var snapshot := _snapshot()
		if cycle == 0:
			baseline = snapshot
			print("COACH_ENDURANCE: warmup baseline nodes=%d visual=%d debris=%d" % [
				int(snapshot["kart_nodes"]), int(snapshot["visual_nodes"]),
				int(snapshot["debris_nodes"])])
		elif not baseline.is_empty():
			_assert_stable(baseline, snapshot, "cycle %d" % (cycle + 1))

	if _cycles == 1:
		print("COACH_ENDURANCE: only one cycle requested, nothing after warmup to compare")

	await _finish()


func _parse_iterations() -> int:
	var sources: Array[PackedStringArray] = [OS.get_cmdline_user_args(), OS.get_cmdline_args()]
	for source in sources:
		for index in source.size():
			var argument := source[index]
			var value := ""
			if argument.begins_with("--iterations="):
				value = argument.get_slice("=", 1)
			elif argument == "--iterations" and index + 1 < source.size():
				value = source[index + 1]
			if value.is_valid_int():
				return maxi(int(value), 1)
	return DEFAULT_CYCLES


func _run_iteration(cycle: int, option_index: int, option_count: int) -> void:
	var label := "cycle %d cab %d/%d" % [cycle + 1, option_index + 1, option_count]
	_kart.call("SetVehicleOption", option_index)
	_kart.call("RestoreCab")
	await process_frame
	var bodywork := _kart.get_node_or_null("VisualContainer/VehicleOptionVisual") as MeshInstance3D
	_check(bodywork != null and bodywork.mesh != null, "%s: cab visual applied" % label)
	_check(int(_kart.call("GetMissingPanels")) == 0, "%s: cab starts repaired" % label)

	_break_all_groups()
	var mask := int(_kart.call("GetMissingPanels"))
	_check(mask == ALL_DAMAGE_GROUPS_MASK,
		"%s: all damage groups detached (mask=0x%X, expected 0x%X)" % [label, mask, ALL_DAMAGE_GROUPS_MASK])
	var dents := _as_vector4(_kart.call("GetCabDents"))
	_check(dents.x > 0.0 and dents.y > 0.0 and dents.z > 0.0 and dents.w > 0.0,
		"%s: impacts dent all four sides (%s)" % [label, dents])

	_kart.call("RestoreCab")
	await process_frame
	_check(int(_kart.call("GetMissingPanels")) == 0, "%s: repair clears missing panels" % label)
	_check(_as_vector4(_kart.call("GetCabDents")) == Vector4.ZERO, "%s: repair clears dents" % label)

	await _drive_and_reset(label)


func _break_all_groups() -> void:
	var points: Array[Vector3] = [NOSE_LOCAL, TAIL_LOCAL, RIGHT_SIDE_LOCAL, LEFT_SIDE_LOCAL, ROOF_LOCAL]
	for local_point in points:
		var world_point: Vector3 = _kart.global_transform * local_point
		_kart.call("ApplyCabImpact", world_point, HARD_SPEED)


func _drive_and_reset(label: String) -> void:
	_kart.call("SetControlsEnabled", false)
	_kart.freeze = false
	_kart.sleeping = false
	_kart.linear_velocity = _spawn.basis.z * DRIVE_SPEED
	_kart.angular_velocity = Vector3.ZERO
	var start := _kart.global_position
	for _frame in DRIVE_FRAMES:
		await physics_frame
	var travelled := _kart.global_position.distance_to(start)
	_check(travelled > 0.05, "%s: cab drove before reset (%.2f m)" % [label, travelled])

	_kart.call("ResetForRun", _spawn)
	_kart.freeze = true
	_kart.freeze_mode = RigidBody3D.FREEZE_MODE_STATIC
	await physics_frame
	await physics_frame
	_check(_kart.global_position.distance_to(_spawn.origin) < 0.1, "%s: reset returns cab to spawn" % label)
	_check(_kart.linear_velocity.length() < 0.01, "%s: reset clears velocity" % label)
	_check(int(_kart.call("GetMissingPanels")) == 0, "%s: reset keeps cab repaired" % label)
	_check(_as_vector4(_kart.call("GetCabDents")) == Vector4.ZERO, "%s: reset keeps dents cleared" % label)


func _cooldown() -> void:
	for _frame in COOLDOWN_FRAMES:
		await process_frame


func _snapshot() -> Dictionary:
	var debris := _kart.get_node_or_null("CabDebris")
	var visual := _kart.get_node_or_null("VisualContainer")
	var active_debris := 0
	if debris != null:
		for piece in debris.get_children():
			if piece is MeshInstance3D and (piece.visible or piece.mesh != null):
				active_debris += 1
	var bodywork_nodes := 0
	if visual != null:
		for child in visual.get_children():
			if child.name == "VehicleOptionVisual":
				bodywork_nodes += 1
	return {
		"kart_nodes": _count_descendants(_kart),
		"visual_nodes": visual.get_child_count() if visual != null else 0,
		"bodywork_nodes": bodywork_nodes,
		"debris_nodes": debris.get_child_count() if debris != null else 0,
		"active_debris": active_debris,
		"missing": int(_kart.call("GetMissingPanels")),
		"dents": _as_vector4(_kart.call("GetCabDents")),
		"speed": _kart.linear_velocity.length(),
	}


func _assert_stable(baseline: Dictionary, current: Dictionary, label: String) -> void:
	_check(int(current["missing"]) == 0, "%s: no stale missing panels" % label)
	_check(_as_vector4(current["dents"]) == Vector4.ZERO, "%s: no stale dents" % label)
	_check(float(current["speed"]) < 0.05, "%s: cab is at rest" % label)
	_check(int(current["active_debris"]) == 0, "%s: no active debris pieces" % label)
	_check(int(current["bodywork_nodes"]) == 1, "%s: exactly one cab bodywork visual" % label)
	_check(int(current["kart_nodes"]) <= int(baseline["kart_nodes"]),
		"%s: kart node count did not grow (%d -> %d)" % [label, int(baseline["kart_nodes"]), int(current["kart_nodes"])])
	_check(int(current["visual_nodes"]) <= int(baseline["visual_nodes"]),
		"%s: visual node count did not grow (%d -> %d)" % [label, int(baseline["visual_nodes"]), int(current["visual_nodes"])])
	_check(int(current["debris_nodes"]) <= int(baseline["debris_nodes"]),
		"%s: debris pool did not grow (%d -> %d)" % [label, int(baseline["debris_nodes"]), int(current["debris_nodes"])])


func _build_collision_world() -> void:
	# The kart ignores a body literally named Ground, so the floor never counts
	# as a crash while real driving still settles on it.
	_ground = StaticBody3D.new()
	_ground.name = "Ground"
	var ground_shape := CollisionShape3D.new()
	var ground_box := BoxShape3D.new()
	ground_box.size = Vector3(120.0, 0.5, 120.0)
	ground_shape.shape = ground_box
	_ground.add_child(ground_shape)
	_ground.position = Vector3(0.0, -0.25, 0.0)
	root.add_child(_ground)


func _count_descendants(node: Node) -> int:
	if node == null:
		return 0
	var count := 0
	for child in node.get_children():
		count += 1 + _count_descendants(child)
	return count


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
	if _ground != null and is_instance_valid(_ground):
		_ground.free()
	_kart = null
	_ground = null

	# Audio cleanup via existing harness. Release the singleton's resources, then
	# free the autoload node if present so the drain can observe final shutdown.
	var audio_manager := root.get_node_or_null("AudioManager")
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	if audio_manager != null:
		audio_manager.queue_free()
	audio_manager = null
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)

	if is_instance_valid(_probe):
		_probe.call("CollectManagedResources")
		_probe.free()
	_probe = null

	if _failures.is_empty():
		print("COACH_ENDURANCE_SUCCESS: cycles=%d cabs=%d" % [_cycles, _option_count])
		quit(0)
	else:
		push_error("COACH_ENDURANCE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
