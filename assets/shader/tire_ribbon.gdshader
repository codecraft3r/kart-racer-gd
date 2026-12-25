shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;

uniform vec4 trail : source_color = vec4(.2, .8, 1.0, 0.0);
uniform vec4 trail_shape; // intensity, flare, rear wheel z, half track

void vertex() {
	float energy = trail_shape.x;
	float boost = trail_shape.y;
	float side = UV2.x;
	float dist = UV.y;
	VERTEX.x += side * (trail_shape.w + dist * dist * (.05 + boost * .08));
	VERTEX.y += dist * boost * .032;
	VERTEX.z = trail_shape.z - dist * (.68 + energy * 4.10);
}

void fragment() {
	float tail = 1.0 - UV.y;
	float span = mix(.16, .96, tail);
	float x = abs(UV.x * 2.0 - 1.0);
	float edge = 1.0 - smoothstep(span * .16, span, x);
	float core = 1.0 - smoothstep(0.0, span * .30, x);
	// Subtle breakup keeps the ribbon readable as kicked-up grit, not a laser bar.
	float grit = fract(sin(dot(floor(vec2(UV.x * 14.0, UV.y * 10.0)), vec2(19.31, 73.17))) * 28411.13);
	float breakup = mix(0.82, 1.0, grit) * (0.88 + 0.12 * smoothstep(0.35, 0.0, abs(fract(UV.y * 18.0) - 0.5)));
	vec3 hot = mix(trail.rgb, vec3(.98, .93, .81), core * (.18 + .40 * trail_shape.y));
	ALBEDO = hot;
	ALPHA = trail.a * edge * pow(tail, .78) * smoothstep(0.0, .16, UV.y) * breakup;
}
