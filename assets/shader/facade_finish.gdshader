shader_type spatial;
render_mode unshaded, cull_disabled;

#include "res://assets/shader/daylight.gdshaderinc"
#include "res://assets/shader/surface_detail.gdshaderinc"
uniform int atmosphere = 0;

varying vec3 finish_color;
varying vec3 world_pos;
varying vec3 world_normal;
varying float glow_mask;
varying float glass_mask;
varying float neon_pulse;
varying float neon_mask;

void vertex() {
	vec3 pigment = COLOR.rgb;
	float high = max(pigment.r, max(pigment.g, pigment.b));
	float low = min(pigment.r, min(pigment.g, pigment.b));
	float saturation = high - low;
	// CityBlockKit tags amber window bases through vertex alpha. This keeps
	// warm interiors readable from the bottom of the pane while leaving stucco
	// and trim at full alpha under the normal grading path.
	float pane_grade = (1.0 - COLOR.a) * smoothstep(0.05, 0.35, 1.0 - COLOR.a);
	pane_grade *= smoothstep(0.10, 0.24, pigment.r - pigment.b) * smoothstep(0.02, 0.09, pigment.r - pigment.g);
	// Keep vivid sign lettering and amber glass above the surrounding stucco.
	float colored = smoothstep(0.16, 0.63, saturation);
	float lamp = smoothstep(0.52, 1.0, high) * colored;
	lamp = max(lamp, pane_grade * 0.74);
	float floor_fill = smoothstep(0.0, 7.5, VERTEX.y);
	vec3 exterior = mix(vec3(0.65, 0.61, 0.79), vec3(0.94, 0.86, 0.94), floor_fill);
	vec3 night = mix(vec3(0.25, 0.31, 0.54), vec3(0.38, 0.45, 0.65), floor_fill);
	vec3 lockdown = mix(vec3(0.42, 0.24, 0.40), vec3(0.61, 0.35, 0.52), floor_fill);
	vec3 grade = atmosphere == 0 ? exterior : (atmosphere == 3 ? lockdown : night);
	finish_color = pigment * mix(grade, vec3(1.0), lamp * 0.88);

	// Neon and lit amber panes are emissive. Deep blue unlit panes are glass.
	float pure_neon = smoothstep(0.50, 0.68, saturation) * smoothstep(0.70, 0.96, high);
	float lit_surface = smoothstep(0.32, 0.50, saturation) * smoothstep(0.78, 0.98, high);
	glow_mask = clamp(max(max(pure_neon, lit_surface * 1.7), pane_grade * 0.78), 0.0, 1.0);
	glass_mask = (1.0 - smoothstep(0.58, 0.88, high)) * smoothstep(0.12, 0.30, saturation);
	glass_mask *= 1.0 - pane_grade * 0.60;
	neon_mask = pure_neon;
	float building_phase = dot(MODEL_MATRIX[3].xz, vec2(0.37, 0.21));
	neon_pulse = 0.89 + 0.11 * sin(TIME * 1.6 + building_phase);

	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
	vec3 n = normalize(world_normal);
	vec3 camera_pos = (INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	vec3 to_camera = normalize(camera_pos - world_pos);
	float facing = dot(n, to_camera);
	if (facing < 0.0) {
		n = -n;
		facing = -facing;
	}

	float wall = 1.0 - smoothstep(0.30, 0.82, n.y);
	vec3 key_direction = key_direction_world();
	float diffuse = clamp(dot(n, key_direction), 0.0, 1.0);
	float daylight = atmosphere == 0 ? 1.0 : 0.0;
	float shade = mix(mix(0.64, 0.80, daylight), mix(1.06, 1.08, daylight), diffuse);
	vec3 cool_fill = vec3(0.76, 0.84, 1.12);
	vec3 warm_key = vec3(1.06, 1.00, 0.94);
	vec3 face_tint = mix(cool_fill, warm_key, diffuse);

	vec3 base = finish_color * shade * mix(vec3(1.0), face_tint, 0.72);

	// Low-frequency wall structure: floor bands, gentle vertical piers, and broad
	// stucco/grime patina so large party walls read as lived-in massing (not flat).
	float wall_mask = wall * (1.0 - glow_mask) * (1.0 - glass_mask * 0.85);
	float floor_band = 0.5 + 0.5 * sin(world_pos.y * 1.55);
	float floor_rib = (floor_band - 0.5) * 0.10;
	float floor_trim = smoothstep(0.86, 0.98, floor_band) * 0.050;
	float floor_shadow = (1.0 - smoothstep(0.0, 0.30, floor_band)) * 0.040;
	float wall_u = abs(n.x) > abs(n.z) ? world_pos.z : world_pos.x;
	float pier = 0.5 + 0.5 * sin(wall_u * 0.55);
	float pier_shade = (pier - 0.5) * 0.05;
	float plaster = 0.976 + 0.024 * sin(world_pos.x * 2.1 + sin(world_pos.y * 2.7 + world_pos.z * 0.7));
	float grime = 0.5 + 0.5 * sin(world_pos.x * 0.18 + world_pos.z * 0.23 + world_pos.y * 0.07);
	float height_patina = (1. - smoothstep(1.5, 10.0, world_pos.y)) * 0.06 * grime;
	vec4 mineral = sample_surface(vec2(wall_u, world_pos.y));
	vec2 slope = (mineral.rg - .5) * .46;
	vec3 bump = abs(n.x) > abs(n.z) ? vec3(0., slope.y, slope.x) : vec3(slope, 0.);
	n = normalize(n + bump * wall_mask);
	float soot = (grime - .5) * .04 - dot(bump, key_direction) * .53;
	float footing = 1. - smoothstep(.08, .86, world_pos.y);
	base *= 1. - wall_mask * (.24 * footing + (1. - mineral.a) * .78);
	base *= mix(1.0, plaster + floor_rib + pier_shade - soot, wall_mask);
	base *= 1.0 - floor_shadow * wall_mask;
	base += vec3(0.03, 0.028, 0.024) * floor_trim * wall_mask;
	base = mix(base, base * vec3(0.96, 0.95, 0.93), height_patina * wall_mask);

	float fresnel = pow(1.0 - clamp(facing, 0.0, 1.0), 3.0);
	float wet = atmosphere == 2 ? 1.0 : (atmosphere == 0 ? 0.12 : 0.48);
	vec3 half_vector = normalize(key_direction + to_camera);
	float sheen = pow(max(dot(n, half_vector), 0.0), mix(23.0 - mineral.b * 12., 42.0, glass_mask));
	vec3 sheen_color = vec3(0.64, 0.86, 1.0);
	base += sheen_color * sheen * wet * mix(0.10, 0.42, glass_mask) * mix(0.25, 1.0, wall);
	base += sheen_color * fresnel * mix(0.028, 0.085, 1.0 - daylight) * wall * (1.0 - 0.65 * glass_mask);

	// Grazing sky reflections separate unlit panes from painted glass.
	base = mix(base, base * vec3(0.64, 0.80, 1.18), glass_mask * 0.72);
	base += sheen_color * fresnel * wet * glass_mask * 0.25;

	float glow_strength = atmosphere == 0 ? 0.16 : (atmosphere == 3 ? 0.72 : 1.0);
	float tube_pulse = mix(1.0, neon_pulse, neon_mask);
	base += finish_color * glow_mask * glow_strength * tube_pulse * 0.52;
	ALBEDO = base;
}
