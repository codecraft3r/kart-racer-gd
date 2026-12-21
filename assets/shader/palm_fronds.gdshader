shader_type spatial;
render_mode cull_disabled, specular_disabled;

uniform float wind_strength = 1.0;

void vertex() {
	// Local UV follows the frond from its stem to its tip. The trunks stay
	// anchored and the tapered motion never changes collision or lighting cost.
	float tip = UV.x * UV.x;
	vec3 origin = MODEL_MATRIX[3].xyz;
	float time = TIME * 1.4 + dot(origin.xz, vec2(.11, .17));
	float gust = sin(time) + .27 * sin(time * 1.87 + UV.x * 2.6);
	float deflect = wind_strength * tip * gust;
	VERTEX.xz += deflect * vec2(.14, .08);
	VERTEX.y += deflect * .11;
}

void fragment() {
	ALBEDO = COLOR.rgb * vec3(.73, .87, .72);
	ROUGHNESS = .96;
	EMISSION = COLOR.rgb * vec3(.058, .045, .037);
}
