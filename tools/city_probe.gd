extends SceneTree

# Print the generated city layout, kit batches, roof props and collider checks
# for the procedural building kit.
# godot --path . --rendering-driver opengl3 --audio-driver Dummy --fixed-fps 60 \
#   --script res://tools/city_probe.gd -- --output=<absolute directory>

var out := ""
var seed_value := 1337

func _initialize() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="): out = arg.trim_prefix("--output=")
		if arg.begins_with("--seed="): seed_value = arg.trim_prefix("--seed=").to_int()
	call_deferred("_run")

func _run() -> void:
	if out == "" or not out.is_absolute_path():
		push_error("Use --output=<absolute directory>")
		quit(1)
		return
	DirAccess.make_dir_recursive_absolute(out)
	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", scene, seed_value, out.path_join("profile"))
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await physics_frame
	var tb := scene.get_node("TrackBuilder")
	var start: Transform3D = tb.call("GetCoastalStart")
	print("PROBE coastal_start ", start.origin)

	var buildings := 0
	var decos := 0
	var tallest := 0.0
	for child in tb.get_children():
		if child is Node3D and child.name.begins_with("Building"): buildings += 1
		if child is Node3D and child.name.begins_with("Decoration"):
			decos += 1
			tallest = maxf(tallest, child.position.y)
	print("PROBE building_nodes ", buildings, " decoration_nodes ", decos, " max_decoration_y ", snappedf(tallest, 0.01))

	var kit_total := 0
	var prop_total := 0
	for child in tb.get_children():
		if child is MultiMeshInstance3D and child.multimesh != null:
			var mm: MultiMesh = child.multimesh
			var surface := mm.mesh.get_surface_count() if mm.mesh != null else 0
			var verts := 0
			var colors := false
			if mm.mesh != null and surface > 0:
				var arrays := mm.mesh.surface_get_arrays(0)
				if arrays.size() > 0:
					if arrays[Mesh.ARRAY_VERTEX] != null: verts = arrays[Mesh.ARRAY_VERTEX].size()
					colors = arrays[Mesh.ARRAY_COLOR] != null
			if String(child.name).begins_with("CityBlock"):
				kit_total += mm.instance_count
				print("PROBE kit %s instances=%d verts=%d colors=%s mat=%s" % [child.name, mm.instance_count, verts, colors, child.material_override])
			elif String(child.name).begins_with("Roof"):
				prop_total += mm.instance_count
				print("PROBE prop %s instances=%d verts=%d colors=%s" % [child.name, mm.instance_count, verts, colors])
			elif String(child.name).begins_with("DecoHotel"):
				print("PROBE hotel %s instances=%d" % [child.name, mm.instance_count])
	print("PROBE kit_total ", kit_total, " prop_total ", prop_total)

	# Decoration roof placement: report min/max heights and any below 4 m.
	var low_decos := 0
	for child in tb.get_children():
		if child is Node3D and child.name.begins_with("Decoration") and child.position.y < 6.0:
			low_decos += 1
	print("PROBE decos_below_6m ", low_decos)

	# Pairwise footprint check of world colliders (buildings, hotels, shops).
	var boxes: Array = []
	for child in tb.get_children():
		if child is StaticBody3D and (child.name.begins_with("WorldCollider") or child.name.begins_with("RepairShop")):
			var shape: CollisionShape3D = null
			for c in child.get_children():
				if c is CollisionShape3D: shape = c
			if shape == null or not (shape.shape is BoxShape3D): continue
			var size: Vector3 = (shape.shape as BoxShape3D).size
			var p: Vector3 = child.global_position
			boxes.append([child.name, p.x - size.x * 0.5, p.x + size.x * 0.5, p.z - size.z * 0.5, p.z + size.z * 0.5])
	var overlaps := 0
	for i in boxes.size():
		for j in range(i + 1, boxes.size()):
			var a: Array = boxes[i]
			var b: Array = boxes[j]
			var ox: float = minf(a[2], b[2]) - maxf(a[1], b[1])
			var oz: float = minf(a[4], b[4]) - maxf(a[3], b[3])
			if ox > 0.05 and oz > 0.05:
				overlaps += 1
				if overlaps <= 8:
					print("PROBE overlap %s / %s ox=%.2f oz=%.2f" % [a[0], b[0], ox, oz])
	print("PROBE colliders ", boxes.size(), " overlaps ", overlaps)

	probe.call("ReleaseAudioManagerResources")
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.free()
	quit(0)
