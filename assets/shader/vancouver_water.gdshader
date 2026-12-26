shader_type spatial;
#include "res://assets/shader/radio.gdshaderinc"
render_mode unshaded, cull_disabled, fog_disabled;

uniform float motion = 1.0;
uniform float atmosphere = 1.0;
varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 p = world_pos.xz;
	float t = TIME * mix(.28, 1.0, motion);
	// Layered travelling swells create broken harbour highlights without a
	// reflection pass or screen texture. The island sits just above this plane.
	float a = sin(p.x * .082 + t * .62 + sin(p.y * .043) * 1.8);
	float b = sin(p.y * .136 - t * .48 + p.x * .019);
	float c = sin((p.x + p.y) * .31 + t * 1.27);
	float crest = smoothstep(.72, 1.46, a * .55 + b * .38 + c * .20);
	float trough = smoothstep(.40, 1.4, a * .55 + b * .38);
	vec3 night = vec3(.012, .027, .083);
	vec3 dusk = vec3(.12, .058, .19);
	vec3 ink = mix(night, dusk, clamp(1.0 - atmosphere * .58, 0.0, 1.0));
	vec3 swell = mix(vec3(.026,.09,.19), vec3(.19,.13,.26), trough * .52);
	swell = mix(swell, vec3(.52,.32,.38), step(.5, atmosphere) * trough * .12);
	vec3 colour = ink + swell * .58;
	colour += vec3(.30,.39,.65) * crest * mix(.17,.30,1.0 - atmosphere);
	// A warm sunset corridor and cool neon motes break up the far water.
	colour += vec3(.30,.105,.06) * exp(-pow((p.x - 420.0) / 520.0, 2.0)) * (trough * .18 + .04) * clamp(1.0 - atmosphere * .58, 0.0, 1.0);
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
