extends SceneTree

# Editor-time only. Pack one shared draw surface per coach. Individual modules
# carry the same shading tags but have local origins for tumbling after impact.
func _initialize() -> void:
	var payload: Variant = JSON.parse_string(FileAccess.get_file_as_string(OS.get_cmdline_user_args()[0]))
	if not payload is Array or payload.is_empty():
		push_error("No bodies supplied to the coachworks")
		quit(1)
		return
	for spec: Dictionary in payload:
		var mesh := _surface(spec.body, {0.044: PackedInt32Array(spec.distant)})
		mesh.resource_name = spec.name
		mesh.set_meta("paint", Color(spec.paint))
		mesh.set_meta("trim", Color(spec.trim))
		var a: Array = spec.axles
		mesh.set_meta("axles", Vector4(a[0], a[1], a[2], a[3]))
		mesh.set_meta("mount", _v3(spec.mount))
		mesh.set_meta("door_mount", Vector2(spec.door_mount[0], spec.door_mount[1]))
		for i in spec.parts.size():
			mesh.set_meta("pivot_%d" % (i + 1), _v3(spec.parts[i][0]))
			mesh.set_meta("part_%d" % (i + 1), _surface(spec.parts[i][1]))
		var path := OS.get_cmdline_user_args()[1].path_join("%s.res" % spec.name)
		if ResourceSaver.save(mesh, path, ResourceSaver.FLAG_COMPRESS) != OK:
			push_error("Could not bake %s" % path)
			quit(1)
			return
	quit(0)


func _v3(p: Array) -> Vector3:
	return Vector3(p[0], p[1], p[2])


func _surface(data: Array, lods := {}) -> ArrayMesh:
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = PackedFloat32Array(data[0]).to_byte_array().to_vector3_array()
	arrays[Mesh.ARRAY_NORMAL] = PackedFloat32Array(data[1]).to_byte_array().to_vector3_array()
	var colors := PackedColorArray()
	colors.resize(data[2].size())
	for i in colors.size():
		colors[i] = Color.hex(int(data[2][i]) * 256 + 255)
	arrays[Mesh.ARRAY_COLOR] = colors
	arrays[Mesh.ARRAY_TEX_UV] = PackedFloat32Array(data[3]).to_byte_array().to_vector2_array()
	arrays[Mesh.ARRAY_INDEX] = PackedInt32Array(data[4])
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays, [], lods)
	return mesh
