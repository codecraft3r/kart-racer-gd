shader_type spatial;
#include "res://assets/shader/coast.gdshaderinc"
#include "res://assets/shader/surface_detail.gdshaderinc"
varying vec2 ground;
varying vec2 shore;

void vertex() {
	ground = (MODEL_MATRIX * vec4(VERTEX, 1.)).xz;
	shore = vec2(VERTEX.x + .5, (MODEL_MATRIX * vec4(VERTEX, 1.0)).z);
	// A gentle beach profile with a metre-wide, meandering swash zone.
	shore.x += .020 * sin(shore.y * .17) + .012 * sin(shore.y * .33 + .9);
	VERTEX.y -= .23 * smoothstep(.79, 1., shore.x);
}

void fragment() {
	float tide = shore.x;
	float dry_edge = smoothstep(.60, .86, tide);
	vec4 sand = sample_surface(ground);
	float ripple = sin(shore.y * .88 + tide * 57.0 - motion * TIME * 1.3);
	float fizz = smoothstep(.19, .85, ripple);
	float water_line = .883 + .009 * sin(shore.y * .31 + motion * TIME * .58);
	float froth_edge = water_line + (sand.b - .5) * .027;
	float foam = 1. - smoothstep(.002, .014 + fwidth(tide), abs(tide - froth_edge));
	foam *= smoothstep(.18, .63, sand.b);
	vec3 coral_sand = vec3(.77, .65, .54);
	vec3 wet_sand = vec3(.49, .39, .39);
	vec2 slope = swell_slope(ground, TIME * motion);
	vec3 eye = mat3(INV_VIEW_MATRIX) * VIEW;
	vec3 base = mix(coral_sand, wet_sand, dry_edge) * mix(sand.a, 1., dry_edge * .65);
	float shallow = smoothstep(.806, .875, tide);
	float wash = smoothstep(.873, .912, tide);
	vec3 ray = reflect(-eye, normalize(vec3(-slope.x, 1., -slope.y)));
	float film = dry_edge * (.055 + .53 * grazing(eye.y));
	vec3 mirror = coast_reflection(SCREEN_UV, ray, slope * .13, dry_edge);
	// Break up focused sunlight only in the thin film and just under the wash.
	vec2 q = ground * vec2(5.2, 4.1) + 8. * slope;
	float folds = sin(q.x + 1.7 * sin(q.y)) + sin(q.y + sin(q.x + motion * TIME));
	float focus = 1. - smoothstep(.02, .15 + fwidth(folds), abs(folds));
	float sun = 1. - step(.5, ptx_sky.w);
	float caustic = focus * shallow * sun * (1. - smoothstep(.16, .70, fwidth(q.x)));
	NORMAL = ground_normal(NORMAL, mat3(VIEW_MATRIX), sand.rg, mix(.32, .05, dry_edge));
	AO = mix(min(1., sand.a), 1., dry_edge);
	ALBEDO = base * (1. - film) * (1. - wash);
	vec3 reflected = mirror * film + vec3(.26, .19, .08) * caustic;
	vec3 sea = tidal_water(ground, eye, SCREEN_UV, TIME * motion, 1.);
	vec3 froth = vec3(.66, .80, .85) * (.19 + .61 * sun) * (.38 + .55 * fizz);
	EMISSION = mix(mix(reflected, sea, wash), froth, foam);
	ROUGHNESS = mix(.72 + .24 * sand.b, .18 + .16 * sand.b, dry_edge);
	SPECULAR = .17 * (1. - wash);
}
