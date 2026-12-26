shader_type spatial;
#include "res://assets/shader/surface_detail.gdshaderinc"

void fragment() {
	vec4 bark = sample_surface(UV);
	vec3 up = normalize(mat3(VIEW_MATRIX) * MODEL_MATRIX[1].xyz);
	vec3 around = cross(NORMAL, up);
	vec2 slope = (bark.rg - .5) * .63;
	NORMAL = normalize(NORMAL + around * slope.x + up * slope.y);
	ALBEDO = vec3(.07, .03, .09) * bark.a;
	ROUGHNESS = .78 + .22 * bark.b;
	AO = min(1., bark.a);
	EMISSION = vec3(.22, .06, .10) * .28 * bark.a;
}
