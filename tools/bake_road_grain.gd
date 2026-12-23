extends SceneTree

# Offline material data, linear RGB. Red is pooled water, green is roughness
# variation, blue is asphalt aggregate. Generate every mip for fast approaches.
const SIZE := 512

func _initialize() -> void:
	call_deferred("_bake")

func _bake() -> void:
	var noise := FastNoiseLite.new()
	noise.seed = 7411
	noise.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	noise.frequency = 0.018
	noise.fractal_octaves = 5
	noise.fractal_gain = 0.6
	noise.domain_warp_enabled = true
	noise.domain_warp_amplitude = 12
	noise.domain_warp_frequency = 0.033
	var water := noise.get_seamless_image(SIZE, SIZE, false, false, 0.22)
	noise.domain_warp_enabled = false
	noise.frequency = 0.122
	noise.fractal_octaves = 3
	var rough := noise.get_seamless_image(SIZE, SIZE, false, false, 0.18)
	var grain := Image.create(SIZE, SIZE, false, Image.FORMAT_RGB8)
	var random := RandomNumberGenerator.new()
	random.seed = 1241
	for x in SIZE:
		for y in SIZE:
			grain.set_pixel(x, y, Color(water.get_pixel(x, y).r, rough.get_pixel(x, y).r, random.randf()))
	grain.generate_mipmaps()
	var result := ResourceSaver.save(ImageTexture.create_from_image(grain),
		"res://assets/shader/road_grain.res", ResourceSaver.FLAG_COMPRESS)
	print("Road grain: ", error_string(result))
	quit(result)
