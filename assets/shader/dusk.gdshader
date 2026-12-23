shader_type sky;

// A low, fixed sun lines up with the opening straight on both routes.
uniform vec3 sun_direction = vec3(0.225, 0.202, 1.0);
uniform sampler2D cloud_field : filter_linear_mipmap, repeat_enable;
uniform int atmosphere = 0;

float star_field(vec2 p) {
	vec2 cell = floor(p);
	float star = fract(52.982 * fract(dot(cell, vec2(0.06711, 0.005837))));
	return step(.982, star) * (1.0 - smoothstep(.04, .19, length(fract(p) - .5)));
}

void sky() {
	vec3 sun = normalize(sun_direction);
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
		// Four distinct bands: apricot horizon, vermilion, violet, midnight blue.
		air = mix(vec3(1., .38, .29), vec3(.87, .085, .34), smoothstep(0., .19, h));
		air = mix(air, vec3(.156, .083, .39), smoothstep(.09, .36, h));
		air = mix(air, vec3(.01, .047, .20), smoothstep(.28, .62, h));
		air += vec3(.56, .34, .04) * sunward + vec3(.31, .23, .015) * exp(-10. * abs(d - .115));
		// Broken, warm undersides above the bright side of the bay.
		vec3 shadow = mix(vec3(.44,.037,.20), vec3(.043,.053,.20), smoothstep(.05,.39,h));
		vec3 pink = mix(vec3(.98,.066,.216), vec3(.47,.03,.25), smoothstep(.17,.51,h));
		vec3 fire = mix(vec3(1.,.19,.25), vec3(1.,.68,.14), sunward);
		cloud = mix(shadow, pink, clamp(light * .55 + sunward * .66, 0., 1.));
		cloud = mix(cloud, fire, light * (.27 + sunward * .57));
		air += wisps * reach * vec3(.14,.025,.026);
		float radius = .125;
		float disc = 1. - smoothstep(radius - .001, radius + .0015, d);
		float y = (EYEDIR.y - sun.y) / radius;
		vec3 solar = mix(vec3(1., .16, .18), vec3(1., .88, .27), smoothstep(-1., .5, y));
		solar = mix(solar, vec3(1., .985, .74), smoothstep(.20,.94,y));
		// Fine breaks in the lower limb echo the painted taxi livery.
		float cut = smoothstep(.03, .21, abs(fract(y * 4.6) - .5));
		disc *= mix(1., cut, 1. - smoothstep(-.9, -.12, y));
		air = mix(air, solar, disc);
		banks *= 1. - disc * smoothstep(-.83, .24, y) * .97;
		cloud += vec3(.22,.10,.02) * exp(-8. * d);
	} else {
		bool rain = atmosphere == 2;
		bool alert = atmosphere == 3;
		vec3 night = vec3(.013, .025, .117);
		vec3 low = alert ? vec3(.86, .074, .20) : rain ? vec3(.20,.30,.54) : vec3(.24,.27,.74);
		air = mix(night, low, 1. - smoothstep(.0, .39, h));
		air += vec3(.38, .58, 1.) * star_field(uv * vec2(1072., 182.)) * reach;
		air += (alert ? vec3(.85,.025,.095) : vec3(.03,.24,.57)) * exp(-6.4 * d);
		float moon = 1. - smoothstep(.057,.059,d);
		float crescent = smoothstep(.046,.049,distance(EYEDIR, normalize(sun + vec3(.022,.016,.0))));
		air = mix(air, alert ? vec3(1.,.41,.18) : vec3(.79,.97,1.), moon * (alert ? 1. : crescent));
		cloud_cover = rain ? .66 : .72;
		banks = smoothstep(rain ? .40 : .535, rain ? .60 : .665, field);
		cloud = mix(night, low, light * (.17 + sunward * .41));
	}
	air = mix(air, cloud, banks * reach * cloud_cover * (1.0 - .22 * horizon));
	COLOR = mix(vec3(.023,.025,.092), air, smoothstep(-.045, .003, EYEDIR.y));
}
