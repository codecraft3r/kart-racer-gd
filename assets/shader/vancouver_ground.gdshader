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
	vec3 cool = mix(vec3(.12, .15, .27), vec3(.23, .24, .39), variation * .72 + micro * .12);
	vec3 warm = vec3(.31, .21, .30);
	vec3 tile = mix(cool, warm, step(.87, variation) * .45 + step(.94, variation) * .5);
	tile *= 1.0 - grout * .34;

	// Restrained inlaid boulevard bands every eight tiles, matching the kerb accent.
	vec2 inlay = abs(fract(world_pos.xz / 24.8) - .5);
	float band = max(1.0 - smoothstep(.008, .024, abs(inlay.x - .5) * 2.48),
	                 1.0 - smoothstep(.008, .024, abs(inlay.y - .5) * 2.48));
	vec3 edge = mix(vec3(.05,.54,.64), vec3(.55,.055,.32), step(.5, fract(world_pos.x / 24.8 + world_pos.z / 24.8)));
	tile += edge * band * .22;

	float wet = .5 + .5 * sin(world_pos.x * .21 + sin(world_pos.z * .13) * 2.2);
	tile += vec3(.045, .070, .14) * smoothstep(.62, .95, wet) * (1.0 - grout);
	ALBEDO = tile;
}

