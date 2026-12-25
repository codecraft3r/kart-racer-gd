extends SceneTree
func _initialize() -> void:
	var scene := preload("res://downtown_vancouver.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", scene, 1337, "user://probe-vancouver")
	root.add_child(scene)
	call_deferred("_inspect", scene, probe)
func _inspect(scene: Node, probe: Variant) -> void:
	for i in 5: await process_frame
	var tb := scene.get_node("TrackBuilder")
	print("GROUND ", scene.get_node("Ground").position, " size ", scene.get_node("Ground").size)
	for c in tb.get_children():
		if c is MeshInstance3D:
			print("MESH ", c.name, " pos=", c.position, " vis=", c.visible, " aabb=", (c as MeshInstance3D).get_aabb(), " mat=", c.material_override, " surfaces=", c.mesh.get_surface_count() if c.mesh else -1)
			if c.name == "DowntownVancouverRoads":
				var a = c.mesh.surface_get_arrays(0)
				print("ROADARRAYS normals=", a[Mesh.ARRAY_NORMAL].slice(0,3), " uv=", a[Mesh.ARRAY_TEX_UV].slice(0,3), " uv2=", a[Mesh.ARRAY_TEX_UV2].slice(0,3), " v0=", a[Mesh.ARRAY_VERTEX].slice(0,3))
		elif c is MultiMeshInstance3D:
			var mm := (c as MultiMeshInstance3D).multimesh
			print("MULTI ", c.name, " count=", mm.instance_count if mm else -1, " pos=", c.position, " vis=", c.visible)
		elif c is Label3D:
			print("LABEL ", c.name, " pos=", c.position)
	print("Kart ", scene.get_node("Kart").global_position, " cam ", scene.get_node("Camera3D").global_position)
	var shop = tb.get_node_or_null("RepairShop_Vancouver_00")
	if shop:
		print("SHOPXF ", shop.global_transform, " scalex ", shop.global_basis.x, " scalez ", shop.global_basis.z)
		for ch in shop.get_children():
			if ch is MeshInstance3D and ch.material_override is StandardMaterial3D:
				print("SHOP ", ch.name, " col=", ch.material_override.albedo_color, " em=", ch.material_override.emission, " pos=", ch.position, " aabb=", ch.get_aabb(), " mesh=", ch.mesh)
	scene.queue_free()
	await process_frame
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	probe.free()
	quit()
