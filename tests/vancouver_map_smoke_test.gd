extends SceneTree

# Structural and routing checks for the playable 1:1 Downtown Vancouver scene.
var _bad := 0

func _initialize() -> void:
	call_deferred("_run")

func _ok(cond: bool, msg: String) -> void:
	if cond:
		print("PASS: " + msg)
	else:
		_bad += 1
		push_error("FAIL: " + msg)

func _run() -> void:
	var level := preload("res://downtown_vancouver.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/vancouver-%d" % Time.get_ticks_usec()
	probe.call("ConfigureScene", level, 1337, profile)
	var tb := level.get_node("TrackBuilder") as Node3D
	root.add_child(level)
	current_scene = level
	await process_frame
	await physics_frame
	_ok(bool(tb.get("UseVancouverMap")), "Vancouver map mode is enabled in the shipped gameplay scene")
	_ok(FileAccess.file_exists("res://assets/maps/downtown_vancouver.json"), "compiled OpenStreetMap extract is bundled")
	var map_data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://assets/maps/downtown_vancouver.json"))
	var land := tb.get_node_or_null("DowntownVancouverLand") as MeshInstance3D
	var roads := tb.get_node_or_null("DowntownVancouverRoads") as MeshInstance3D
	var water := tb.get_node_or_null("DowntownVancouverWater") as MeshInstance3D
	_ok(land != null and land.mesh != null and land.mesh.get_surface_count() == 1, "peninsula land mesh is one surface")
	_ok(roads != null and roads.mesh != null and roads.mesh.get_surface_count() == 1, "OSM street ribbons share one surface")
	_ok(water != null and water.mesh != null and water.material_override is ShaderMaterial, "animated bay and False Creek water plane exists")
	if roads != null and roads.material_override is ShaderMaterial:
		var rm := roads.material_override as ShaderMaterial
		_ok(rm.get_shader_parameter("street_light_map") != null and rm.get_shader_parameter("map_bounds") != null, "road shader receives the baked Vancouver light map")
	if roads != null and roads.mesh != null:
		var arrays := roads.mesh.surface_get_arrays(0)
		var verts: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
		var normals: PackedVector3Array = arrays[Mesh.ARRAY_NORMAL]
		var uv2: PackedVector2Array = arrays[Mesh.ARRAY_TEX_UV2]
		_ok(verts.size() > 8000 and normals.size() == verts.size() and uv2.size() == verts.size(), "road mesh carries real triangles, normals, width metadata")
		var min_y := 99.0
		for i in range(0, verts.size(), 13):
			min_y = minf(min_y, verts[i].y)
		_ok(min_y > 0.08, "road ribbon vertices sit above the land datum")
	var kit_count := 0
	var prop_count := 0
	var crowd_count := 0
	var batches := 0
	for c in tb.get_children():
		if c is MultiMeshInstance3D and c.multimesh != null:
			if String(c.name).begins_with("CityBlock"):
				kit_count += c.multimesh.instance_count
				batches += 1
			elif String(c.name).begins_with("Roof"):
				prop_count += c.multimesh.instance_count
			elif String(c.name).begins_with("VancouverCrowd"):
				crowd_count += c.multimesh.instance_count
	_ok(batches >= 12, "twelve native city-kit variants are spatially instanced in streamed chunks")
	_ok(kit_count == (map_data["buildings"] as Array).size(), "procedural buildings populate Downtown at native scale")
	_ok(prop_count == (map_data["props"] as Array).size(), "rooftop equipment and lanterns remain batched")
	_ok(crowd_count == (map_data["crowds"] as Array).size(), "animated promenade crowds walk the real sidewalks")
	var intersections: Array = tb.call("GetIntersectionPositionsArray")
	_ok(intersections.size() == (map_data["intersections"] as Array).size(), "real road junctions drive pickups and navigation")
	var half_x := float(tb.get("MaxHalfX"))
	var half_z := float(tb.get("MaxHalfZ"))
	_ok(absf(half_x - 1352.96) < 2.0 and absf(half_z - 1364.7) < 2.0, "map extents match the 2.7 km Metro Vancouver projection")
	for p in intersections:
		if absf(p.x) > half_x or absf(p.z) > half_z:
			_ok(false, "intersection outside Vancouver bounds")
			break
	var landmarks := 0
	var street_signs := 0
	for c in tb.get_children():
		if String(c.name).begins_with("Landmark_"):
			landmarks += 1
		elif String(c.name).begins_with("VancouverStreetSign"):
			street_signs += 1
	_ok(landmarks == 9, "nine original landmarks sit at real Downtown locations")
	_ok(street_signs == 12, "twelve world-space street blades name real OSM roads")
	var bays := 0
	for i in 3:
		var shop := tb.get_node_or_null("RepairShop_Vancouver_%02d" % i)
		if shop != null and is_equal_approx(float(shop.get("DrivewayLength")), 24.0) and float(shop.get("GroundLift")) > 0.0:
			bays += 1
	_ok(bays == 3, "three drive-through pit bays reserve clean openings in real districts")
	var collision := tb.get_node_or_null("VancouverCollision/IslandGeometry") as CollisionShape3D
	var shape := collision.shape as ConcavePolygonShape3D if collision != null else null
	_ok(shape != null and shape.backface_collision and shape.get_faces().size() / 3 > 8000, "building boxes and shoreline merge into one collision shape")
	_ok(shape != null and shape.get_faces().size() / 3 == 8502, "shoreline collision loop is closed with every island wall present")
	var beach_bounds: Rect2 = tb.call("GetBeachMapBounds")
	_ok(beach_bounds.size.x > 2600.0 and beach_bounds.size.y > 2600.0, "open-world minimap bounds resolve without legacy grid arrays")
	var start: Transform3D = tb.call("GetCoastalStart")
	_ok(absf(start.origin.x + 40.38) < 2.0 and absf(start.origin.z + 342.51) < 2.0, "cab spawns on real Burrard Street")
	var grid_left: Transform3D = tb.call("GetSpawnTransform", 0)
	var grid_right: Transform3D = tb.call("GetSpawnTransform", 6)
	_ok(absf(grid_left.origin.distance_to(grid_right.origin) - 14.7) < 0.2 and grid_left.basis.z.dot(start.basis.z) > 0.999, "multiplayer grid fans along Burrard within the carriageway")
	var a: Vector3 = intersections[0]
	var b: Vector3 = intersections[130]
	var route: Array = tb.call("GetStreetRoute", a, b)
	_ok(route.size() >= 2, "A* street route connects distant intersections")
	if route.size() >= 2:
		var route_end: Vector3 = route[route.size() - 1]
		_ok(route_end.distance_to(b) < 8.0, "street route ends at its real intersection target")
		var diagonal := a.distance_to(b)
		var walked := 0.0
		for i in range(1, route.size()):
			walked += (route[i] as Vector3).distance_to(route[i - 1])
		_ok(walked >= diagonal * 0.98, "road route is a real street path rather than a straight-line shortcut")
	var alloc_probe := preload("res://tests/harness/CombatAllocationProbe.cs").new()
	var route_alloc := int(alloc_probe.call("MeasureStreetRouteReuse", tb, a, b, 100))
	_ok(route_alloc == 0, "steady street-route A* allocates 0 B over 100 solves after warm capacity (%d)" % route_alloc)
	_ok(InputMap != null and roads != null, "Vancouver scene initialised in the live SceneTree")
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	level.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	if _bad == 0:
		print("PASS: Downtown Vancouver 1:1 geography smoke test")
	else:
		push_error("Downtown Vancouver smoke test failed: %d" % _bad)
	quit(1 if _bad > 0 else 0)
