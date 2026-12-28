extends SceneTree
# Run with OpenGL for full placement checks. Godot's dummy renderer reports
# identity for every MultiMesh transform, but still supports structural checks.

var _bad := 0
var _positions := DisplayServer.get_name() != "headless"


func _initialize() -> void:
	call_deferred("_run")


func _fail(msg: String) -> void:
	_bad += 1
	push_error("FAIL: " + msg)


func _ok(cond: bool, msg: String) -> void:
	if cond: print("PASS: " + msg)
	else: _fail(msg)


func _box_has_point(xf: Transform3D, p: Vector3) -> bool:
	var q := xf.affine_inverse() * p
	return absf(q.x) <= 0.5 and absf(q.z) <= 0.5


func _on_drivable(tb: Node3D, p: Vector3) -> bool:
	for batch_name in ["RoadSurfaceBatch", "CityIntersectionBatch"]:
		var batch := tb.get_node_or_null(batch_name) as MultiMeshInstance3D
		if batch == null or batch.multimesh == null: continue
		var mm: MultiMesh = batch.multimesh
		for i in mm.instance_count:
			if _box_has_point(batch.global_transform * mm.get_instance_transform(i), p): return true
	return false


func _run() -> void:
	if not _positions: print("SKIP: MultiMesh positions require the graphical renderer")
	var level := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/harbor-%d" % Time.get_ticks_usec()
	probe.call("ConfigureScene", level, 1337, profile)
	var tb := level.get_node("TrackBuilder") as Node3D
	root.add_child(level)
	current_scene = level
	await process_frame
	var water := tb.get_node_or_null("HarborWater") as MultiMeshInstance3D
	var env := (level.get_node("RaceWorldEnvironment") as WorldEnvironment).environment
	var sun := level.get_node("RaceSun") as DirectionalLight3D
	var taxi := level.get_node("Modes/TaxiMode")
	var road := tb.get_node("RoadSurfaceBatch").material_override as ShaderMaterial
	var detail := road.get_shader_parameter("surface_detail") as Texture2D
	var cab := level.get_node("Kart").find_child("VehicleOptionVisual", true, false) as MeshInstance3D
	_ok(cab != null and cab.material_override.get_shader_parameter("surface_detail") == load("res://assets/shader/matsynth/glaze.png"), "cab has its clearcoat map")
	_ok(env.tonemap_mode == Environment.TONE_MAPPER_ACES and env.fog_enabled and env.glow_enabled, "ACES, glow and haze are active")
	_ok(sun.shadow_enabled and sun.global_basis.z.dot(Vector3(.225, .202, 1).normalized()) > .9999, "directional shadows match the dusk sun")
	_ok(detail != null and detail == load("res://assets/shader/matsynth/worn_asphalt.png")
			and detail == tb.get_node("CityIntersectionBatch").material_override.get_shader_parameter("surface_detail"),
			"boulevards and intersections share the same asphalt")
	var surfaces := {"CoralSand": "sand_01", "Boardwalk": "floorboard", "TerrazzoPaving": "concrete", "WatchStations": "canvas"}
	for batch in surfaces:
		var mat := tb.get_node(batch).material_override as ShaderMaterial
		var tile := mat.get_shader_parameter("surface_detail") as Texture2D
		_ok(tile != null and tile.resource_path == "res://assets/shader/matsynth/%s.png" % surfaces[batch]
				and mat.get_shader_parameter("surface_scale") > 0., batch + " has a scaled material tile")
	taxi.call("ApplyShiftAtmosphere", 1)
	var dusk_haze := env.fog_density
	var dusk_blur := sun.shadow_blur
	taxi.call("ApplyShiftAtmosphere", 3)
	_ok(env.fog_density > dusk_haze and sun.shadow_blur > dusk_blur and road.get_shader_parameter("rainfall") == 1.0, "rain softens shadows and increases haze and surface water")
	taxi.call("ApplyShiftAtmosphere", 1)
	_ok(road.get_shader_parameter("rainfall") == 0.0 and is_equal_approx(env.fog_density, dusk_haze), "dusk restores the dry weather settings")
	_ok(water != null, "HarborWater exists")
	if water != null:
		_ok(water.multimesh != null and water.multimesh.mesh != null and water.multimesh.mesh.get_surface_count() == 1,
			"HarborWater uses one render surface")
		_ok(water.get_child_count() == 0, "HarborWater is render-only (no children)")
		if _positions:
			var mirror := level.get_node("DistantSkyline/WaterReflection") as SubViewport
			var reflected := mirror.get_node("ReflectedCoast") as Camera3D
			_ok(water.material_override.get_shader_parameter("planar_map") == mirror.get_texture() and (water.layers & reflected.cull_mask) == 0, "mirror is bound and excludes the water receiver")
		var shell := level.get_node("RetroNeonCabShell")
		shell.call("SetReducedMotion", true)
		for batch in ["HarborWater", "CoralSand", "WatchStations"]:
			_ok(tb.get_node(batch).material_override.get_shader_parameter("motion") == 0.0, "reduced motion stops " + batch)
		shell.call("SetReducedMotion", false)
	var rail := tb.get_node_or_null("HarborRail") as MultiMeshInstance3D
	_ok(rail != null and rail.multimesh != null and rail.multimesh.instance_count > 0, "HarborRail exists with tiles")
	var seen := {"n": false, "s": false, "w": false, "e": false}
	if rail != null and rail.multimesh != null:
		var north := tb.get_node_or_null("WorldBoundaryNorth") as Node3D
		var south := tb.get_node_or_null("WorldBoundarySouth") as Node3D
		var west := tb.get_node_or_null("WorldBoundaryWest") as Node3D
		var east := tb.get_node_or_null("WorldBoundaryEast") as Node3D
		_ok(north != null and south != null and west != null and east != null, "all 4 world boundaries exist")
		var nz := north.position.z if north else -999.0
		var sz := south.position.z if south else 999.0
		var wx := west.position.x if west else -999.0
		var ex := east.position.x if east else 999.0
		var mm: MultiMesh = rail.multimesh
		_ok(mm.mesh.get_surface_count() == 1, "rail uses one render surface")
		if _positions:
			var covered := Vector2.ZERO
			for i in mm.instance_count:
				var xf := rail.global_transform * mm.get_instance_transform(i)
				var pos := xf.origin
				covered += Vector2(absf(xf.basis.x.x), absf(xf.basis.x.z)) * 8
				var fwd := (-xf.basis.z).normalized()
				if absf(pos.z - (nz + 1.0)) < .01:
					seen.n = true
					if fwd.z <= 0.9: _fail("north rail tile faces street (+Z) at %s fwd=%s" % [pos, fwd])
				elif absf(pos.z - (sz - 1.0)) < .01:
					seen.s = true
					if fwd.z >= -0.9: _fail("south rail tile faces street (-Z) at %s fwd=%s" % [pos, fwd])
				elif absf(pos.x - (wx + 1.0)) < .01:
					seen.w = true
					if fwd.x <= 0.9: _fail("west rail tile faces street (+X) at %s fwd=%s" % [pos, fwd])
				elif absf(pos.x - (ex - 1.0)) < .01:
					seen.e = true
					if fwd.x >= -0.9: _fail("east rail tile faces street (-X) at %s fwd=%s" % [pos, fwd])
				else:
					_fail("rail tile not on a boundary: %s" % pos)
			_ok(seen.n and seen.s and seen.w and seen.e, "all four rail banks present")
			var expected := 2 * Vector2(ex - wx - 2, sz - nz - 2)
			_ok(covered.distance_to(expected) < .01, "rails span the playable boundary")
	var stands := tb.get_node_or_null("TaxiStandBatch") as MultiMeshInstance3D
	_ok(stands != null and stands.multimesh != null and stands.multimesh.instance_count > 0, "TaxiStandBatch exists")
	if stands != null and stands.multimesh != null:
		var smm: MultiMesh = stands.multimesh
		_ok(smm.mesh.get_surface_count() == 1, "all taxi stands share a single surface")
		if _positions:
			for i in smm.instance_count:
				var xf := stands.global_transform * smm.get_instance_transform(i)
				if xf.basis.y.normalized().dot(Vector3.UP) <= 0.999:
					_fail("shelter not upright at %s" % xf.origin)
				var p := xf.origin
				if _on_drivable(tb, p): _fail("stand center on drivable street at %s" % p)
				var right := xf.basis.x.normalized() * 1.72
				var back := xf.basis.z.normalized() * 0.89
				for corner in [p + right + back, p + right - back, p - right + back, p - right - back]:
					if _on_drivable(tb, corner):
						_fail("stand footprint covers drivable street at %s" % corner)
						break
			print("Checked %d shelter footprints and orientations" % smm.instance_count)
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	level.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	print("PASS: harbor visual smoke (seed 1337)" if _bad == 0 else "FAIL: harbor visual smoke (%d)" % _bad)
	quit(1 if _bad > 0 else 0)
