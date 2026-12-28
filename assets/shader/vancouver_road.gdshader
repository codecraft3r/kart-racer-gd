shader_type spatial;
#include "res://assets/shader/radio.gdshaderinc"
#include "res://assets/shader/wet_surface.gdshaderinc"

uniform sampler2D street_light_map : filter_linear_mipmap, repeat_disable;
uniform vec3 map_bounds;

varying vec3 world_pos;
varying vec2 road_uv;
varying vec2 road_meta;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	road_uv = UV;
	road_meta = UV2;
}

void fragment() {
	float top = smoothstep(.5, .9, (mat3(INV_VIEW_MATRIX) * NORMAL).y);
	float across = road_uv.x;
	float along = road_uv.y;
	float half_width = max(.5, road_meta.x);
	int packed = int(road_meta.y + .5);
	int road_class = packed % 10;
	bool oneway = packed >= 10;
	float edge = max(0.0, half_width - abs(across));
	vec4 light_map = texture(street_light_map, (world_pos.xz - map_bounds.xy) * map_bounds.z);
	vec3 pools = light_map.rgb;
	float sweep = radio_sweep(world_pos.z + world_pos.x * .15);
	float drive = radio_scurve(clamp(ptx_wave.w * .7 + ptx_wave.y * .45, 0., 1.));
	float travel = 1.0 + sweep * (.25 + .55 * drive);

	// Two worn tire bands per direction keep the carriageway dry and matte.
	float tracks = min(abs(abs(across) - half_width * .50), abs(abs(across) - half_width * .18));
	float track_mask = 1.0 - smoothstep(.16, .58, tracks);
	float wear = track_mask * (road_class <= 2 ? .24 : .18) + .03;
	float polish = clamp(1.0 - wear, .72, 1.0);

	// Regional arterial grid gets the strongest cyan/magenta kerb accent.
	// Residential streets keep a quieter cool line so the palette stays selective.
	float major = road_class <= 2 ? 1.0 : (road_class == 3 ? .58 : .24);
	vec3 neon = mix(vec3(.025,.74,.98), vec3(1.0,.036,.27), step(0.0, across));
	float kerb = 1.0 / (1.0 + edge * (.75 + edge * .28));
	float accent_gate = 0.42 + 0.58 * smoothstep(0.0, .62, abs(across) / half_width);
	vec3 base_wat = vec3(.095, .115, .24);
	vec3 bounce = neon * kerb * major * accent_gate * (0.90 + .12 * sweep * drive) + pools * (.55 * travel) + base_wat * .52;
	float shade = light_map.a * top;

	// Painted centre dashes and subtle arterial lane lines, in reflection space.
	float dash = step(.38, fract(along * .082 + float(road_class) * .17));
	float centre_line = 1.0 - smoothstep(.035, .075, abs(across));
	float centre_paint = centre_line * (oneway ? 0.0 : (road_class <= 2 ? mix(.38, 1.0, dash) : .28));
	float lane_line = 1.0 - smoothstep(.025, .060, abs(abs(across) - half_width * .52));
	lane_line *= road_class <= 2 ? 1.0 : 0.0;
	vec3 paint_colour = road_class == 1 ? vec3(1.0, .68, .22) : vec3(.82, .86, .95);

	vec4 finish;
	vec3 reflected = wet_surface(world_pos, world_pos - CAMERA_POSITION_WORLD, bounce, shade, polish, 1., finish);
	vec3 paint = (paint_colour * centre_paint * .58 + vec3(.82, .88, 1.0) * lane_line * .32) * top;
	vec3 street = pools * (.10 + .055 * (1.0 - daylight)) * travel;
	ALBEDO = vec3(.085, .092, .172) * mix(1.0, .82, wear) * (1.0 - shade * .42);
	NORMAL = ground_normal(NORMAL, mat3(VIEW_MATRIX), finish.xy, .36 * top);
	ROUGHNESS = finish.z;
	SPECULAR = mix(.24, .13, finish.z);
	AO = finish.w;
	vec3 kerb_glow = neon * kerb * major * accent_gate * (.07 + .055 * (1.0 - daylight)) * (1.0 + .18 * sweep * drive);
	street += pools * ptx_tint.rgb * (.10 * ptx_music.w + .08 * ptx_music.x) * travel;
	reflected *= 1. + ptx_tint.rgb * (.18 * ptx_music.z + .11 * ptx_wave.z + sweep * (.08 + .14 * drive));
	vec2 gcell = floor(world_pos.xz * vec2(1.7, 1.7));
	float rnd = fract(sin(dot(gcell, vec2(127.1, 311.7))) * 43758.5453);
	float glint_gate = smoothstep(.20, .80, fract(rnd * 3.7 + ptx_wave.x * .65));
	float glint = step(.994 - .007 * clamp(ptx_music.z, 0., 1.), rnd) * glint_gate;
	glint *= ptx_music.z * top * (1.0 - shade * .55) * (1.0 - track_mask * .65) * (.35 + .65 * drive);
	vec3 glints = (mix(neon, vec3(.92, .96, 1.0), .45) * .45 + ptx_tint.rgb * .35) * glint * .16;
	EMISSION = min((reflected + paint + street + kerb_glow + glints) * top, vec3(1.65));
}

