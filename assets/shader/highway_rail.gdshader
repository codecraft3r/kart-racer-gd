shader_type spatial;
#include "res://assets/shader/radio.gdshaderinc"
render_mode unshaded, world_vertex_coords;
#include "res://assets/shader/surface_detail.gdshaderinc"
varying vec3 p;

void vertex() {
	p = VERTEX;
}

void fragment() {
	vec3 hue = mix(vec3(.03, .82, .88), vec3(.98, .06, .44), step(0., p.x));
	float aa = max(fwidth(p.y), .007);
	float stripe = 1. - smoothstep(.031, .031 + aa, abs(p.y - .77));
	float visible = 1. - smoothstep(.12, .85, fwidth(p.z));
	float stud = step(.92, fract(p.z * .25)) * step(abs(p.y - .49), .125);
	float joint = smoothstep(.96, .99, fract(p.z * .25));
	float sweep = radio_sweep(p.z);
	float swell = radio_scurve(sweep);
	float drive = radio_scurve(clamp(ptx_wave.w * .7 + ptx_wave.y * .5, 0., 1.));
	float pulse = ptx_music.x * .22 + ptx_music.y * .18;
	hue += ptx_tint.rgb * (pulse * (.35 + .25 * drive) + swell * (.30 + .55 * drive));
	vec3 panel = vec3(.055, .068, .155) + .13 * hue * p.y;
	// Brushing follows the run of the barrier, including the top lip.
	vec4 steel = sample_surface(vec2(p.z, p.y + p.x));
	panel *= steel.a * (1. + (.5 - steel.b) * .32);
	float rail_swell = 1.0 + swell * (.10 + .22 * drive);
	ALBEDO = panel * (1. - .6 * joint * visible) * rail_swell + hue * stripe * (.84 + .20 * swell * drive)
		+ vec3(.98, .68, .14) * stud * visible * (1.0 + swell * .12 * drive);
}
