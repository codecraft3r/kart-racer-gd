shader_type spatial;
render_mode unshaded, cull_disabled;

// Low-poly street-tree canopy for OpenCities Vancouver tree instances.
uniform int atmosphere = 0;
uniform vec3 sun_direction = vec3(0.28, 0.78, 0.56);

varying vec3 world_normal;

void vertex() {
	world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
	vec3 n = normalize(world_normal);
	float daylight = atmosphere == 0 ? 1.0 : (atmosphere == 3 ? 0.22 : 0.08);
	float night = atmosphere == 0 ? 0.52 : 0.94;
	vec3 sun_colour = atmosphere == 0 ? vec3(1.0, 0.68, 0.52) :
		(atmosphere == 1 ? vec3(0.29, 0.34, 0.74) :
		(atmosphere == 2 ? vec3(0.22, 0.31, 0.46) : vec3(0.84, 0.21, 0.25)));
	vec3 ambient = atmosphere == 0 ? vec3(0.55, 0.54, 0.70) :
		(atmosphere == 1 ? vec3(0.24, 0.27, 0.52) :
		(atmosphere == 2 ? vec3(0.25, 0.31, 0.47) : vec3(0.43, 0.22, 0.34)));
	float sun = max(dot(n, normalize(sun_direction)), 0.0);
	vec3 base = COLOR.rgb;
	vec3 lit = base * (ambient * (0.72 + 0.28 * n.y) + sun_colour * sun * (0.55 * daylight + 0.10));
	lit += base * vec3(0.55, 0.36, 0.19) * night * 0.13;
	ALBEDO = clamp(lit, vec3(0.0), vec3(1.4));
}
