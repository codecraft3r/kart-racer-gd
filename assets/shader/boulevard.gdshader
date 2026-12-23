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
	vec3 neon = mix(vec3(.028,.75,.99), vec3(1.,.036,.27), step(0.,across));
	float line = 1. - smoothstep(.026, .032 + max(.01, fwidth(edge)), abs(edge - .2));
	float curb = 1. / (1. + edge * (.55 + edge * .23));
	vec4 pools = texture(street_light_map, (world_pos.xz - map_bounds.xy) * map_bounds.z);
	float tracks = abs(abs(across) - (runs_x ? slab_size.y : slab_size.x) * .19);
	float polish = junction ? .93 : 1. - .18 * smoothstep(.22, .49, tracks);
	vec3 bounce = neon * curb * .98 + pools.rgb * .43;
	float shade = pools.a * top;
	ALBEDO = vec3(.068,.070,.138) * (1. - shade * .55);
	SPECULAR = 0.;
	ROUGHNESS = 1.;
	EMISSION = (wet_surface(world_pos, world_pos - CAMERA_POSITION_WORLD, bounce, shade, polish)
		+ neon * (curb * .095 + line * .54) + pools.rgb * .045) * top;
}
