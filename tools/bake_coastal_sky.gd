extends SceneTree

# Bake the 360-degree cloud field once. A single texture read in the sky shader
# can then relight the same banks for sunset, midnight, storms and lockdown.
# godot --headless --path . --script res://tools/bake_coastal_sky.gd

const WIDTH := 3072
const HEIGHT := 640
const TAU_PER_TEXEL := TAU / WIDTH

func _initialize() -> void:
	var field := FastNoiseLite.new()
	field.seed = 746
	field.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	field.frequency = 1.0
	field.fractal_octaves = 6
	field.fractal_gain = 0.53
	field.fractal_lacunarity = 2.15
	var broad := FastNoiseLite.new()
	broad.seed = 5281
	broad.frequency = 1.0
	broad.fractal_octaves = 3

	# Sampling around a cylinder eliminates the panorama seam. Compress the
	# undersides towards the horizon, break them up into wind-swept tufts.
	var density := Image.create(WIDTH, HEIGHT, false, Image.FORMAT_L8)
	for x in WIDTH:
		var az := (x + 0.5) * TAU_PER_TEXEL
		var p := Vector2(cos(az), sin(az))
		for y in HEIGHT:
			var h := float(y) / HEIGHT
			var layer := log(1.0 + 8.0 * h) * 4.2
			var swirl := broad.get_noise_3d(p.x * 2.6, p.y * 2.6, layer * 0.45)
			var wisp := field.get_noise_3d(p.x * 6.0, p.y * 6.0, layer * 2.9 + swirl * 0.85)
			var bank := field.get_noise_3d(p.x * 3.5, p.y * 3.5, layer * 0.67)
			var tuft := field.get_noise_3d(p.x * 26.0, p.y * 26.0, layer * 5.1)
			var value := 0.5 + wisp * 0.54 + bank * 0.36 + tuft * 0.20
			density.set_pixel(x, y, Color(value, value, value))
	density.generate_mipmaps()
	var result := ResourceSaver.save(ImageTexture.create_from_image(density),
		"res://assets/shader/coastal_clouds.res", ResourceSaver.FLAG_COMPRESS)
	print("Cloud field bake: ", error_string(result))
	quit(result)
