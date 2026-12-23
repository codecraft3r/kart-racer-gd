shader_type spatial;
render_mode world_vertex_coords, specular_disabled;

#include "res://assets/shader/wet_surface.gdshaderinc"

uniform float half_width = 8.0;
varying vec3 road;

void vertex() {
	road = VERTEX;
}

void fragment() {
	float edge = max(0., half_width - abs(road.x));
	vec3 neon = mix(vec3(.04, .86, 1.), vec3(1., .05, .34), step(0., road.x));
	float stripe = 1. - smoothstep(.037, .042 + max(.01, fwidth(road.x)), abs(edge - .19));
	float glow = 1. / (1. + edge * (.66 + edge * .14));
	float panel = abs(fract(road.y / 4.) - .5);
	float lamp = smoothstep(.34,.49,panel) * (1. - smoothstep(.08,.34,fwidth(road.y)));
	vec3 bounce = neon * glow * .90 + vec3(1., .38, .06) * lamp * glow * .37;
	float grooves = abs(abs(fract(road.x / 3.2) - .5) * 3.2 - .90);
	float polish = 1. - .22 * smoothstep(.13, .26, grooves);
	EMISSION = wet_surface(road, road - CAMERA_POSITION_WORLD, bounce, 0., polish) + neon * (stripe * .9 + glow * .10);
	ALBEDO = vec3(.041, .053, .106);
	SPECULAR = 0.;
	ROUGHNESS = 1.;
}
