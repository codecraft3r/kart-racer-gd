shader_type spatial;

// One lit asphalt shader for every city road slab and intersection. The
// finish is analytic: no screen texture, reflection probe or extra pass, so
// the existing boxes and MultiMesh batches keep their draw calls.
// intersection_surface only switches the pooled four-way intersection look.

uniform float intersection_surface = 0.0;
uniform sampler2D street_light_map : filter_linear_mipmap, repeat_disable;
uniform vec3 map_bounds;
// The setting sun from dusk.gdshader, so the warm streaks stay aligned.
uniform vec3 sun_direction = vec3(0.49, 0.129, 1.0);
uniform vec3 asphalt_color : source_color = vec3(0.145, 0.128, 0.208);
uniform vec3 neon_cyan : source_color = vec3(0.03, 0.80, 0.92);
uniform vec3 neon_magenta : source_color = vec3(0.98, 0.06, 0.44);
uniform float neon_energy = 0.22;
uniform float sheen_energy = 1.17;

varying vec3 world_pos;
varying vec3 slab_origin;
varying vec3 slab_size;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float curb_glow(float d) {
	return 1.22 / (1.0 + d * (.88 + d * .46));
}

void vertex() {
	// MODEL_MATRIX carries the MultiMesh instance transform: the slab's
	// origin and its axis-aligned metre size.
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	slab_origin = MODEL_MATRIX[3].xyz;
	slab_size = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
}

void fragment() {
	float top = smoothstep(0.5, 0.9, (mat3(INV_VIEW_MATRIX) * NORMAL).y);
	vec3 p = world_pos;
	vec2 rel = p.xz - slab_origin.xz;
	bool is_box = intersection_surface > 0.5;
	vec3 camera_offset = CAMERA_POSITION_WORLD - p;
	vec3 to_camera = normalize(camera_offset);
	float view_dist = length(camera_offset);

	// Inward distance from the nearest curb, plus the two-axis neon bounce.
	// Only the four corners of an intersection have a curb. Keep the central
	// driving surface open in both directions, without a false stop line.
	vec3 neon = vec3(0.0);
	float line = 0.0;
	float wear = 0.0;
	if (is_box) {
		float ex_pos = max(0.0, slab_size.x * 0.5 - rel.x);
		float ex_neg = max(0.0, slab_size.x * 0.5 + rel.x);
		float ez_pos = max(0.0, slab_size.z * 0.5 - rel.y);
		float ez_neg = max(0.0, slab_size.z * 0.5 + rel.y);

		neon = neon_cyan * (curb_glow(ex_neg) + curb_glow(ez_neg))
			+ neon_magenta * (curb_glow(ex_pos) + curb_glow(ez_pos));
		neon *= 1. - smoothstep(.65, 4.6, max(min(ex_pos,ex_neg), min(ez_pos,ez_neg)));
	} else {
		bool runs_x = slab_size.x >= slab_size.z;
		float across = runs_x ? rel.y : rel.x;
		float half_width = (runs_x ? slab_size.z : slab_size.x) * 0.5;
		float edge_neg = max(0.0, half_width + across);
		float edge_pos = max(0.0, half_width - across);
		float edge = min(edge_neg, edge_pos);
		neon = neon_cyan * curb_glow(edge_neg) + neon_magenta * curb_glow(edge_pos);
		float aa = max(fwidth(edge), 0.01);
		line = 1.0 - smoothstep(0.025, 0.025 + aa, abs(edge - 0.20));
		float track = abs(across) - half_width * 0.38;
		float along_road = runs_x ? p.x : p.z;
		wear = (1.0 / (1.0 + track * track * 18.0))
			* (0.82 + 0.18 * sin(along_road * 0.07 + across * 0.4));
	}
	neon *= 1.0 + line * 0.55;

	// A stretched wet mask breaks the sun's reflection into long, thin
	// highlights instead of one uniform mirror. It is elongated along the sun
	// azimuth, so it reads from every driving direction and follows the camera.
	float f = 1.0 - clamp(to_camera.y, 0.0, 1.0);
	float fresnel = f * f * f * f;
	vec2 sun_az = normalize(sun_direction.xz + vec2(0.0001));
	float along_sun = dot(p.xz, sun_az);
	float across_sun = dot(p.xz, vec2(-sun_az.y, sun_az.x));
	float wet = 0.5 + 0.5 * sin(along_sun * 0.13 + sin(across_sun * 0.42) * 1.7);
	wet *= 0.62 + 0.38 * sin(across_sun * 0.47 + along_sun * 0.05 + 1.3);
	wet = mix(clamp(wet, 0.0, 1.0), .36, smoothstep(40.,125.,view_dist));
	float rib_aa = 1.0 - smoothstep(0.25, 0.9, fwidth(across_sun * 1.7));
	float ribs = 0.55 + 0.45 * sin(across_sun * 1.7 + sin(along_sun * 0.31) * 2.2);
	ribs = mix(0.7, ribs, rib_aa);
	// The sun's reflection is stretched into a long cone toward its azimuth,
	// then broken by the wet mask and fine ribs. Building it in sun space keeps
	// it identical in every driving direction.
	vec2 ray = p.xz - CAMERA_POSITION_WORLD.xz;
	float along = max(1.0, dot(ray, sun_az));
	float lateral = dot(ray, vec2(-sun_az.y, sun_az.x));
	float slope = lateral / along;
	float streak = 1.0 / (1.0 + 110.0 * slope * slope);
	streak *= smoothstep(2.0, 14.0, along);
	float broken = (0.35 + 0.65 * wet) * ribs;
	vec3 sun_color = mix(vec3(1.0, 0.34, 0.09), vec3(1.0, 0.78, 0.24), clamp(0.30 + 0.70 * streak, 0.0, 1.0));
	vec3 warm = sun_color * streak * broken * (0.12 + 0.20 * fresnel) * sheen_energy;

	// Fine aggregate and a broad stain, each faded by its own pixel
	// footprint before it can alias. Grain fades near; broad dry-zone
	// variation holds to mid distance so the road keeps contrast.
	vec2 fine = p.xz * 10.0;
	float fine_aa = 1.0 - smoothstep(0.25, 0.9, max(fwidth(fine.x), fwidth(fine.y)));
	float near_fade = 1.0 - smoothstep(25.0, 95.0, view_dist);
	float far_fade = 1.0 - smoothstep(70.0, 170.0, view_dist);
	float grain = hash21(floor(fine)) - 0.5;
	float mottle = sin(p.x * 0.21 + sin(p.z * 0.27) * 1.4) * sin(p.z * 0.17 + 1.7);
	float dry = 1.0 - 0.55 * wet;
	float texture_amount = near_fade * grain * fine_aa * 0.09
		+ mottle * (0.035 * near_fade + 0.03 * far_fade) * dry;

	vec3 albedo = asphalt_color;
	float roughness = 0.72;
	float metallic = 0.08;
	if (is_box) {
		float pool = exp(-dot(rel, rel) * 0.030);
		// Both travel axes are polished, so the box reads the same from any
		// of the four approaches.
		float cross_wear = max(exp(-abs(rel.x) * 1.6), exp(-abs(rel.y) * 1.6));
		albedo *= 0.94 + 0.06 * pool;
		roughness = mix(0.64, 0.46, pool) - 0.05 * cross_wear;
		metallic = mix(0.08, 0.14, pool);
	}
	// Subtle tire wear: darker, slightly polished bands, strongest when dry.
	albedo *= 1.0 - wear * 0.045 * (1.0 - 0.45 * wet);
	roughness = clamp(roughness - wear * 0.06 * (1.0 - 0.5 * wet) - 0.10 * wet, 0.30, 0.80);
	metallic += 0.03 * wet;

	vec4 pools = texture(street_light_map, (p.xz - map_bounds.xy) * map_bounds.z);
	float shade = pools.a * top;
	ALBEDO = albedo * (1.0 + texture_amount * top) * (1.0 - shade * vec3(.57,.47,.28));
	ROUGHNESS = roughness;
	METALLIC = metallic;
	EMISSION = (neon * neon_energy + warm * (1.0 - shade)
		+ pools.rgb * (.10 + (.13 + .13 * fresnel) * wet * ribs)) * top;
}
