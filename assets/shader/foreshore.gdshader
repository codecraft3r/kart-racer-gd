shader_type spatial;
render_mode specular_disabled;

uniform float motion = 1.0;
varying vec2 shore;

void vertex() {
	shore = vec2(VERTEX.x + .5, (MODEL_MATRIX * vec4(VERTEX, 1.0)).z);
	// The outer two metres roll gently into the harbor. All props sit well
	// inside the flat section, and the shoreline stays outside the course.
	VERTEX.y -= .80 * smoothstep(.79, 1.0, shore.x);
}

void fragment() {
	float bend = .020 * sin(shore.y * .17) + .012 * sin(shore.y * .33 + .9);
	float tide = shore.x + bend;
	float dry_edge = smoothstep(.60, .86, tide);
	float ripple = sin(shore.y * .88 + tide * 57.0 - motion * TIME * 1.3);
	float fizz = smoothstep(.19, .85, ripple);
	float water_line = .93 + .009 * sin(shore.y * .31 + motion * TIME * .58);
	float foam = 1.0 - smoothstep(.017, .042 + fwidth(tide), abs(tide - water_line));
	vec3 coral_sand = vec3(.67, .48, .41);
	vec3 wet_sand = vec3(.38, .27, .34);
	vec3 water = vec3(.16, .32, .43);
	float texture_tone = sin(shore.y * .62 + shore.x * 12.1) * .03;
	vec3 base = mix(coral_sand, wet_sand, dry_edge) * (1.0 + texture_tone);
	base = mix(base, water, smoothstep(.91, .981, tide));
	ALBEDO = mix(base, vec3(.76, .89, .84), foam * (.38 + .44 * fizz));
	ROUGHNESS = 1.0;
}
