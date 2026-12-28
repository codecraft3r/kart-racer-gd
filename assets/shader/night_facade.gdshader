shader_type spatial;
#include "res://assets/shader/radio.gdshaderinc"
render_mode unshaded;
#include "res://assets/shader/coast.gdshaderinc"

#include "res://assets/shader/surface_detail.gdshaderinc"
uniform vec3 base_tint;
uniform vec3 accent;
uniform vec4 hit_local_0 = vec4(0.0, 0.0, 0.0, 0.0);
uniform vec4 hit_local_1 = vec4(0.0, 0.0, 0.0, 0.0);
uniform float damage_seed = 0.0;
uniform float damage_visual = 0.0;
varying vec2 grid;
varying vec3 window_light;
varying vec2 shading;
varying vec3 wall_tint;
varying flat vec3 facade;
varying vec3 local_pos;

void vertex() {
	// Face-local dimensions keep window spacing independent of tower size.
	vec3 dimensions = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	float width = mix(dimensions.x, dimensions.z, abs(NORMAL.x));
	float style = floor(INSTANCE_CUSTOM.y * 3.0 + 0.5);
	float hotel = 1.0 - step(0.5, style);
	float deco = 1.0 - step(0.5, abs(style - 1.0));
	float ribbon = step(1.5, style);
	facade = vec3(hotel, deco, INSTANCE_CUSTOM.w);
	vec2 cells = max(vec2(2.0), floor(vec2(width * (.76 + .22 * deco + .42 * ribbon), dimensions.y * .69)));
	float seed = INSTANCE_CUSTOM.z;
	grid = UV * cells + vec2(floor(seed * 113.0));
	// Reuse face coordinates for the harbour. Local space keeps every
	// highlight anchored as the expressway changes its origin.
	if (abs(INSTANCE_CUSTOM.w - 0.5) < 0.1) {
		grid = VERTEX.xz * dimensions.xz;
	}
	float palette = INSTANCE_CUSTOM.x;
	vec3 plaster = mix(vec3(0.28, 0.11, 0.24), vec3(0.06, 0.36, 0.42), smoothstep(0.24, 0.64, palette));
	plaster = mix(plaster, vec3(0.42, 0.24, 0.14), smoothstep(0.75, 0.94, palette));
	wall_tint = mix(base_tint, plaster, 0.25 + 0.36 * hotel + 0.14 * deco);
	wall_tint += hotel * vec3(0.095, 0.057, 0.063);
	if (abs(INSTANCE_CUSTOM.w - 0.25) < 0.1) {
		wall_tint = INSTANCE_CUSTOM.rgb;
		// Long boxes form the boot stripe and hull. Narrow and lift the
		// forward end together, then rake the two shorter cabin pieces.
		if (dimensions.z > 8.0 && VERTEX.z > 0.0) {
			VERTEX.x *= 0.42;
			VERTEX.z += 0.065 * VERTEX.y;
			VERTEX.y += 0.38 / dimensions.y;
		} else if (dimensions.z > 2.0 && VERTEX.y > 0.0 && VERTEX.z > 0.0) {
			VERTEX.z -= 0.14;
		}
	}
	window_light = mix(accent, vec3(1.0, 0.68, 0.30), smoothstep(0.3, 0.85, seed));
	window_light = mix(window_light, vec3(1.0, 0.32, 0.66), (1.0 - step(0.22, palette)) * 0.70);
	shading = vec2(.55 + .45 * abs(NORMAL.z) + .12 * NORMAL.x, 1.0 - abs(NORMAL.y));
	local_pos = VERTEX;
}

vec3 building(vec2 uv) {
	vec2 cell = floor(grid);
	vec2 local = abs(fract(grid) - 0.5);
	vec2 aa = max(fwidth(grid) * 0.7, vec2(0.01));
	vec2 pane_size = vec2(0.34 + 0.08 * facade.x - 0.12 * facade.y, 0.21 + 0.09 * facade.y);
	vec2 pane = 1.0 - smoothstep(pane_size - aa, pane_size + aa, local);
	float room = fract(52.982 * fract(dot(cell, vec2(0.06711, 0.005837))));
	float lit = step(.58 - .13 * facade.x, room);
	float detail = 1.0 - smoothstep(0.3, 0.95, max(aa.x, aa.y));
	float mullion = smoothstep(0.014, 0.036 + aa.x, local.x);
	float blinds = .73 + .27 * smoothstep(.22, .82, fract(grid.y));
	float windows = mix(.042, lit * pane.x * pane.y * (.47 + .53 * mullion) * blinds, detail) * shading.y;
	float top = (1.0 - smoothstep(0.01, 0.038, uv.y)) * shading.y;
	float belt = (1.0 - smoothstep(0.01, 0.028, abs(uv.y - 0.83))) * shading.y * facade.x;
	float crown_split = (1.0 - smoothstep(0.008, 0.026, abs(uv.y - 0.11))) * shading.y * facade.y;
	float edge = (1.0 - smoothstep(0.009, 0.030 + fwidth(uv.x), min(uv.x, 1.0 - uv.x))) * shading.y;
	float grooves = mix(smoothstep(0.40, 0.49, local.y), smoothstep(0.36, 0.47, local.x), facade.y) * detail;
	// Blue shadow at the street and a coral rim above the setback.
	float rim = 1. - smoothstep(.0, .23, uv.y);
	float corner = min(uv.x, 1. - uv.x);
	vec3 plaster = wall_tint * shading.x * (.65 - .33 * uv.y - .21 * grooves);
	plaster += vec3(.009, .029, .102) + rim * vec3(.17, .038, .052) * shading.x;
	// The face grid travels with each tower when the highway recentres.
	float glazing = pane.x * pane.y * detail;
	plaster *= 1. - glazing * .37;
	plaster *= mix(1., sample_surface(grid * vec2(1., 1.45)).a, (1. - glazing) * detail * .75);
	// Reflect a band of sunset in the high glass, broken by the window grid.
	float reflection = (1. - smoothstep(.0,.28,abs(uv.y - .32 + (uv.x - .5) * .18)));
	plaster *= mix(vec3(1.), sky_light(vec3(0., .18, 0.)), .27);
	plaster += reflection * sky_light(vec3(0.)) * vec3(.17,.07,.19) * pane.x * pane.y * detail;
	// Occasional occupied rooms glow warm against cool neon trim. Reuse
	// the stable occupancy hash and fade the variation at distance.
	vec3 lamp = mix(window_light, vec3(1.,.57,.16), step(.84,room) * .91);
	vec3 tubing = mix(vec3(.024,.79,1.), vec3(1.,.033,.27), step(.78, window_light.r));
	float fins = 1. - smoothstep(.006,.015 + fwidth(uv.x),abs(corner - .076));
	float floors = 1. - smoothstep(.005,.013 + fwidth(uv.y), abs(uv.y - .075));
	float trim = top * .91 + edge * (.22 + .47 * facade.y) + belt * .79
		+ crown_split * .42 + (.63 * fins * facade.y + floors * facade.x) * detail * shading.y;
	vec3 lights = lamp * windows * .94 + tubing * trim;
	lights += ptx_tint.rgb * (windows * .30 * ptx_music.x + trim * (.24 * ptx_music.y + .3 * ptx_wave.z));
	return mix(plaster + lights, window_light * .94 + vec3(.08,.02,.08), facade.z);
}

float hash13n(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}
float noise3n(vec3 p){
	vec3 i = floor(p); vec3 f = fract(p); f = f * f * (3.0 - 2.0 * f);
	float n000 = hash13n(i + vec3(0.0,0.0,0.0)); float n100 = hash13n(i + vec3(1.0,0.0,0.0));
	float n010 = hash13n(i + vec3(0.0,1.0,0.0)); float n110 = hash13n(i + vec3(1.0,1.0,0.0));
	float n001 = hash13n(i + vec3(0.0,0.0,1.0)); float n101 = hash13n(i + vec3(1.0,0.0,1.0));
	float n011 = hash13n(i + vec3(0.0,1.0,1.0)); float n111 = hash13n(i + vec3(1.0,1.0,1.0));
	float nx00 = mix(n000,n100,f.x); float nx10 = mix(n010,n110,f.x);
	float nx01 = mix(n001,n101,f.x); float nx11 = mix(n011,n111,f.x);
	return mix(mix(nx00,nx10,f.y), mix(nx01,nx11,f.y), f.z);
}
vec3 apply_hit_damage_n(vec3 base, vec3 lp, vec4 hit, float seed, float dmg) {
	if (hit.w <= 0.001) return base;
	vec3 d = lp - hit.xyz;
	float nd = length(d) / max(hit.w, 0.001);
	float falloff = 1.0 - smoothstep(0.0, 1.0, nd);
	if (falloff <= 0.001) return base;
	float ang = atan(d.y, d.x + d.z * 0.35);
	float rays = abs(sin(ang * 7.0 + seed * 2.3 + noise3n(lp * 2.5 + vec3(seed)) * 2.0));
	float rays2 = abs(sin(ang * 13.0 - seed * 1.7 + lp.y * 0.8));
	float crack = (smoothstep(0.92,0.995,rays)*0.7 + smoothstep(0.95,0.998,rays2)*0.5) * smoothstep(0.08,0.95,nd) * (1.0 - smoothstep(0.75,1.0,nd));
	float edge = smoothstep(0.72,0.90,nd) * (1.0 - smoothstep(0.90,1.05,nd));
	float n = noise3n(lp * 4.0 + vec3(seed * 3.1));
	float n2 = noise3n(lp * 11.0 - vec3(seed * 1.3));
	vec3 soot = mix(base, vec3(0.08,0.07,0.08), 0.78);
	soot = mix(soot, vec3(0.18,0.12,0.10), n2 * 0.25);
	vec3 outc = mix(base, soot, clamp(falloff * (0.75 + dmg * 0.35), 0.0, 0.95));
	outc *= mix(1.0, 0.35, falloff * (0.55 + 0.45 * n) * 0.55);
	outc = mix(outc, vec3(0.04,0.035,0.04), clamp(crack * (0.7 + dmg * 0.4), 0.0, 0.9));
	outc += mix(vec3(1.0,0.72,0.45), vec3(0.75,0.88,0.95), 0.25) * edge * (0.35 + 0.35 * n2) * (0.6 + dmg * 0.5);
	return outc;
}

void fragment() {
	vec3 col;
	if (abs(facade.z - 0.5) < 0.1) {
		vec3 eye = mat3(INV_VIEW_MATRIX) * VIEW;
		col = tidal_water(grid, eye, SCREEN_UV, TIME * motion, .88);
	} else if (abs(facade.z - 0.25) < 0.1) {
		col = wall_tint * (0.81 + 0.19 * NORMAL.y);
	} else if (abs(facade.z - 0.75) < 0.1) {
		float flute = 1.0 - smoothstep(0.09, 0.18, abs(fract(UV.x * 3.0) - 0.5));
		float cap = step(UV.y, 0.095);
		col = wall_tint + window_light * (0.18 + 0.64 * max(flute, cap));
	} else {
		col = building(UV);
	}
	float dmg = clamp(damage_visual + (hit_local_0.w > 0.001 ? 0.25 : 0.0) + (hit_local_1.w > 0.001 ? 0.15 : 0.0), 0.0, 1.0);
	col = apply_hit_damage_n(col, local_pos, hit_local_0, damage_seed, dmg);
	col = apply_hit_damage_n(col, local_pos, hit_local_1, damage_seed + 17.3, dmg);
	ALBEDO = clamp(col, vec3(0.0), vec3(2.0));
}
