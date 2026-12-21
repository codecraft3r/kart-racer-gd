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
	VERTEX.z = trail_shape.z - dist * (.60 + energy * 3.85);
}

void fragment() {
	float tail = 1.0 - UV.y;
	float span = mix(.18, .90, tail);
	float x = abs(UV.x * 2.0 - 1.0);
	float edge = 1.0 - smoothstep(span * .18, span, x);
	float core = 1.0 - smoothstep(0.0, span * .27, x);
	ALBEDO = mix(trail.rgb, vec3(.98, .93, .81), core * (.14 + .33 * trail_shape.y));
	ALPHA = trail.a * edge * pow(tail, .82) * smoothstep(0.0, .18, UV.y);
}
