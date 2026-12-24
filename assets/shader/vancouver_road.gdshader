shader_type spatial;
render_mode specular_disabled;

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
	vec3 pools = texture(street_light_map, (world_pos.xz - map_bounds.xy) * map_bounds.z).rgb;

	// Two worn tire bands per direction keep the carriageway dry and matte.
	float tracks = min(abs(abs(across) - half_width * .50), abs(abs(across) - half_width * .18));
	float track_mask = 1.0 - smoothstep(.16, .58, tracks);
	float wear = track_mask * (road_class <= 2 ? .24 : .18) + .03;
	float polish = clamp(1.0 - wear, .72, 1.0);

	// Regional arterial grid gets the strongest cyan/magenta kerb accent.
	// Residential streets keep a quieter cool line so the palette stays selective.
	float major = road_class <= 2 ? 1.0 : (road_class == 3 ? .52 : .20);
	vec3 neon = mix(vec3(.020,.64,.88), vec3(.90,.05,.30), step(0.0, across));
	float kerb = 1.0 / (1.0 + edge * (.82 + edge * .30));
	float accent_gate = 0.38 + 0.52 * smoothstep(0.0, .62, abs(across) / half_width);
	vec3 base_wat = vec3(.070, .090, .18);
	vec3 bounce = neon * kerb * major * accent_gate * 1.05 + pools * .60 + base_wat * .34;
	float shade = texture(street_light_map, (world_pos.xz - map_bounds.xy) * map_bounds.z).a * top;

	// Painted centre dashes and subtle arterial lane lines, in reflection space.
	float dash = step(.38, fract(along * .082 + float(road_class) * .17));
	float centre_line = 1.0 - smoothstep(.035, .075, abs(across));
	float centre_paint = centre_line * (oneway ? 0.0 : (road_class <= 2 ? mix(.34, .92, dash) : .24));
	float lane_line = 1.0 - smoothstep(.025, .060, abs(abs(across) - half_width * .52));
	lane_line *= road_class <= 2 ? 1.0 : 0.0;
	vec3 paint_colour = road_class == 1 ? vec3(.92, .62, .24) : vec3(.74, .80, .90);

	vec3 reflected = wet_surface(world_pos, world_pos - CAMERA_POSITION_WORLD, bounce, shade, polish);
	vec3 paint = (paint_colour * centre_paint * .46 + vec3(.74, .82, .94) * lane_line * .24) * top;
	vec3 street = pools * (.075 + .035 * (1.0 - daylight));
	// Darker/cooler road base with subtle fake top/side value separation.
	vec3 world_n = normalize((mat3(INV_VIEW_MATRIX) * NORMAL));
	float fake_form = clamp(dot(world_n, normalize(vec3(0.18, 1.0, 0.10))), 0.0, 1.0);
	float form = mix(0.90, 1.0, mix(top, fake_form, 0.35));
	ALBEDO = vec3(.058, .068, .118) * mix(1.0, .82, wear) * (1.0 - shade * .46) * form;
	SPECULAR = 0.0;
	ROUGHNESS = 1.0;
	vec3 kerb_glow = neon * kerb * major * accent_gate * (.085 + .065 * (1.0 - daylight));
	EMISSION = min((reflected + paint + street + kerb_glow) * top, vec3(1.7));
}

