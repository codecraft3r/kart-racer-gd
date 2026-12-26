#include "res://assets/shader/daylight.gdshaderinc"
#include "res://assets/shader/surface_detail.gdshaderinc"
// Shared by the city grid and the streamed highway. All surface detail is
// fixed in world metres. No screen copy or second camera is needed.
uniform sampler2D road_grain : repeat_enable, filter_linear_mipmap;
uniform float daylight : hint_range(0., 1.) = 1.;
uniform float rainfall : hint_range(0., 1.) = 0.;

vec3 wet_surface(vec3 p, vec3 delta, vec3 bounced, float shadow, float polish, float quiet, out vec4 finish) {
	vec3 ray = normalize(delta);
	float distance_to_eye = length(delta);
	vec3 surface = texture(road_grain, p.xz * .05).rgb;
	vec3 ripple = texture(road_grain, p.xz * vec2(.095, .26)).rgb;
	vec3 macro = texture(road_grain, p.xz * vec2(.018, .014) + vec2(.13, .07)).rgb;
	float grit = (surface.b - .5) * .49 + (ripple.g - .5) * .29;
	float micro = (macro.g - .5) * .18 + (surface.g - .5) * .12;

	// Procedural puddles: low-frequency basins + fine breakup. Tire polish
	// displaces water (tracks read drier/rougher than surrounding puddles).
	float track_dry = clamp(1.0 - polish, 0.0, 1.0);
	float basin = 1. - smoothstep(.34, .58, macro.r + micro * .35);
	float puddle_noise = smoothstep(.38, .72, surface.r + (ripple.g - .5) * .22 + macro.b * .18);
	float puddle = basin * puddle_noise;
	float wet = clamp(mix(.10, .92, puddle) + rainfall * (.20 + .55 * basin) - track_dry * (.55 + .35 * puddle), 0.0, 1.0);
	float film = smoothstep(.10, .52, wet + rainfall * .12);
	float mirror = mix(.10, .92, film);
	// Equal world scale across city slabs, intersections and streamed chunks.
	// Water fills the pores first and finally levels out the aggregate.
	vec4 grain = sample_surface(p.xz);
	float roughness = mix(.58 + .38 * grain.b, .15 + .20 * grain.b, film);
	float cavity = mix(min(1., grain.a), 1., film * .9) * (1. - .20 * shadow);
	finish = vec4(mix(grain.rg, vec2(.5), .88 * film), roughness, cavity);

	float fresnel = .02 + .98 * grazing(-ray.y);
	// Puddles settle flatter; dry asphalt keeps more grain distortion.
	vec2 rough_break = ((surface.gb - .5) * .079 + (ripple.rg - .5) * .054) * mix(1.0, 0.55, quiet);
	vec2 calm_break = ((surface.gb - .5) * .018 + (ripple.rg - .5) * .014) * mix(1.0, 0.85, quiet);
	vec2 reflected = ray.xz + mix(rough_break, calm_break, film);

	// The long glint and its narrow broken core share the sky's azimuth.
	vec2 sun = normalize(key_direction_world().xz);
	float slope = dot(reflected, vec2(-sun.y, sun.x));
	float lobe = 1. / (1. + 32. * slope * slope);
	float core = 1. / (1. + 740. * slope * slope);
	float face = max(0., dot(reflected, sun));
	float shimmer = clamp(.48 + (ripple.r - .5) * 2.1 + grit * .7 + film * .25, 0., 1.);
	vec3 glint = vec3(1., .115, .044) * lobe * .46 + vec3(1., .69, .18) * core * (.28 + shimmer * .55);
	glint *= face * daylight * (.12 + fresnel * .78) * (1. - shadow * .88) * mix(.55, 1.0, film);

	// Neon shopfronts and fluorescent strip lights break into vertical strokes.
	// Project onto the reflected bearing to keep the image moving with the eye.
	vec2 bearing = reflected * 22.;
	float windows = fract(bearing.x + bearing.y * .71);
	float stripe_hard = smoothstep(.06, .13, windows) * (1. - smoothstep(.16, .33, windows));
	float stripe_soft = smoothstep(.03, .18, windows) * (1. - smoothstep(.20, .44, windows));
	float stripe = mix(stripe_hard, stripe_soft, quiet);
	float shop = texture(road_grain, vec2(bearing.x * .024, bearing.y * .018)).r;
	float bars_hard = (.18 + .82 * stripe) * smoothstep(.22, .74, shop);
	float bars_soft = (.32 + .52 * stripe) * smoothstep(.22, .74, shop);
	float bars = mix(bars_hard, bars_soft, quiet);
	float breakup_hard = mix(.24, .62, film) + bars * mix(.18, .88, film);
	float breakup_soft = mix(.34, .56, film) + bars * mix(.14, .52, film);
	float breakup = mix(breakup_hard, breakup_soft, quiet);
	breakup *= mix(.88, 1.08, shimmer);

	vec3 sky_tint = mix(vec3(.018, .055, .16), vec3(.42, .20, .16), face * daylight * .45);
	sky_tint += vec3(.03, .05, .09) * (1.0 - daylight) * (.35 + .65 * fresnel);
	vec3 image = sky_tint * (.18 + .62 * fresnel) * mix(.55, 1.0, .35 + .65 * daylight);
	image += glint;
	// Night/rain puddles carry neon; dry day asphalt keeps it restrained.
	float neon_strength = mix(.18, 1.25, film) * mix(1.15, .62, daylight) * mix(1.0, 0.72, quiet);
	image += bounced * (neon_strength * breakup + .10 * shimmer * (1.0 - daylight * .5) * mix(1.0, 0.45, quiet));

	// Dark, slightly blue asphalt base; puddles darken and tracks stay matte.
	vec3 dry_asphalt = vec3(.052, .058, .104) * (.86 + grit * .75 + .34 * surface.g);
	vec3 wet_asphalt = vec3(.026, .032, .066) * (.82 + grit * .25 + .12 * surface.g);
	vec3 aggregate = mix(dry_asphalt, wet_asphalt, film);
	aggregate *= mix(max(1., grain.a), 1., film * .9);
	aggregate *= (1.0 - track_dry * .08) * (1.18 - .18 * daylight);

	float fade = 1. - smoothstep(34., 98., distance_to_eye);
	float reflection = mix(.08, mirror, fade) * mix(.72, 1.0, polish);
	reflection *= mix(.70, 1.0, .25 + .75 * fresnel);
	vec3 reflected_color = image * reflection * polish;
	reflected_color = min(reflected_color, vec3(1.35)); // avoid white blowout
	return aggregate * cavity + reflected_color * (1. - .3 * shadow);
}
