// Shared by the city grid and the streamed highway. All surface detail is
// fixed in world metres. No screen copy or second camera is needed.
uniform sampler2D road_grain : repeat_enable, filter_linear_mipmap;
uniform float daylight : hint_range(0., 1.) = 1.;
uniform float rainfall : hint_range(0., 1.) = 0.;

vec3 wet_surface(vec3 p, vec3 delta, vec3 bounced, float shadow, float polish) {
	vec3 ray = normalize(delta);
	float distance_to_eye = length(delta);
	vec3 surface = texture(road_grain, p.xz * .05).rgb;
	vec3 ripple = texture(road_grain, p.xz * vec2(.095, .26)).rgb;
	float grit = (surface.b - .5) * .49 + (ripple.g - .5) * .29;
	float film = smoothstep(.42, .61, surface.r + (ripple.g - .5) * .25 + rainfall * .18);
	float mirror = .24 + .62 * film;
	float fresnel = pow(1. - clamp(-ray.y, 0., 1.), 3.);
	vec2 reflected = ray.xz + (surface.gb - .5) * .079 + (ripple.rg - .5) * .054;
	// The long glint and its narrow broken core share the sky's azimuth.
	vec2 sun = normalize(vec2(.225, 1.));
	float slope = dot(reflected, vec2(-sun.y, sun.x));
	float lobe = 1. / (1. + 32. * slope * slope);
	float core = 1. / (1. + 740. * slope * slope);
	float face = max(0., dot(reflected, sun));
	float shimmer = clamp(.48 + (ripple.r - .5) * 2.3 + grit, 0., 1.);
	vec3 glint = vec3(1., .115, .044) * lobe * .53 + vec3(1., .69, .18) * core * (shimmer + .53);
	glint *= face * daylight * (.20 + fresnel * .87) * (1. - shadow * .86);
	// Neon shopfronts and fluorescent strip lights break into vertical strokes.
	// Project onto the reflected bearing to keep the image moving with the eye.
	vec2 bearing = reflected * 22.;
	float windows = fract(bearing.x + bearing.y * .71);
	float stripe = smoothstep(.06, .13, windows) * (1. - smoothstep(.16, .33, windows));
	float shop = texture(road_grain, vec2(bearing.x * .024, bearing.y * .018)).r;
	float bars = (.24 + .76 * stripe) * smoothstep(.23, .72, shop);
	vec3 tint = mix(vec3(.024,.085,.23), vec3(.40,.045,.12), face * daylight * .40);
	vec3 image = tint * (.33 + .58 * fresnel) + glint;
	image += bounced * (.25 + 1.45 * bars + .25 * shimmer);
	vec3 aggregate = vec3(.054,.063,.12) * (.88 + grit + .32 * surface.g);
	float fade = 1. - smoothstep(34., 98., distance_to_eye);
	float breakup = mix(.54, mirror * (1. + grit + .26 * (ripple.g - .5)), fade);
	return aggregate * (1. - .38 * film) + image * breakup * polish;
}
