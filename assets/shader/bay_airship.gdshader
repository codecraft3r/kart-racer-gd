shader_type spatial;
render_mode unshaded, cull_disabled;

// 0 = reduced motion (frozen), 1 = full idle motion.
uniform float motion = 1.0;
uniform float hover_height = 0.30;
uniform float hover_speed = 0.27;
uniform float roll_amount = 0.045;
uniform float roll_speed = 0.21;
uniform float prop_speed = 9.0;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float phase = dot(origin.xz, vec2(0.13, 0.21));

	// Slow buoyant hover plus a gentle roll about the long (X) axis.
	float hover = sin(TIME * hover_speed + phase) * hover_height;
	float roll = sin(TIME * roll_speed + phase * 1.3) * roll_amount;
	float c = cos(roll);
	float s = sin(roll);
	mat3 hull = mat3(vec3(1.0, 0.0, 0.0), vec3(0.0, c, s), vec3(0.0, -s, c));
	vec3 moved = hull * VERTEX;
	moved.y += hover;

	// UV.x == 1 marks propeller vertices (see BayAirship.AddPropeller).
	// CUSTOM0.xyz is the hub, .w a per-prop phase; spin the blades around Z.
	if (UV.x > 0.5) {
		vec3 hub = hull * CUSTOM0.xyz;
		hub.y += hover;
		float spin = TIME * prop_speed + CUSTOM0.w + phase;
		float cs = cos(spin);
		float sn = sin(spin);
		vec2 blade = moved.xy - hub.xy;
		moved.xy = hub.xy + vec2(cs * blade.x - sn * blade.y, sn * blade.x + cs * blade.y);
	}

	VERTEX = mix(VERTEX, moved, motion);
}

void fragment() {
	// Same vertex-colour read as the old unshaded signal material.
	ALBEDO = COLOR.rgb;
}
