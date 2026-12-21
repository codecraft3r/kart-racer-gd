shader_type spatial;
render_mode specular_disabled;

uniform vec4 stone : source_color = vec4(0.58, 0.44, 0.53, 1.0);
uniform vec4 inlay : source_color = vec4(0.28, 0.32, 0.38, 1.0);
uniform vec4 lamp : source_color = vec4(0.20, 0.79, 0.83, 1.0);

varying vec2 local;
varying flat vec2 span;

void vertex() {
	// Each instance is one block or strip. Pattern dimensions are metres.
	span = vec2(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[2].xyz));
	local = (VERTEX.xz + vec2(0.5)) * span;
}

void fragment() {
	vec2 tile = local / 0.78;
	vec2 aa = fwidth(tile);
	vec2 seam = min(fract(tile), 1.0 - fract(tile));
	vec2 joint = 1.0 - smoothstep(vec2(0.016), vec2(0.016) + aa, seam);
	float grout = max(joint.x, joint.y) * (1.0 - smoothstep(0.18, 0.85, max(aa.x, aa.y)));
	float variation = fract(dot(floor(tile), vec2(0.381, 0.617)));

	vec2 setback = min(local, span - local);
	float edge = min(setback.x, setback.y);
	float edge_aa = max(fwidth(edge), 0.005);
	float trim = (1.0 - smoothstep(0.13, 0.13 + edge_aa, abs(edge - 0.48)));
	float stripe = 1.0 - smoothstep(0.023, 0.023 + edge_aa, abs(edge - 0.48));

	ALBEDO = mix(stone.rgb * (0.94 + 0.12 * variation - 0.28 * grout), inlay.rgb, trim * 0.8);
	ROUGHNESS = 1.0;
	EMISSION = lamp.rgb * stripe * 0.09;
}
