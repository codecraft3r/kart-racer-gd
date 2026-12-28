// Linear Matsynth data. RG points along increasing U,V, B varies roughness.
// A carries neutral luminance modulated by horizon AO (0.75 = neutral).
uniform sampler2D surface_detail : repeat_enable, filter_linear_mipmap;
uniform float surface_scale = 1.;

vec4 sample_surface(vec2 metres) {
	vec4 detail = texture(surface_detail, metres * surface_scale);
	detail.a *= 1.33333333;
	return detail;
}

vec3 ground_normal(vec3 original, mat3 world_to_view, vec2 packed_xy, float strength) {
	vec2 slope = (packed_xy * 2. - 1.) * strength;
	return normalize(original + world_to_view * vec3(slope.x, 0., slope.y));
}
