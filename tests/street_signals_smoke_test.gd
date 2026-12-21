extends SceneTree
# Runtime smoke test for pickup visuals: BumperCrate plus Rocket/Assault WeaponPickup.
const CRATE := preload("res://BumperCrate.cs")
const PICKUP := preload("res://world/WeaponPickup.cs")
var _failures: Array[String] = []
var _nodes: Array[Node] = []

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var crates := [_spawn(CRATE), _spawn(CRATE)]
	var rockets := [_spawn(PICKUP, 0), _spawn(PICKUP, 0)]
	var assaults := [_spawn(PICKUP, 1), _spawn(PICKUP, 1)]
	await process_frame
	await process_frame
	for crate in crates:
		_check_collision(crate, Vector3(2.4, 2.4, 2.4), "BumperCrate")
		_check_visual(crate, "CrateWireframe", "CrateLabel", "BumperCrate")
		_check(_shown(crate), "BumperCrate starts available and visible")
	for pickup in rockets + assaults:
		_check_collision(pickup, Vector3(2.8, 2.5, 2.8), "WeaponPickup")
		_check_visual(pickup, "CrateMesh", "WeaponLabel", "WeaponPickup")
		_check(_shown(pickup), "WeaponPickup starts available and visible")
	_check_shared(crates, "Visual/CrateWireframe", "BumperCrate")
	_check_shared(rockets, "Visual/CrateMesh", "Rocket")
	_check_shared(assaults, "Visual/CrateMesh", "Assault")
	var a := (crates[0].get_node("Visual/CrateWireframe") as MeshInstance3D).mesh
	var b := (rockets[0].get_node("Visual/CrateMesh") as MeshInstance3D).mesh
	var c := (assaults[0].get_node("Visual/CrateMesh") as MeshInstance3D).mesh
	_check(a != b and b != c and a != c, "distinct mesh per pickup type")
	await _finish()

func _spawn(script: Script, weapon_type := -1) -> Node:
	var node: Node = script.new()
	if weapon_type >= 0:
		node.set("WeaponType", weapon_type)
	root.add_child(node)
	_nodes.append(node)
	return node

func _shown(node: Node) -> bool:
	var area := node as Area3D
	var visual := node.get_node_or_null("Visual") as Node3D
	return area != null and visual != null and area.monitoring and visual.visible

func _check_collision(owner: Node, expected: Vector3, kind: String) -> void:
	var shape := owner.get_node_or_null("CollisionShape") as CollisionShape3D
	var box: BoxShape3D = shape.shape as BoxShape3D if shape != null else null
	_check(box != null and box.size.is_equal_approx(expected), "%s collision size unchanged" % kind)

func _check_visual(owner: Node, mesh_name: String, label_name: String, kind: String) -> void:
	var visual := owner.get_node_or_null("Visual")
	_check(visual != null, "%s Visual present" % kind)
	if visual == null:
		return
	_check(visual.get_node_or_null(label_name) is Label3D, "%s Label3D name unchanged" % kind)
	_check_mesh(visual.get_node_or_null(mesh_name), kind)

func _check_mesh(mi: Node, kind: String) -> void:
	_check(mi is MeshInstance3D, "%s mesh present" % kind)
	if not mi is MeshInstance3D:
		return
	_check(mi.cast_shadow == GeometryInstance3D.SHADOW_CASTING_SETTING_OFF, "%s casts no shadow" % kind)
	var mat := (mi as MeshInstance3D).material_override
	_check(mat is BaseMaterial3D, "%s has MaterialOverride" % kind)
	if mat is BaseMaterial3D:
		_check(mat.shading_mode == BaseMaterial3D.SHADING_MODE_UNSHADED, "%s is unshaded" % kind)
		_check(mat.transparency == BaseMaterial3D.TRANSPARENCY_DISABLED, "%s is opaque" % kind)
	_check(mi.mesh is ArrayMesh, "%s uses ArrayMesh" % kind)
	if mi.mesh is ArrayMesh:
		_check_surface(mi.mesh, kind)

func _check_surface(mesh: ArrayMesh, kind: String) -> void:
	_check(mesh.get_surface_count() == 1, "%s has one surface" % kind)
	if mesh.get_surface_count() != 1:
		return
	var aabb := mesh.get_aabb()
	var size := aabb.size
	var unit := size.x >= 0.9 and size.x <= 1.1 and size.y >= 0.9 and size.y <= 1.1 and size.z >= 0.9 and size.z <= 1.1
	_check(aabb.get_center().length() < 0.05 and unit, "%s centered at ~1m before node scale" % kind)
	var arrays := mesh.surface_get_arrays(0)
	var verts: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var indices: PackedInt32Array = arrays[Mesh.ARRAY_INDEX]
	_check(indices.size() > 0 and indices.size() <= 230 * 3, "%s stays under 230 triangles" % kind)
	for i in range(0, indices.size(), 3):
		var a := verts[indices[i]]
		var b := verts[indices[i + 1]]
		var c := verts[indices[i + 2]]
		if (b - a).cross(c - a).length_squared() < 1e-12:
			_check(false, "%s has a degenerate triangle at %d" % [kind, i])
			break

func _check_shared(nodes: Array, path: String, kind: String) -> void:
	var mesh := (nodes[0].get_node(path) as MeshInstance3D).mesh
	_check(mesh != null and mesh == (nodes[1].get_node(path) as MeshInstance3D).mesh, "%s mesh shared across clones" % kind)

func _check(condition: bool, message: String) -> void:
	if not condition:
		_failures.append(message)
		push_error("STREET_SIGNALS_SMOKE_FAIL: %s" % message)

func _finish() -> void:
	for node in _nodes:
		if is_instance_valid(node):
			node.queue_free()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	if _failures.is_empty():
		print("PASS: all three street pickups use distinct, shared meshes with unchanged collision sizes")
		quit(0)
	else:
		print("STREET_SIGNALS_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)
