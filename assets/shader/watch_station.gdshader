shader_type spatial;
render_mode unshaded, cull_disabled;
#include "res://assets/shader/daylight.gdshaderinc"

#include "res://assets/shader/surface_detail.gdshaderinc"
uniform float motion = 1.;
varying float cloth;
varying vec3 local;

void vertex() {
	// Alpha is a material tag. The entire tower stays in the opaque batch.
	cloth = 1. - step(.75, COLOR.a);
	float free_edge = max(0., VERTEX.x - .035) * cloth;
	VERTEX.z += motion * free_edge * .105 * sin(TIME * 2.6 - VERTEX.x * 4. + MODEL_MATRIX[3].z);
	local = VERTEX;
}

void fragment() {
	vec3 light = sky_light(vec3(0.));
	float contact = .73 + .27 * smoothstep(.0, .65, local.y);
	vec3 paint = COLOR.rgb * contact * mix(vec3(1.), light, .22);
	if (cloth > .5) {
		// Use the actual fold normal. Thin-sheet forward scattering is
		// strongest where the key shines through the fabric toward the eye.
		vec3 n = normalize(cross(dFdx(VERTEX), dFdy(VERTEX)));
		vec3 key = mat3(VIEW_MATRIX) * key_direction_world();
		float transmitted = max(0., -dot(faceforward(n, -VIEW, n), key));
		float forward = max(0., dot(-VIEW, key));
		vec4 weave = sample_surface(local.xy);
		paint *= weave.a;
		paint += COLOR.rgb * light * transmitted * (.24 + .58 * forward) * (1.5 - weave.a * .5);
	}
	ALBEDO = paint;
}
