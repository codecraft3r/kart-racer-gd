shader_type spatial;
render_mode specular_disabled;

uniform vec4 stone : source_color = vec4(0.58, 0.44, 0.53, 1.0);
uniform vec4 inlay : source_color = vec4(0.28, 0.32, 0.38, 1.0);
uniform vec4 lamp : source_color = vec4(0.20, 0.79, 0.83, 1.0);
uniform float rainfall : hint_range(0., 1.) = 0.0;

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

	// Rain darkens porous stone and deepens joints; lamp/inlay read richer.
	float damp = rainfall * (0.55 + 0.45 * (1.0 - variation * 0.35));
	float wet_dark = mix(1.0, 0.74, damp);
	float joint_dark = mix(0.28, 0.44, damp);
	vec3 stone_wet = stone.rgb * (0.90 + 0.10 * variation - joint_dark * grout) * wet_dark;
	vec3 inlay_wet = mix(inlay.rgb, inlay.rgb * vec3(0.80, 0.88, 0.95), damp * 0.30);
	vec3 paved = mix(stone_wet, inlay_wet, trim * 0.72);

	// Subtle fake top/front/side value separation for flat pavers.
	vec3 world_n = normalize((mat3(INV_VIEW_MATRIX) * NORMAL));
	float fake_form = clamp(dot(world_n, normalize(vec3(0.18, 1.0, 0.10))), 0.0, 1.0);
	paved *= mix(0.92, 1.0, fake_form);

	// Subtle damp sheen in sheltered micro-lows (emission-only, no screen copy).
	float puddle = smoothstep(0.74, 0.94, variation);
	puddle *= (1.0 - grout) * (1.0 - trim);
	float sheen = damp * puddle * 0.012;

	ALBEDO = paved;
	ROUGHNESS = 1.0;
	EMISSION = lamp.rgb * stripe * mix(0.07, 0.13, damp) + vec3(0.08, 0.10, 0.14) * sheen;
}
