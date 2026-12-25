shader_type spatial;
render_mode unshaded;

// The batched cab shares one surface between its lamps, door numbers
// and roof sign. The source mesh is authored lengthwise along local X.
uniform vec3 sign_color : source_color = vec3(1.0, 0.78, 0.12);
uniform bool rival = false;
varying vec2 panel;
varying flat float roof;
varying float face;

void vertex() {
	roof = step(2.28, VERTEX.y);
	// Leave the front and the existing NEON CAB wordmark on the sides clear.
	face = -NORMAL.x;
	panel = vec2(VERTEX.z / 0.624 + 0.5, (VERTEX.y - 2.31) / 0.37);
	if (rival && roof > 0.5) {
		// Widen the top only, leaving the base and side rails in place.
		VERTEX.z *= 1.0 + 0.38 * smoothstep(0.60, 0.98, panel.y);
	}
}

void fragment() {
	vec3 ink = vec3(0.022, 0.026, 0.085);
	vec3 lamp = vec3(1.20, 1.30, 1.48);
	if (roof > 0.5) {
		float end = smoothstep(0.50, 0.82, face);
		float detail = 1.0 - smoothstep(0.08, 0.20, fwidth(panel.x));
		float stripe = step(0.12, panel.y) * (1.0 - step(0.74, panel.y));
		float checks = mod(floor(panel.x * 6.0) + floor((panel.y - 0.12) * 3.6), 2.0);
		float slashes = step(0.44, fract(panel.x * 3.0 - panel.y * 0.67));
		float mark = rival ? slashes : checks;
		vec3 board = mix(sign_color, ink, stripe * mark * end * detail);
		lamp = mix(board, vec3(1.0, 0.96, 0.82), smoothstep(0.72, 1.0, panel.y) * 0.62);
	}
	ALBEDO = lamp;
}
