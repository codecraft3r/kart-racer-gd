shader_type spatial;
render_mode specular_disabled;

#include "res://assets/shader/wet_surface.gdshaderinc"

uniform float intersection_surface = 0.0;
uniform sampler2D street_light_map : filter_linear_mipmap, repeat_disable;
uniform vec3 map_bounds;

varying vec3 world_pos;
varying vec2 slab_origin;
varying vec2 slab_size;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz;
	slab_origin = MODEL_MATRIX[3].xz;
	slab_size = vec2(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[2].xyz));
}

void fragment() {
	float top = smoothstep(.5, .9, (mat3(INV_VIEW_MATRIX) * NORMAL).y);
	vec2 rel = world_pos.xz - slab_origin;
	vec2 edges = max(vec2(0.), slab_size * .5 - abs(rel));
	bool junction = intersection_surface > .5;
	bool runs_x = slab_size.x >= slab_size.y;
	float across = runs_x ? rel.y : rel.x;
	float edge = runs_x ? edges.y : edges.x;
	if (junction) {
		edge = max(edges.x, edges.y);
		across = edges.x > edges.y ? rel.x : rel.y;
	}
	vec3 neon = mix(vec3(.024,.66,.90), vec3(.92,.05,.30), step(0.,across));
	float line = 1. - smoothstep(.026, .032 + max(.01, fwidth(edge)), abs(edge - .2));
	float curb = 1. / (1. + edge * (.62 + edge * .24));
	vec4 pools = texture(street_light_map, (world_pos.xz - map_bounds.xy) * map_bounds.z);

	// Dry tire lanes: two worn tracks displace water and stay matte/darker.
	float lane_width = (runs_x ? slab_size.y : slab_size.x);
	float track_center = lane_width * .19;
	float tracks = abs(abs(across) - track_center);
	float track_mask = 1.0 - smoothstep(.16, .58, tracks);
	// Subtle shoulder wear near curbs, but keep puddles readable in the middle.
	float shoulder = 1.0 - smoothstep(.15, 1.10, edge);
	float wear = junction ? (.04 + .05 * shoulder) : (track_mask * .22 + shoulder * .03);
	float polish = clamp(1.0 - wear, .74, 1.0);

	vec3 bounce = neon * curb * .72 + pools.rgb * .30;
	float shade = pools.a * top;
	// One aggregate sample in wet_surface already drives the grain; keep the
	// tarmac base analytic so this pass adds only the basin lookup.
	vec3 world_n = normalize((mat3(INV_VIEW_MATRIX) * NORMAL));
	float fake_form = clamp(dot(world_n, normalize(vec3(0.18, 1.0, 0.10))), 0.0, 1.0);
	float form = mix(0.90, 1.0, mix(top, fake_form, 0.35));
	vec3 base = vec3(.046, .052, .094);
	base *= 1.0 - shade * .54;
	// Tire rubber darkens the surface slightly; puddles remain in wet_surface.
	base *= mix(1.0, .86, wear);
	base *= form;

	ALBEDO = base;
	SPECULAR = 0.;
	ROUGHNESS = 1.;
	vec3 reflected = wet_surface(world_pos, world_pos - CAMERA_POSITION_WORLD, bounce, shade, polish);
	vec3 markings = neon * (curb * .065 + line * .36);
	vec3 street = pools.rgb * (.032 + .012 * (1.0 - daylight));
	EMISSION = min((reflected + markings + street) * top, vec3(1.7));
}
