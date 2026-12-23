shader_type spatial;
render_mode unshaded, cull_disabled;

// 0 = reduced motion (frozen), 1 = full idle motion.
uniform float motion = 1.0;
uniform float sway_amount = 0.018;
uniform float breathe_amount = 0.010;

void vertex() {
	// PromenadeCrowd writes UV.x = height fraction (0 at the soles) and
	// UV.y = pair phase. MODEL_MATRIX origin keeps each instance deterministic.
	vec3 origin = MODEL_MATRIX[3].xyz;
	float height = clamp(UV.x, 0.0, 1.0);

	// Feet stay planted: no motion at the ground, easing in up the body.
	float weight = height * height;
	float phase = UV.y * 6.2831853 + dot(origin.xz, vec2(0.37, 0.53));
	float breath = sin(TIME * 1.35 + phase);
	float sway = sin(TIME * 0.47 + phase * 0.73);
	float drift = cos(TIME * 0.31 + phase * 1.31);

	VERTEX.y += motion * weight * breath * breathe_amount;
	VERTEX.x += motion * weight * sway * sway_amount;
	VERTEX.z += motion * weight * drift * sway_amount * 0.6;
}

void fragment() {
	// Same vertex-colour read as the old unshaded signal material.
	ALBEDO = COLOR.rgb;
}
