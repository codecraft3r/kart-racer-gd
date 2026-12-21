extends SceneTree

# Defensive regression: coastal start and east-avenue objective approaches must be
# drivable for representative generated city seeds. Headless-safe and optional.
# Usage: godot --headless --script res://tests/coastal_layout.gd -- --coast-seed=1337

const MAIN_SCENE := "res://default_3d.tscn"
const DEFAULT_SEEDS := [1337, 2024, 7, 412251]
# Conservative car hull for path queries (narrower than full vehicle envelope).
const CAR_SIZE := Vector3(1.8, 1.0, 3.0)
const CAR_Y := 0.85
const PATH_STEP := 2.0

var _failures: Array[String] = []
var _scene: Node
var _probe: Node
var _profile_directory := ""

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var seeds := _parse_seeds()
	print("COASTAL_LAYOUT: seeds=%s" % [seeds])
	for seed in seeds:
		await _run_seed(seed)
	await _finish(seeds)

func _parse_seeds() -> Array[int]:
	var seeds: Array[int] = []
	for arg in OS.get_cmdline_user_args():
		seeds.append_array(_extract_seed_args(arg))
	if seeds.is_empty():
		for arg in OS.get_cmdline_args():
			seeds.append_array(_extract_seed_args(arg))
	if seeds.is_empty():
		for seed in DEFAULT_SEEDS:
			seeds.append(seed)
	return seeds

func _extract_seed_args(arg: String) -> Array[int]:
	var found: Array[int] = []
	var prefix := "--coast-seed="
	if arg.begins_with(prefix):
		var value := arg.substr(prefix.length()).strip_edges()
		if value.is_valid_int():
			found.append(int(value))
		else:
			push_warning("COASTAL_LAYOUT: ignoring invalid --coast-seed value '%s'" % value)
	return found

func _run_seed(seed: int) -> void:
	print("COASTAL_LAYOUT: checking seed=%d" % seed)
	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/coastal-layout/seed-%d-pid-%d-%d" % [seed, OS.get_process_id(), Time.get_ticks_usec()])
	var make_error := DirAccess.make_dir_recursive_absolute(_profile_directory)
	_check(make_error == OK, "seed %d: could create isolated profile: %s" % [seed, error_string(make_error)])
	if make_error != OK:
		return

	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "seed %d: could load %s" % [seed, MAIN_SCENE])
	if packed == null:
		return

	_scene = packed.instantiate()
	var probe_script = load("res://tests/harness/HarnessProbe.cs")
	_check(probe_script != null, "seed %d: could load HarnessProbe.cs" % seed)
	if probe_script == null:
		_scene.free()
		_scene = null
		return
	_probe = probe_script.new() as Node
	_probe.call("ConfigureScene", _scene, seed, _profile_directory)
	root.add_child(_probe)
	root.add_child(_scene)
	await _wait_physics_frames(6)

	var track := _scene.find_child("TrackBuilder", true, false) as Node3D
	_check(track != null, "seed %d: TrackBuilder present" % seed)
	if track == null:
		await _teardown_scene()
		return

	_check_layout(track, seed)
	await _teardown_scene()

func _check_layout(track: Node3D, seed: int) -> void:
	var columns := int(track.get("CityColumns"))
	var rows := int(track.get("CityRows"))
	_check(columns > 0 and rows > 0, "seed %d: city dimensions positive (%d x %d)" % [seed, columns, rows])
	if columns <= 0 or rows <= 0:
		return

	var east_col := columns
	var east_road := _find_mesh(track, "RoadSegmentVertical%03d" % east_col)
	_check(east_road != null, "seed %d: east avenue road segment exists (col %d)" % [seed, east_col])
	if east_road == null:
		return

	var road_box := _box_mesh_size(east_road)
	var road_pos := east_road.global_position
	var avenue_x := road_pos.x
	var avenue_half_width := road_box.x * 0.5
	_check(avenue_half_width > 3.0, "seed %d: east avenue has drivable width (%.2f)" % [seed, avenue_half_width * 2.0])

	var start_t := track.call("GetCoastalStart") as Transform3D
	var start := start_t.origin
	_check(absf(start.x - avenue_x) < 0.5, "seed %d: coastal start is centered on east avenue x (start=%.2f avenue=%.2f)" % [seed, start.x, avenue_x])
	_check(start.y > 0.0 and start.y < 3.0, "seed %d: coastal start height is sane (%.2f)" % [seed, start.y])
	_check(absf(start.z - _expected_coastal_start_z(track, rows)) < 2.5,
		"seed %d: coastal start Z is on row-0 east-avenue opening (start=%.2f expected=%.2f)" % [seed, start.z, _expected_coastal_start_z(track, rows)])

	_check_point_on_road_surface(road_pos, road_box, start, seed, "coastal start")

	var space_state := track.get_world_3d().direct_space_state
	_check(space_state != null, "seed %d: physics space state available" % seed)
	if space_state == null:
		return

	# The start point itself must not overlap unintended static colliders.
	_check_drive_sample_clear(space_state, start, seed, "coastal start")

	var path_points := _collect_east_avenue_points(track, east_col, rows, avenue_x, road_pos, road_box, start)
	_check(path_points.size() >= 6, "seed %d: east avenue drive path has samples (%d)" % [seed, path_points.size()])

	var checked := 0
	for point in path_points:
		_check_drive_sample_clear(space_state, point, seed, "east avenue path")
		checked += 1
	_check(checked > 0, "seed %d: east avenue path samples checked" % seed)

	_check_objective_approaches(space_state, track, east_col, rows, avenue_x, start, seed)
	_check_hotel_footprints(track, east_col, rows, avenue_x, avenue_half_width, seed)
	_check_routes(track, columns, rows, seed)
	_check_lightmap(track, seed)

func _check_routes(track: Node3D, columns: int, rows: int, seed: int) -> void:
	# Going to either end of a block, or turning from its midpoint, must
	# never send the driver back to the previous intersection or through a lot.
	var grid: Array[Vector3] = []
	for x in columns + 1:
		for z in rows + 1:
			var crossing := _find_mesh(track, "Intersection%02d_%02d" % [x, z])
			if crossing == null:
				_check(false, "seed %d: missing route crossing" % seed)
				return
			grid.append(crossing.global_position)
	for step in [1, rows + 1]:
		for fraction in [0.33, 0.67]:
			var start := grid[0].lerp(grid[step], fraction)
			for goal in grid:
				var route: PackedVector3Array = _probe.call("BuildRoute", track, start, goal)
				var previous := start
				var length := 0.0
				for point in route:
					var delta := Vector2(point.x - previous.x, point.z - previous.z)
					_check(minf(absf(delta.x), absf(delta.y)) < 0.01, "seed %d: no diagonal cut from %s to %s" % [seed, previous, point])
					length += delta.length()
					previous = point
				var direct := absf(start.x - goal.x) + absf(start.z - goal.z)
				_check(previous.distance_to(goal) < 0.2 and absf(length - direct) < 0.05,
					"seed %d: route %s to %s reaches its target without backtracking" % [seed, start, goal])

func _check_lightmap(track: Node3D, seed: int) -> void:
	var street := track.get_node("RoadSurfaceBatch") as MultiMeshInstance3D
	var junction := track.get_node("CityIntersectionBatch") as MultiMeshInstance3D
	var road := street.material_override as ShaderMaterial
	var cross := junction.material_override as ShaderMaterial
	var tex := road.get_shader_parameter("street_light_map") as Texture2D
	var bounds: Vector3 = road.get_shader_parameter("map_bounds")
	_check(tex != null and tex == cross.get_shader_parameter("street_light_map"),
		"seed %d: both road batches share a single light map" % seed)
	_check(bounds.z > 0.0 and bounds == cross.get_shader_parameter("map_bounds"),
		"seed %d: matching world-space light map coordinates" % seed)
	if tex == null or DisplayServer.get_name() == "headless":
		return
	var image := tex.get_image()
	if image == null or image.is_empty():
		_check(false, "seed %d: light map texture readback" % seed)
		return
	var light := 0
	var shade := 0
	for y in range(0, image.get_height(), 4):
		for x in range(0, image.get_width(), 4):
			var pixel := image.get_pixel(x, y)
			if pixel.r > 0.12 and pixel.r > pixel.g * 1.5:
				light += 1
			if pixel.a > 0.08:
				shade += 1
	_check(light > 10 and shade > 10, "seed %d: colored lamp pools and palm shadows" % seed)
	print("LIGHT MAP seed=%d warm=%d shade=%d" % [seed, light, shade])

func _expected_coastal_start_z(track: Node3D, rows: int) -> float:
	var row0 := _find_mesh(track, "RoadSegmentHorizontal%03d" % 0)
	if row0 == null:
		# Fallback: use the coastal start's own row relation from intersection 0.
		var inter := _find_mesh(track, "Intersection%02d_%02d" % [int(track.get("CityColumns")), 0])
		if inter != null:
			var isize := _box_mesh_size(inter)
			return inter.global_position.z + isize.z * 0.5 + 5.0
		return INF
	var row0_pos := row0.global_position
	var row0_size := _box_mesh_size(row0)
	return row0_pos.z + row0_size.z * 0.5 + 5.0

func _collect_east_avenue_points(track: Node3D, east_col: int, rows: int, avenue_x: float, road_pos: Vector3, road_box: Vector3, start: Vector3) -> Array[Vector3]:
	var points: Array[Vector3] = []
	var z_min := road_pos.z - road_box.z * 0.5 + 3.0
	var z_max := road_pos.z + road_box.z * 0.5 - 3.0
	# Drive path along east avenue centerline (valid street traversal).
	var z := z_min
	while z <= z_max:
		points.append(Vector3(avenue_x, CAR_Y, z))
		z += PATH_STEP
	points.append(Vector3(avenue_x, CAR_Y, z_max))
	# Explicit coastal start / opening approach.
	points.append(Vector3(start.x, CAR_Y, start.z))
	points.append(Vector3(avenue_x, CAR_Y, start.z - 2.0))
	points.append(Vector3(avenue_x, CAR_Y, start.z + 2.0))
	return points

func _check_objective_approaches(space_state: PhysicsDirectSpaceState3D, track: Node3D, east_col: int, rows: int, avenue_x: float, start: Vector3, seed: int) -> void:
	# Objectives/pickups are intersection-anchored. Check east-avenue intersection
	# centers and approach samples from both directions along the same street.
	for row in range(rows + 1):
		var inter := _find_mesh(track, "Intersection%02d_%02d" % [east_col, row])
		if inter == null:
			_check(false, "seed %d: missing east-avenue intersection col=%d row=%d" % [seed, east_col, row])
			continue
		var center := inter.global_position
		var isize := _box_mesh_size(inter)
		# Stay on the avenue centerline while approaching the intersection center.
		var approach_offsets := [-8.0, -5.0, -3.0, 0.0, 3.0, 5.0, 8.0]
		for offset in approach_offsets:
			var p := Vector3(avenue_x, CAR_Y, center.z + offset)
			# Keep sample within the city road band; edge samples are still valid street traversal.
			_check_drive_sample_clear(space_state, p, seed, "objective approach row %d" % row)
		# The intersection center itself is a valid street location.
		_check_drive_sample_clear(space_state, Vector3(avenue_x, CAR_Y, center.z), seed, "objective intersection row %d" % row)
		# Also ensure the intersection is on the same east avenue as the coastal start.
		_check(absf(center.x - avenue_x) < 0.5, "seed %d: east-avenue intersection row %d aligned to avenue" % [seed, row])
		_check(isize.x > 1.0 and isize.z > 1.0, "seed %d: east-avenue intersection row %d has size" % [seed, row])

func _check_drive_sample_clear(space_state: PhysicsDirectSpaceState3D, point: Vector3, seed: int, label: String) -> void:
	var params := PhysicsShapeQueryParameters3D.new()
	var shape := BoxShape3D.new()
	shape.size = CAR_SIZE
	params.shape = shape
	params.transform = Transform3D(Basis.IDENTITY, point)
	params.collide_with_bodies = true
	params.collide_with_areas = false
	params.collision_mask = 1
	var hits := space_state.intersect_shape(params, 32)
	for hit in hits:
		var collider: Object = hit.get("collider")
		if _is_unintended_collider(collider):
			var collider_name := _collider_name(collider)
			_check(false, "seed %d: unintended collision at %s point %s with %s" % [seed, label, point, collider_name])
			return

func _is_unintended_collider(collider: Object) -> bool:
	if collider == null:
		return false
	if not (collider is Node):
		return true
	var node := collider as Node
	# Ground is expected under the drive path; road meshes have no collision.
	if node.name == "Ground":
		return false
	var current: Node = node
	while current != null:
		if current.name == "Ground":
			return false
		# The player's kart may exist in scene; do not treat it as layout collision.
		if current.name == "Kart" or current is VehicleBody3D or current is CharacterBody3D or current is RigidBody3D:
			return false
		current = current.get_parent()
	# Static world/building colliders on mask 1 are unintended in the drivable avenue.
	if node is StaticBody3D:
		return true
	# CSG ground is expected but already filtered; other CSG collisions are suspicious.
	if node is CSGShape3D:
		return node.name != "Ground"
	return false

func _collider_name(collider: Object) -> String:
	if collider is Node:
		var node := collider as Node
		return "%s (%s)" % [node.name, node.get_path()]
	return str(collider)

func _check_point_on_road_surface(road_pos: Vector3, road_box: Vector3, point: Vector3, seed: int, label: String) -> void:
	var half_x := road_box.x * 0.5
	var half_z := road_box.z * 0.5
	var inside_x := absf(point.x - road_pos.x) <= half_x + 0.1
	var inside_z := point.z >= road_pos.z - half_z - 0.1 and point.z <= road_pos.z + half_z + 0.1
	_check(inside_x and inside_z, "seed %d: %s lies on east avenue road surface (point=%s road_pos=%s road_size=%s)" % [seed, label, point, road_pos, road_box])

func _check_hotel_footprints(track: Node3D, east_col: int, rows: int, avenue_x: float, avenue_half_width: float, seed: int) -> void:
	# Hotel footprints occupy the eastmost building column (column == CityColumns - 1)
	# in non-repair-shop blocks. They must remain inside block interiors and out of
	# the east avenue/right boundary roadway.
	var hotel_col := east_col - 1
	var west_road := _find_mesh(track, "RoadSegmentVertical%03d" % hotel_col)
	var east_road := _find_mesh(track, "RoadSegmentVertical%03d" % east_col)
	_check(west_road != null and east_road != null, "seed %d: hotel block roads exist" % seed)
	if west_road == null or east_road == null:
		return

	var west_box := _box_mesh_size(west_road)
	var east_box := _box_mesh_size(east_road)
	var block_min_x := west_road.global_position.x + west_box.x * 0.5
	var block_max_x := east_road.global_position.x - east_box.x * 0.5
	_check(block_max_x > block_min_x, "seed %d: east hotel block has interior width" % seed)

	var hotel_batches := _find_hotel_batches(track)
	_check(hotel_batches.size() > 0, "seed %d: hotel mesh batches present for east block" % seed)

	var total_instances := 0
	for batch in hotel_batches:
		var mm := batch.multimesh as MultiMesh
		if mm == null:
			continue
		# Godot's headless renderer drops per-instance transforms. Physics
		# remains live, so the road and collider probes still run below.
		if DisplayServer.get_name() == "headless":
			total_instances += mm.instance_count
			continue
		for i in range(mm.instance_count):
			var t := mm.get_instance_transform(i)
			var origin := (batch.global_transform * t).origin
			total_instances += 1
			_check(origin.x > block_min_x + 0.25, "seed %d: hotel instance inside west block edge (x=%.2f min=%.2f)" % [seed, origin.x, block_min_x])
			_check(origin.x < block_max_x - 0.25, "seed %d: hotel instance inside east avenue edge (x=%.2f max=%.2f)" % [seed, origin.x, block_max_x])
			# Also ensure hotel is not sitting in the east avenue drive corridor.
			_check(absf(origin.x - avenue_x) > avenue_half_width + 1.0,
				"seed %d: hotel instance clear of east avenue corridor (x=%.2f avenue=%.2f half=%.2f)" % [seed, origin.x, avenue_x, avenue_half_width])
			# Y should be grounded near block level.
			_check(origin.y >= -0.5 and origin.y < 8.0, "seed %d: hotel instance height sane (y=%.2f)" % [seed, origin.y])

	_check(total_instances > 0, "seed %d: hotel instances found (%d)" % [seed, total_instances])

	# Hotel/other static colliders in eastmost block band must not intrude into road.
	_check_block_colliders_inside(track, hotel_col, block_min_x, block_max_x, rows, seed)

func _check_block_colliders_inside(track: Node3D, hotel_col: int, block_min_x: float, block_max_x: float, rows: int, seed: int) -> void:
	var min_x := block_min_x + 0.05
	var max_x := block_max_x - 0.05
	for row in range(rows):
		var h_road_a := _find_mesh(track, "RoadSegmentHorizontal%03d" % row)
		var h_road_b := _find_mesh(track, "RoadSegmentHorizontal%03d" % (row + 1))
		if h_road_a == null or h_road_b == null:
			continue
		var a_box := _box_mesh_size(h_road_a)
		var b_box := _box_mesh_size(h_road_b)
		var block_min_z := h_road_a.global_position.z + a_box.z * 0.5
		var block_max_z := h_road_b.global_position.z - b_box.z * 0.5
		# Inspect generated static bodies (buildings/hotels) whose centers fall in this block.
		for child in track.get_children():
			var body := child as StaticBody3D
			if body == null:
				continue
			if not String(body.name).begins_with("WorldCollider"):
				continue
			var pos := body.global_position
			if pos.x < min_x or pos.x > max_x or pos.z < block_min_z or pos.z > block_max_z:
				continue
			var shape_node := body.get_node_or_null("CollisionShape3D") as CollisionShape3D
			if shape_node == null or shape_node.shape == null:
				continue
			var box := shape_node.shape as BoxShape3D
			if box == null:
				continue
			var half := box.size * 0.5
			_check(pos.x - half.x >= min_x - 0.2, "seed %d: block collider %s west edge inside block (%.2f >= %.2f)" % [seed, body.name, pos.x - half.x, min_x])
			_check(pos.x + half.x <= max_x + 0.2, "seed %d: block collider %s east edge inside block (%.2f <= %.2f)" % [seed, body.name, pos.x + half.x, max_x])
			_check(pos.z - half.z >= block_min_z - 0.2, "seed %d: block collider %s north edge inside block" % [seed, body.name])
			_check(pos.z + half.z <= block_max_z + 0.2, "seed %d: block collider %s south edge inside block" % [seed, body.name])

func _find_hotel_batches(track: Node3D) -> Array[MultiMeshInstance3D]:
	var batches: Array[MultiMeshInstance3D] = []
	for child in track.get_children():
		var mm := child as MultiMeshInstance3D
		if mm == null:
			continue
		var node_name := String(mm.name)
		if node_name.begins_with("DecoHotel"):
			batches.append(mm)
	return batches

func _find_mesh(track: Node3D, node_name: String) -> MeshInstance3D:
	var node := track.find_child(node_name, false, false)
	return node as MeshInstance3D

func _box_mesh_size(mesh_instance: MeshInstance3D) -> Vector3:
	if mesh_instance == null or mesh_instance.mesh == null:
		return Vector3.ZERO
	var box := mesh_instance.mesh as BoxMesh
	if box != null:
		return box.size
	return mesh_instance.mesh.get_aabb().size

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("COASTAL_LAYOUT_FAIL: %s" % message)

func _wait_physics_frames(count: int) -> void:
	for _index in count:
		await physics_frame

func _teardown_scene() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and shell.has_method("ExitToMainMenu"):
			shell.call("ExitToMainMenu")
		var director := root.find_child("EndlessRoadDirector", true, false) as Node
		if director != null and director.has_method("Deactivate"):
			director.call("Deactivate")
		var endless_mode := root.get_node_or_null("EndlessRoadMode") as Node
		if endless_mode != null and endless_mode.has_method("ResetRun"):
			endless_mode.call("ResetRun")
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")

	var scene_to_free := _scene
	var probe_to_free := _probe
	_scene = null
	_probe = null
	if current_scene == scene_to_free:
		current_scene = null
	if is_instance_valid(scene_to_free):
		scene_to_free.queue_free()
	if is_instance_valid(probe_to_free):
		probe_to_free.queue_free()
	await _wait_physics_frames(4)
	var collector_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var collector := collector_script.new() as Node if collector_script != null else null
	if collector != null:
		root.add_child(collector)
		collector.call("CollectManagedResources")
		collector.free()
	await _wait_physics_frames(1)

func _finish(seeds: Array[int]) -> void:
	# Final cleanup for any lingering scene state.
	await _teardown_scene()
	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	if _failures.is_empty():
		print("COASTAL_LAYOUT_PASS: seeds=%s" % [seeds])
		quit(0)
	else:
		push_error("COASTAL_LAYOUT_FAILED: %d assertion(s)" % _failures.size())
		for failure in _failures:
			push_error("  - %s" % failure)
		quit(1)
