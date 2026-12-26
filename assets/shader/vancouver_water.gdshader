shader_type spatial;
#include "res://assets/shader/radio.gdshaderinc"
render_mode unshaded, cull_disabled;
#include "res://assets/shader/coast.gdshaderinc"

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	POSITION = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.);
	// Push the Vancouver background plane a few depth units behind the
	// imported polygons in reverse Z, preserving its correct world height.
	if (abs(MODEL_MATRIX[3].y - .036) < .0001) {
		POSITION.z -= .000004 * POSITION.w;
	}
}

void fragment() {
	vec2 p = world_pos.xz;
	float t = TIME * motion;
	vec3 eye = mat3(INV_VIEW_MATRIX) * VIEW;
	vec3 colour = tidal_water(p, eye, SCREEN_UV, t, 1.);
	float crest = smoothstep(.012, .073, swell_slope(p, t).x);
	float sweep = radio_sweep(p.x + p.y * .12);
	float drive = radio_scurve(clamp(ptx_wave.w * .6 + ptx_wave.y * .55, 0., 1.));
	vec2 motes = vec2(p.x * .071, p.y * .047);
	float sparkle = step(.989, fract(sin(dot(floor(motes), vec2(127.1,311.7))) * 43758.5));
	float glint_gate = smoothstep(.20, .80, fract(motes.x + p.x * .01 + ptx_wave.x * .35));
	sparkle *= mix(smoothstep(.25,.65,fract(motes.x + p.x*.01)), glint_gate, ptx_music.z) * .22;
	colour += mix(vec3(.25,.75,.95), vec3(1.0,.28,.62), step(.55, fract(motes.y))) * sparkle;
	float hi_glint = step(.993 - .006 * clamp(ptx_music.z, 0., 1.), fract(sin(dot(floor(motes * 1.7 + vec2(3.1, 7.4)), vec2(127.1,311.7))) * 43758.5));
	hi_glint *= smoothstep(.25, .75, fract(motes.y * 1.3 + ptx_wave.x * .5)) * ptx_music.z * (.25 + .75 * drive);
	colour += ptx_tint.rgb * (sparkle * ptx_music.z * .55 + hi_glint * .18 + crest * (.08 * ptx_music.z + .09 * sweep));
	ALBEDO = colour;
}

