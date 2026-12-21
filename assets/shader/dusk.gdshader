shader_type sky;

// A fixed horizon landmark in the direction of the expressway.
uniform vec3 sun_direction = vec3(0.49, 0.129, 1.0);
// Dynamic haze controls for the sun-side atmospheric bloom.
uniform float haze_strength : hint_range(0.0, 3.0) = 1.0;
uniform vec3 haze_tint : source_color = vec3(0.72, 0.34, 0.24);
uniform float haze_falloff : hint_range(0.5, 12.0) = 4.8;
uniform float sun_glow_strength : hint_range(0.0, 3.0) = 1.0;
uniform int atmosphere = 0;

void sky() {
	vec3 sun = normalize(sun_direction);
	float d = distance(EYEDIR, sun);
	float elevation = max(0.0, EYEDIR.y);
	float horizon = 1.0 - smoothstep(0.0, 0.24, elevation);

	// Vivid rose near the horizon, through grape, into cobalt overhead.
	vec3 rose = vec3(1.02, 0.30, 0.46);
	vec3 grape = vec3(0.36, 0.16, 0.48);
	vec3 cobalt = vec3(0.028, 0.072, 0.30);
	vec3 sky_color = mix(grape, cobalt, smoothstep(0.10, 0.58, elevation));
	sky_color = mix(rose, sky_color, smoothstep(0.0, 0.16, elevation));

	// Sun-side haze and amber rim.
	float haze = exp(-haze_falloff * d) * haze_strength * (0.55 + 0.45 * horizon);
	float sunward = exp(-2.8 * d);
	vec3 amber = vec3(1.0, 0.58, 0.24);
	sky_color += haze_tint * haze * 0.55;
	sky_color += amber * sunward * (0.10 + 0.18 * horizon) * sun_glow_strength;
	float rim = exp(-40.0 * abs(d - 0.048)) * sun_glow_strength;
	sky_color += amber * rim * 0.18 * (0.6 + 0.4 * horizon);

	// Restrained asymmetrical high streaks.
	float streak_field = sin(EYEDIR.x * 11.0 + EYEDIR.y * 37.0 + 0.7)
		* sin(EYEDIR.x * 5.0 - EYEDIR.y * 23.0 + EYEDIR.z * 3.0 + 0.4);
	float streaks = smoothstep(0.30, 0.82, streak_field)
		* smoothstep(0.10, 0.22, elevation) * (1.0 - smoothstep(0.34, 0.60, elevation));
	vec3 streak_color = mix(rose * 0.88 + vec3(0.10, 0.04, 0.08), grape * 1.1, smoothstep(0.20, 0.45, elevation));
	sky_color = mix(sky_color, streak_color + haze_tint * haze * 0.06, streaks * 0.22);

	// Soft disk glow.
	float disc = 1.0 - smoothstep(0.054, 0.060, d);
	float aureole = exp(-10.0 * d) * 0.38 * sun_glow_strength;
	vec3 sun_color = mix(vec3(1.0, 0.68, 0.32), vec3(1.0, 0.90, 0.62), clamp((sun.y - EYEDIR.y) * 10.0 + 0.5, 0.0, 1.0));
	sky_color += amber * aureole;
	sky_color = mix(sky_color, sun_color, disc);

	if (atmosphere != 0) {
		// Match the shift's lighting and fog. The moon shares the old sun
		// bearing, so it still works as a fixed landmark for navigation.
		vec3 navy = mix(vec3(0.12, 0.18, 0.32), vec3(0.024, 0.034, 0.115), smoothstep(0.01, 0.48, elevation));
		vec3 late_cloud = mix(navy, vec3(0.24, 0.22, 0.39), streaks * (atmosphere == 2 ? 0.78 : 0.29));
		late_cloud += vec3(0.21, 0.22, 0.38) * pow(sunward, 4.0) * 0.32;
		float moon = 1.0 - smoothstep(0.029, 0.032, d);
		float shade = smoothstep(0.018, 0.043, distance(EYEDIR, normalize(sun + vec3(.016, .008, 0.0))));
		if (atmosphere == 3) {
			sky_color = mix(late_cloud, vec3(.48, .166, .265), horizon * .82);
			sky_color += vec3(.6, .09, .12) * haze * .64;
		} else {
			sky_color = mix(late_cloud, vec3(.69, .80, 1.0), moon * shade * (atmosphere == 2 ? 0.33 : 0.96));
		}
	}

	vec3 ground = vec3(0.018, 0.024, 0.095);
	COLOR = mix(ground, sky_color, smoothstep(-0.04, 0.005, EYEDIR.y));
}
