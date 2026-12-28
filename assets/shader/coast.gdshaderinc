#include "res://assets/shader/daylight.gdshaderinc"

uniform sampler2D planar_map : filter_linear, repeat_disable;
uniform float planar_weight = 0.;
uniform float motion = 1.;

// The same light and gravity waves drive the sky reflection and the shoals.
// Directional derivatives of three travelling sine waves give the local slope.
vec2 swell_slope(vec2 p, float time) {
	return vec2(.043, .011) * cos(dot(p, vec2(.72,.18)) + time * 1.21)
		+ vec2(.015,-.033) * cos(dot(p, vec2(.65,-1.45)) - time * 1.68)
		+ vec2(-.016,.008) * cos(dot(p, vec2(-3.2,1.6)) + time * 2.14);
}

vec3 coast_reflection(vec2 uv, vec3 reflected, vec2 distortion, float weight) {
	vec3 sky = sky_light(reflected);
	if (planar_weight * weight > .001) {
		vec2 lookup = vec2(uv.x, 1. - uv.y) + distortion;
		vec2 edge = min(lookup, 1. - lookup);
		float fade = smoothstep(.0, .035, min(edge.x, edge.y));
		sky = mix(sky, texture(planar_map, lookup).rgb, weight * fade * planar_weight);
	}
	return sky;
}

vec3 tidal_water(vec2 p, vec3 eye, vec2 uv, float t, float weight) {
	float detail = 1. - smoothstep(.28, 1.8, max(length(dFdx(p)), length(dFdy(p))));
	vec2 slope = swell_slope(p, t) * detail;
	slope += vec2(.011, -.014) * cos(dot(p, vec2(.112, -.16)) + t * .66);
	vec3 n = normalize(vec3(-slope.x, 1., -slope.y));
	vec3 ray = reflect(-eye, n);
	float fresnel = .0204 + .9796 * grazing(dot(n, eye));
	vec3 mirror = coast_reflection(uv, ray, slope * vec2(.13, .29), weight);
	float sun = max(dot(ray, key_direction_world()), 0.);
	float glitter = pow(sun, 220.) * (.18 + .82 * detail);
	vec3 deep = mix(vec3(.025,.117,.155), vec3(.022,.037,.096), step(.5, ptx_sky.w));
	vec3 water = mix(deep, mirror, .10 + .74 * fresnel);
	return water + sky_light(vec3(0.)) * glitter * (ptx_sky.w < .5 ? .54 : .075);
}
