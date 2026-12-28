shader_type spatial;
render_mode cull_disabled, specular_disabled;
#include "res://assets/shader/daylight.gdshaderinc"

// 0 = reduced motion (frozen), 1 = full wind. DistantSkyline drives this.
uniform float wind_strength = 1.0;

void vertex() {
	// Local UV.x follows the frond from its stem (0) to its tip (1). Trunks
	// are a separate surface/material, so they stay rooted while the crown
	// moves; no extra geometry or CPU work is involved.
	float along = clamp(UV.x, 0.0, 1.0);
	float tip = along * along;
	vec3 origin = MODEL_MATRIX[3].xyz;
	float phase = dot(origin.xz, vec2(.11, .17));

	// Two slow, incommensurate gusts beat together for an irregular cadence,
	// with a faster ripple travelling out along each frond.
	float t = TIME * 1.15 + phase;
	float gust = sin(t) * .62 + sin(t * .43 + 1.7) * .38;
	float ripple = sin(t * 2.35 + along * 3.4 + phase);

	// The crown leans as a unit (small base weight), then each tip whips
	// further out. The trunk top stays covered by the frond stems.
	float lean = mix(.10, 1.0, tip);
	float deflect = wind_strength * lean * (gust * .78 + ripple * .22);
	VERTEX.xz += deflect * vec2(.16, .09);
	VERTEX.y += wind_strength * tip * (gust * .10 + ripple * .03);
}

void fragment() {
	ALBEDO = COLOR.rgb * vec3(.73, .87, .72);
	ROUGHNESS = .96;
	// A thin-sheet transmission approximation on the underside of a leaf.
	vec3 n = mat3(INV_VIEW_MATRIX) * NORMAL;
	float through = max(0., dot(-n, key_direction_world())) * (.42 + .58 * UV.x);
	EMISSION = COLOR.rgb * (vec3(.058, .045, .037) + sky_light(vec3(0.)) * through * .45);
}
