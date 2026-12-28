shader_type spatial;
#include "res://assets/shader/radio.gdshaderinc"
render_mode world_vertex_coords;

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
	float panel = abs(fract(road.z / 4.) - .5);
	float lamp = smoothstep(.34,.49,panel) * (1. - smoothstep(.08,.34,fwidth(road.z)));
	float sweep = radio_sweep(road.z);
	float drive = radio_scurve(clamp(ptx_wave.w * .65 + ptx_wave.y * .5, 0., 1.));
	float lamp_pulse = 1.0 + sweep * (.18 + .42 * drive) + ptx_music.x * .10 * drive;

	// Worn wheel/groove lanes stay drier and rougher than puddled asphalt.
	float grooves = abs(abs(fract(road.x / 3.2) - .5) * 3.2 - .90);
	float groove_mask = 1.0 - smoothstep(.10, .28, grooves);
	float shoulder = 1.0 - smoothstep(.20, 1.40, edge);
	float wear = groove_mask * .24 + shoulder * .03;
	float polish = clamp(1.0 - wear, .72, 1.0);

	vec3 bounce = neon * glow * (.82 + .10 * sweep * drive) + vec3(1., .38, .06) * lamp * glow * .30 * lamp_pulse;
	vec4 finish;
	vec3 reflected = wet_surface(road, road - CAMERA_POSITION_WORLD, bounce, 0., polish, 0., finish);
	vec3 markings = neon * (stripe * .72 + glow * .085);
	vec3 base = vec3(.041, .053, .106);
	base *= mix(1.0, .86, wear);

	vec2 gcell = floor(road.xz * vec2(2.8, 1.1));
	float rnd = fract(sin(dot(gcell, vec2(127.1, 311.7))) * 43758.5453);
	float glint_gate = smoothstep(.20, .80, fract(rnd * 4.3 + ptx_wave.x * .6 + road.z * .002));
	float glint = step(.994 - .007 * clamp(ptx_music.z, 0., 1.), rnd) * glint_gate;
	glint *= ptx_music.z * (1.0 - groove_mask * .75) * (.35 + .65 * drive);
	vec3 glints = (mix(neon, vec3(.92, .96, 1.0), .45) * .55 + ptx_tint.rgb * .35) * glint * .18;

	reflected *= 1. + ptx_tint.rgb * (.21 * ptx_music.z + .35 * ptx_wave.z + sweep * (.10 + .18 * drive));
	EMISSION = min(reflected + markings + glints, vec3(2.0));
	ALBEDO = base;
	NORMAL = ground_normal(NORMAL, mat3(VIEW_MATRIX), finish.xy, .36 * smoothstep(.5, .9, (mat3(INV_VIEW_MATRIX) * NORMAL).y));
	ROUGHNESS = finish.z;
	SPECULAR = mix(.24, .13, finish.z);
	AO = finish.w;
}
