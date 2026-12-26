shader_type spatial;
render_mode unshaded, cull_disabled;

#include "res://assets/shader/surface_detail.gdshaderinc"
uniform float atmosphere = 1.0;
varying vec3 world_pos;

float hash21(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// World-space terrazzo slabs: continuous under every procedural street and
	// following the island outline without a huge texture.
	vec2 tiled = world_pos.xz / 4.9;
	vec2 cell = floor(tiled);
	vec2 f = fract(tiled) - vec2(.5);
	float variation = hash21(cell);
	float grout = smoothstep(.468, .498, max(abs(f.x), abs(f.y)));
	float micro = .5 + .5 * sin(world_pos.x * 1.12 + world_pos.z * .46) * sin(world_pos.z * 1.38);
	vec3 base = vec3(.165, .185, .305);
	vec3 cool = mix(base, vec3(.205, .215, .345), variation * .35 + micro * .08);
	vec3 warm = vec3(.255, .205, .285);
	vec3 tile = mix(cool, warm, step(.90, variation) * .18 + step(.96, variation) * .16);
	tile *= 1.0 - grout * .14;

	// Restrained inlaid boulevard bands every ~25m, matching the kerb accent.
	vec2 inlay = abs(fract(world_pos.xz / 24.8) - .5);
	float band = max(1.0 - smoothstep(.008, .024, abs(inlay.x - .5) * 2.48),
	                 1.0 - smoothstep(.008, .024, abs(inlay.y - .5) * 2.48));
	vec3 edge = mix(vec3(.05,.54,.64), vec3(.55,.055,.32), step(.5, fract(world_pos.x / 24.8 + world_pos.z / 24.8)));
	tile += edge * band * .18;

	// Fade fine tile variation toward a calm base at chase distance to avoid moire.
	vec3 camera_pos = (INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float dist = distance(camera_pos, world_pos);
	float far_fade = smoothstep(55.0, 150.0, dist);
	vec3 calm = vec3(.178, .196, .318);
	tile = mix(tile, calm, far_fade * 0.72);

	float wet = .5 + .5 * sin(world_pos.x * .21 + sin(world_pos.z * .13) * 2.2);
	tile += vec3(.038, .060, .12) * smoothstep(.62, .95, wet) * (1.0 - grout) * (1.0 - far_fade * 0.35);
	ALBEDO = tile * sample_surface(world_pos.xz).a;
}

