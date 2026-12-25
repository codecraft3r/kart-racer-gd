shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, blend_mix;

uniform vec4 smoke : source_color = vec4(0.74, 0.76, 0.78, 0.28);
uniform float heat = 0.0;

void fragment() {
	// Cheap procedural breakup so the puff reads as dust, not a plastic orb.
	float n = fract(sin(dot(floor(UV * vec2(12.0, 7.0)), vec2(12.9898, 78.233))) * 43758.5453);
	float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
	float body = smoothstep(0.0, 0.85, facing);
	float soft = mix(0.72, 1.0, n);
	vec3 cool = smoke.rgb;
	vec3 warm = mix(smoke.rgb, vec3(0.98, 0.84, 0.55), 0.35);
	ALBEDO = mix(cool, warm, clamp(heat, 0.0, 1.0) * 0.35);
	// COLOR.a carries the particle lifetime fade from the CPU color ramp.
	ALPHA = smoke.a * body * soft * COLOR.a;
}
