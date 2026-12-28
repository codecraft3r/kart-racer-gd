shader_type sky;

// A low, fixed sun lines up with the opening straight on both routes.
#include "res://assets/shader/daylight.gdshaderinc"
uniform sampler2D cloud_field : filter_linear_mipmap, repeat_enable;
uniform int atmosphere = 0;

float star_field(vec2 p) {
	vec2 cell = floor(p);
	float star = fract(52.982 * fract(dot(cell, vec2(0.06711, 0.005837))));
	return step(.982, star) * (1.0 - smoothstep(.04, .19, length(fract(p) - .5)));
}

void sky() {
	vec3 sun = key_direction_world();
	float d = distance(EYEDIR, sun);
	float h = max(EYEDIR.y, 0.0);
	float az = atan(EYEDIR.x, EYEDIR.z) / TAU;
	// Read the painted field through a softer mip and a broader sky scale. The
	// cloud banks keep their light/dark undersides without becoming high-
	// frequency marbling behind the gameplay HUD and skyline.
	vec2 uv = vec2(az, clamp(h * .94, .002, .995));
	float field = textureLod(cloud_field, uv, 1.15).r;
	float below = textureLod(cloud_field, uv - vec2(0., .012), 2.0).r;
	float banks = smoothstep(.505, .590, field);
	float light = clamp((field - below) * 2.15 + .39, 0., 1.);
	float wisps = smoothstep(.43, .58, field);
	float reach = 1.0 - smoothstep(.44, .80, h);
	float horizon = 1.0 - smoothstep(.0, .23, h);
	float sunward = exp(-2.85 * d);
	vec3 air;
	vec3 cloud;
	float cloud_cover = .80;
	if (atmosphere == 0) {
		// Neon sunset: apricot horizon, warm red, violet band, deep indigo zenith.
		// Kept warm and unmistakable, but with cleaner separation so the horizon
		// doesn't collapse into a single magenta sheet.
		air = mix(vec3(1.00, 0.56, 0.30), vec3(0.96, 0.30, 0.28), smoothstep(0.0, 0.11, h));
		air = mix(air, vec3(0.62, 0.14, 0.42), smoothstep(0.07, 0.24, h));
		air = mix(air, vec3(0.18, 0.10, 0.40), smoothstep(0.18, 0.42, h));
		air = mix(air, vec3(0.02, 0.05, 0.20), smoothstep(0.34, 0.72, h));
		// Horizon haze gives distance depth without washing the whole sky.
		air = mix(vec3(1.00, 0.62, 0.42), air, smoothstep(0.0, 0.08, h));
		air += vec3(.52, .30, .05) * sunward + vec3(.28, .20, .02) * exp(-10. * abs(d - .115));
		// Broken, warm undersides above the bright side of the bay.
		vec3 shadow = mix(vec3(.40, .07, .22), vec3(.05, .06, .22), smoothstep(.05, .39, h));
		vec3 pink = mix(vec3(.96, .22, .30), vec3(.42, .10, .30), smoothstep(.17, .51, h));
		vec3 fire = mix(vec3(1., .24, .22), vec3(1., .72, .20), sunward);
		cloud = mix(shadow, pink, clamp(light * .55 + sunward * .60, 0., 1.));
		cloud = mix(cloud, fire, light * (.24 + sunward * .50));
		air += wisps * reach * vec3(.12, .04, .04);
		float radius = .125;
		float disc = 1. - smoothstep(radius - .001, radius + .0015, d);
		float y = (EYEDIR.y - sun.y) / radius;
		vec3 solar = mix(vec3(1., .22, .16), vec3(1., .82, .26), smoothstep(-1., .5, y));
		solar = mix(solar, vec3(1., .98, .74), smoothstep(.20, .94, y));
		// Fine breaks in the lower limb echo the painted taxi livery.
		float cut = smoothstep(.03, .21, abs(fract(y * 4.6) - .5));
		disc *= mix(1., cut, 1. - smoothstep(-.9, -.12, y));
		air = mix(air, solar * 1.24, disc);
		banks *= 1. - disc * smoothstep(-.83, .24, y) * .97;
		cloud += vec3(.18, .09, .03) * exp(-8. * d);
	} else {
		bool rain = atmosphere == 2;
		bool alert = atmosphere == 3;
		if (atmosphere == 1) {
			// Midnight neon: deep blue-violet upper sky, restrained purple horizon.
			// Avoid a flat magenta veil by keeping horizon value low and hue blue.
			vec3 zenith = vec3(.008, .018, .085);
			vec3 upper = vec3(.03, .05, .20);
			vec3 mid = vec3(.10, .10, .34);
			vec3 low = vec3(.20, .16, .42);
			air = mix(zenith, upper, smoothstep(.45, .95, h));
			air = mix(air, mid, 1.0 - smoothstep(.18, .52, h));
			air = mix(air, low, 1.0 - smoothstep(.0, .22, h));
			// A narrow warm-violet horizon rim, not a full-screen wash.
			air = mix(air, vec3(.18, .12, .34), (1.0 - smoothstep(0.0, 0.10, h)) * 0.55);
			air += vec3(.30, .48, 1.0) * star_field(uv * vec2(1072., 182.)) * reach * 0.85;
			air += vec3(.04, .18, .52) * exp(-7.5 * d);
			float moon = 1. - smoothstep(.057, .059, d);
			float crescent = smoothstep(.046, .049, distance(EYEDIR, normalize(sun + vec3(.022, .016, .0))));
			air = mix(air, vec3(.78, .92, 1.), moon * crescent);
			cloud_cover = .62;
			banks = smoothstep(.54, .67, field);
			cloud = mix(vec3(.02, .03, .10), vec3(.12, .14, .34), light * (.22 + sunward * .30));
			cloud = mix(cloud, vec3(.16, .14, .30), wisps * .35);
		} else if (rain) {
			// Storm/rain: slate blue-grey, heavier overcast, subdued glow.
			vec3 zenith = vec3(.020, .035, .085);
			vec3 mid = vec3(.08, .13, .24);
			vec3 low = vec3(.18, .24, .38);
			air = mix(zenith, mid, 1.0 - smoothstep(.18, .60, h));
			air = mix(air, low, 1.0 - smoothstep(.0, .22, h));
			air = mix(air, vec3(.22, .28, .36), (1.0 - smoothstep(0.0, 0.08, h)) * 0.50);
			air += vec3(.20, .34, .62) * star_field(uv * vec2(1072., 182.)) * reach * 0.25;
			air += vec3(.05, .16, .34) * exp(-7.0 * d);
			float moon = 1. - smoothstep(.057, .059, d);
			float crescent = smoothstep(.046, .049, distance(EYEDIR, normalize(sun + vec3(.022, .016, .0))));
			air = mix(air, vec3(.70, .84, .96), moon * crescent * 0.55);
			cloud_cover = .78;
			banks = smoothstep(.40, .60, field);
			cloud = mix(vec3(.05, .07, .13), vec3(.18, .24, .36), light * (.24 + sunward * .22));
			cloud = mix(cloud, vec3(.22, .28, .38), wisps * .45);
		} else {
			// Crimson alert: dark red-black upper sky, scarlet horizon, ominous.
			vec3 zenith = vec3(.030, .012, .045);
			vec3 mid = vec3(.18, .04, .12);
			vec3 low = vec3(.52, .08, .16);
			air = mix(zenith, mid, 1.0 - smoothstep(.16, .55, h));
			air = mix(air, low, 1.0 - smoothstep(.0, .20, h));
			air = mix(air, vec3(.62, .12, .18), (1.0 - smoothstep(0.0, 0.07, h)) * 0.45);
			air += vec3(.36, .18, .34) * star_field(uv * vec2(1072., 182.)) * reach * 0.35;
			air += vec3(.75, .10, .18) * exp(-6.8 * d);
			float moon = 1. - smoothstep(.057, .059, d);
			// Alert moon reads as a blood-tinted disc.
			air = mix(air, vec3(1.0, .42, .24), moon);
			cloud_cover = .68;
			banks = smoothstep(.52, .66, field);
			cloud = mix(vec3(.07, .02, .06), vec3(.34, .10, .18), light * (.22 + sunward * .34));
			cloud = mix(cloud, vec3(.50, .14, .16), wisps * .25);
		}
	}
	air = mix(air, cloud, banks * reach * cloud_cover * (1.0 - .22 * horizon));
	COLOR = mix(vec3(.023, .025, .092), air, smoothstep(-.045, .003, EYEDIR.y));
}
