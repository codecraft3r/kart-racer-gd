shader_type spatial;
render_mode unshaded, cull_disabled;

uniform float motion = 1.0;

void vertex() {
	// A broad lazy arc, with the wing beats smaller and offset by gull.
	float time = TIME * .13;
	vec3 flight = vec3(sin(time) * 8.0, sin(time * 2.0) * 1.15, cos(time) * 12.0);
	VERTEX += flight * motion;
	VERTEX.y += motion * UV.x * sin(TIME * 3.5 + UV.y) * .24;
}

void fragment() {
	ALBEDO = COLOR.rgb * (FRONT_FACING ? 1.0 : .68);
}
