// Shared by the engine-lit world and the one-pass, hand-lit meshes.
// XYZ points towards the disc. W is 0 dusk, 1 midnight, 2 rain, 3 lockdown.
global uniform vec4 ptx_sky;

vec3 key_direction_world() {
	return normalize(ptx_sky.xyz);
}

vec3 sky_light(vec3 direction) {
	float altitude = smoothstep(.0, .63, direction.y);
	vec3 horizon = vec3(1., .46, .26);
	vec3 high = vec3(.10, .18, .54);
	if (ptx_sky.w > 2.5) {
		horizon = vec3(.55, .12, .18);
		high = vec3(.16, .04, .18);
	} else if (ptx_sky.w > 1.5) {
		horizon = vec3(.28, .36, .47);
		high = vec3(.06, .13, .29);
	} else if (ptx_sky.w > .5) {
		horizon = vec3(.21, .19, .48);
		high = vec3(.03, .06, .25);
	}
	return mix(horizon, high, altitude);
}

float grazing(float ndv) {
	float v = 1. - clamp(ndv, 0., 1.);
	return v*v*v*v*v;
}
