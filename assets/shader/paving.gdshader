shader_type spatial;
#include "res://assets/shader/surface_detail.gdshaderinc"

uniform vec4 tint : source_color;
uniform float roughness = .8;
uniform float metallic = 0.;
varying vec2 ground;

void vertex() {
	ground = (MODEL_MATRIX * vec4(VERTEX, 1.)).xz;
}

void fragment() {
	vec4 slab = sample_surface(ground);
	float top = smoothstep(.5, .9, (mat3(INV_VIEW_MATRIX) * NORMAL).y);
	NORMAL = ground_normal(NORMAL, mat3(VIEW_MATRIX), slab.xy, .38 * top);
	ALBEDO = tint.rgb * mix(1., slab.a, top);
	ROUGHNESS = clamp(roughness + (slab.b - .5) * .36, .1, 1.);
	METALLIC = metallic;
	AO = min(1., slab.a);
}
