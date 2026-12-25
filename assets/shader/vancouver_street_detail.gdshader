shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque;

uniform int atmosphere = 0;

varying vec4 v_color;

void vertex() {
	v_color = COLOR;
}

void fragment() {
	vec3 col = v_color.rgb;
	float daylight = atmosphere == 0 ? 1.0 : (atmosphere == 3 ? 0.78 : 0.68);
	if (atmosphere == 3) {
		col *= vec3(1.02, 0.86, 0.92);
	}
	ALBEDO = col * daylight;
}
