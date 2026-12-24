shader_type spatial;
render_mode unshaded, cull_disabled;

uniform float atmosphere = 1.0;
varying vec3 world_pos;

float hash21(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// World-space terrazzo tiles: the paving stays continuous under every
	// procedural street and follows the island outline without a huge texture.
	vec2 tiled = world_pos.xz / 3.1;
	vec2 cell = floor(tiled);
	vec2 f = fract(tiled) - vec2(.5);
	float variation = hash21(cell);
	float grout = smoothstep(.455, .492, max(abs(f.x), abs(f.y)));
	float micro = .5 + .5 * sin(world_pos.x * 1.93 + world_pos.z * .77) * sin(world_pos.z * 2.41);
	vec3 cool = mix(vec3(.095, .125, .215), vec3(.175, .195, .315), variation * .72 + micro * .10);
	vec3 warm = vec3(.235, .175, .235);
	vec3 tile = mix(cool, warm, step(.87, variation) * .32 + step(.94, variation) * .34);
	tile *= 1.0 - grout * .30;

	// Restrained inlaid boulevard bands every eight tiles, matching the kerb accent.
	vec2 inlay = abs(fract(world_pos.xz / 24.8) - .5);
	float band = max(1.0 - smoothstep(.008, .024, abs(inlay.x - .5) * 2.48),
	                 1.0 - smoothstep(.008, .024, abs(inlay.y - .5) * 2.48));
	vec3 edge = mix(vec3(.04,.44,.54), vec3(.46,.06,.28), step(.5, fract(world_pos.x / 24.8 + world_pos.z / 24.8)));
	tile += edge * band * .14;

	// Subtle fake top/side value separation (stable, no lights).
	vec3 world_n = normalize((mat3(INV_VIEW_MATRIX) * NORMAL));
	float fake_form = clamp(dot(world_n, normalize(vec3(0.18, 1.0, 0.10))), 0.0, 1.0);
	tile *= mix(0.90, 1.0, fake_form);

	float wet = .5 + .5 * sin(world_pos.x * .21 + sin(world_pos.z * .13) * 2.2);
	tile += vec3(.032, .052, .10) * smoothstep(.68, .96, wet) * (1.0 - grout);
	ALBEDO = tile;
}

