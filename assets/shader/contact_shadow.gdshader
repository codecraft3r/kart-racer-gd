shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, blend_mix, shadows_disabled, specular_disabled;

uniform vec4 shadow_color : source_color = vec4(0.02, 0.025, 0.05, 0.38);
uniform float inner = 0.18;
uniform float outer = 0.98;

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float d = length(p);
	// Smooth radial falloff: soft center, no hard rim, no giant blob.
	float a = 1.0 - smoothstep(inner, outer, d);
	a *= a;
	// Flatten the very center slightly so it reads as contact, not a decal.
	a *= mix(0.78, 1.0, smoothstep(0.0, 0.45, d));
	ALBEDO = shadow_color.rgb;
	ALPHA = shadow_color.a * clamp(a, 0.0, 1.0);
}
