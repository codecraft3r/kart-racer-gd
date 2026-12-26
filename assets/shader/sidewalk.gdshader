shader_type spatial;
#include "res://assets/shader/surface_detail.gdshaderinc"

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
	float wet_dark = mix(1.0, 0.72, damp);
	float joint_dark = mix(0.28, 0.46, damp);
	vec3 stone_wet = stone.rgb * (0.94 + 0.12 * variation - joint_dark * grout) * wet_dark;
	vec3 inlay_wet = mix(inlay.rgb, inlay.rgb * vec3(0.82, 0.90, 0.96), damp * 0.35);
	vec3 paved = mix(stone_wet, inlay_wet, trim * 0.82);

	// Subtle damp sheen in sheltered micro-lows (emission-only, no screen copy).
	float puddle = smoothstep(0.72, 0.93, variation);
	puddle *= (1.0 - grout) * (1.0 - trim);
	float sheen = damp * puddle * 0.018;

	vec4 slab = sample_surface(local);
	NORMAL = ground_normal(NORMAL, mat3(VIEW_MATRIX), slab.xy, mix(.24, .09, damp));
	ALBEDO = paved * mix(slab.a, 1., damp * .52);
	AO = min(1., slab.a) * (1. - .34 * grout);
	ROUGHNESS = clamp(.62 + .32 * slab.b + .18 * grout - damp * (.39 + .19 * puddle), .14, 1.);
	SPECULAR = .20;
	EMISSION = lamp.rgb * stripe * mix(0.09, 0.16, damp) + vec3(0.10, 0.12, 0.16) * sheen;
}
