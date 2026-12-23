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

	// Worn wheel/groove lanes stay drier and rougher than puddled asphalt.
	float grooves = abs(abs(fract(road.x / 3.2) - .5) * 3.2 - .90);
	float groove_mask = 1.0 - smoothstep(.10, .28, grooves);
	float shoulder = 1.0 - smoothstep(.20, 1.40, edge);
	float wear = groove_mask * .24 + shoulder * .03;
	float polish = clamp(1.0 - wear, .72, 1.0);

	vec3 bounce = neon * glow * .82 + vec3(1., .38, .06) * lamp * glow * .30;
	vec3 reflected = wet_surface(road, road - CAMERA_POSITION_WORLD, bounce, 0., polish);
	vec3 markings = neon * (stripe * .72 + glow * .085);
	float asphalt_var = texture(road_grain, road.xz * .09 + vec2(.02, .11)).g;
	vec3 base = vec3(.041, .053, .106) * (.94 + (asphalt_var - .5) * .10);
	base *= mix(1.0, .86, wear);

	EMISSION = min(reflected + markings, vec3(2.0));
	ALBEDO = base;
	SPECULAR = 0.;
	ROUGHNESS = 1.;
}
