shader_type spatial;
render_mode unshaded, cull_disabled;

#include "res://assets/shader/daylight.gdshaderinc"
#include "res://assets/shader/surface_detail.gdshaderinc"
uniform vec3 base_color : source_color = vec3(0.18, 0.22, 0.32);
uniform vec3 accent_color : source_color = vec3(0.27, 0.29, 0.40);
uniform float variation = 0.38;
uniform float wetness = 0.16;
uniform float paving = 1.0;
uniform float inlay = 1.0;
uniform int atmosphere = 0;

varying vec3 world_pos;

float hash12(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise2(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash12(i), hash12(i + vec2(1.0, 0.0)), f.x),
		mix(hash12(i + vec2(0.0, 1.0)), hash12(i + vec2(1.0, 1.0)), f.x), f.y);
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = world_pos.xz;
	float broad = noise2(p * 0.035);
	float grain = noise2(p * 0.19 + vec2(broad * 2.0));
	float weather = noise2(p * 0.085 + vec2(4.2, 1.7));
	vec3 natural = mix(base_color, accent_color,
		clamp(variation * (0.24 + 0.66 * broad) + 0.12 * grain, 0.0, 1.0));
	vec3 col = natural;

	// Timber piers carry their own board seams, with no concrete joints.
	if (paving > 0.01 && inlay > 0.01) {
		// World-space sidewalk slabs: generous 3.6 m modules, fine dark joints
		// and restrained per-slab variation. Fine joints fade with distance so
		// the aerial and chase views never turn into moire.
		float dist = distance(CAMERA_POSITION_WORLD, world_pos);
		float close = 1.0 - smoothstep(68.0, 175.0, dist);
		vec2 tiled = p / 3.6;
		vec2 cell = floor(tiled);
		vec2 f = fract(tiled) - vec2(0.5);
		float tile_var = hash12(cell + vec2(2.1, 7.3));
		float grout = smoothstep(0.468, 0.497, max(abs(f.x), abs(f.y)));
		vec3 slab = mix(base_color, accent_color,
			clamp(variation * (0.18 + 0.48 * broad) + 0.14 * grain + 0.13 * (tile_var - 0.5), 0.0, 1.0));
		slab *= 0.93 + 0.12 * tile_var;
		slab *= 1.0 - grout * (0.18 + 0.07 * tile_var) * close;
		vec3 calm = mix(base_color, accent_color, 0.40) * (0.86 + 0.10 * broad);
		slab = mix(calm, slab, close);
		col = mix(natural, slab, paving);

		// Sparse inlaid neon boulevard bands echo the road-edge language.
		vec2 q = p / 28.8;
		vec2 qf = abs(fract(q) - 0.5);
		float band = max(1.0 - smoothstep(0.008, 0.024, abs(qf.x - 0.5) * 2.48),
			1.0 - smoothstep(0.008, 0.024, abs(qf.y - 0.5) * 2.48));
		vec3 band_colour = mix(vec3(0.05, 0.54, 0.64), vec3(0.55, 0.055, 0.32),
			step(0.5, fract(q.x + q.y)));
		col += band_colour * band * 0.14 * inlay * close;
	}

	vec4 stone = sample_surface(p);
	float wet = smoothstep(.62, .94, weather);
	float film = (atmosphere == 2 ? .67 + .33 * wet : wet * wetness) * paving;
	vec2 slope = (stone.rg - .5) * mix(.29, .054, film);
	vec3 normal = normalize(vec3(slope.x, 1., slope.y));
	vec3 eye = normalize(CAMERA_POSITION_WORLD - world_pos);
	float spec = .025 + .42 * grazing(dot(normal, eye));
	col *= mix(stone.a, 1., film * .55) * (1. - film * .24);
	col *= 1. + dot(slope, key_direction_world().xz) * .48;
	col += sky_light(reflect(-eye, normal)) * spec * film * (.83 - .48 * stone.b);
	col += accent_color * wet * wetness * (0.25 + 0.55 * broad);
	float daylight = atmosphere == 0 ? 1.0 : (atmosphere == 3 ? 0.76 : 0.62);
	col *= daylight;
	if (atmosphere == 3)
		col *= vec3(1.04, 0.80, 0.86);
	// Two short, painted pools of doorway light on the opening block.
	vec2 delta = p - vec2(-40.38, -342.51);
	vec2 block = vec2(delta.x - delta.y, delta.x + delta.y) * 0.707107;
	vec2 cafe = (block - vec2(21.0, 14.7)) * vec2(0.17, 0.26);
	vec2 hotel = (block - vec2(46.0, -17.0)) * vec2(0.16, 0.20);
	float spill = 1.0 - smoothstep(0.0, 1.0, min(dot(cafe, cafe), dot(hotel, hotel)));
	col += vec3(0.43, 0.21, 0.067) * spill * paving * (0.72 + wet * broad);
	ALBEDO = col;
}
