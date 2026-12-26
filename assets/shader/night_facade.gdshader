shader_type spatial;
#include "res://assets/shader/radio.gdshaderinc"
render_mode unshaded;

uniform vec3 base_tint;
uniform vec3 accent;
varying vec2 grid;
varying vec3 window_light;
varying vec2 shading;
varying vec3 wall_tint;
varying flat vec3 facade;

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
}

vec3 harbor(vec2 p, vec3 view_dir) {
	// Distant lights stay on their horizon bearings. Break up their
	// reflections with short world-space ripples and fade subpixel detail.
	float across = view_dir.z / max(abs(view_dir.x), 0.18);
	float fade = 1.0 - smoothstep(0.8, 3.4, fwidth(p.x));
	float cell = floor(p.x * 0.78);
	float drift = floor(p.y * 0.16);
	float wave = fract(cell * 0.618 + drift * 0.22);
	float ripple = fract(cell * 0.37 + drift * 0.57);
	// Irregular spacing/offset breaks stripe cadence while keeping highlights
	// anchored to their world-space water cells.
	float column = across * (6.1 + ripple * 1.5) + (wave - 0.5) * 0.62 * fade + (ripple - 0.5) * 0.28;
	float cid = floor(column);
	float tone = fract(cid * 0.376 + floor(p.x * 0.21) * 0.13);
	float slot = abs(fract(column) - 0.5);
	float width = 0.045 + 0.085 * (1.0 - fade) + 0.04 * wave;
	float glint = 1.0 - smoothstep(width, width + 0.16, slot);
	// Broken world-space segments keep reflections from reading as bars.
	float seg = fract(cell * 0.19 + cid * 0.43 + drift * 0.09);
	float broken = smoothstep(0.16, 0.38, seg) * (1.0 - smoothstep(0.82, 0.97, seg));
	glint *= mix(0.32, broken, fade);

	vec3 pool = mix(vec3(0.018, 0.062, 0.105), vec3(0.072, 0.042, 0.145), smoothstep(-14.0, 46.0, p.x));
	pool += (vec3(-0.006, 0.012, 0.016)) * (wave - 0.5) * fade;

	vec3 light = mix(vec3(0.10, 0.72, 0.86), vec3(0.94, 0.18, 0.46), step(0.35, tone));
	light = mix(light, vec3(1.0, 0.58, 0.26), step(0.76, tone));
	light *= 0.78 + 0.22 * step(0.52, ripple); // separate neighbouring hits
	float sparkle = glint * (0.08 + fade * (0.16 + 0.62 * wave * (0.55 + 0.45 * broken)));

	// Warm narrow dusk-sun reflection, biased toward the sunlit (-X) bearing.
	float sun_side = 1.0 - smoothstep(-0.30, 0.10, view_dir.x);
	float sun_offset = (across - 0.05) * 5.2;
	float sun_band = exp(-sun_offset * sun_offset);
	float sun_break = 0.60 + 0.40 * smoothstep(0.20, 0.58, fract(cell * 0.27 + drift * 0.13 + ripple * 0.17));
	float sun = sun_side * sun_band * (0.085 + 0.17 * fade) * sun_break;

	return pool + light * sparkle + vec3(1.0, 0.50, 0.18) * sun;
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
	plaster *= 1. - pane.x * pane.y * detail * .37;
	// Reflect a band of sunset in the high glass, broken by the window grid.
	float reflection = (1. - smoothstep(.0,.28,abs(uv.y - .32 + (uv.x - .5) * .18)));
	plaster += reflection * vec3(.17,.022,.076) * pane.x * pane.y * detail;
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

void fragment() {
	if (abs(facade.z - 0.5) < 0.1) {
		// North and south banks use the other axis for their light streaks.
		vec3 eye = mat3(INV_VIEW_MATRIX) * VIEW;
		bool across_z = facade.y > .5;
		ALBEDO = harbor(across_z ? grid.yx : grid, across_z ? eye.zyx : eye);
	} else if (abs(facade.z - 0.25) < 0.1) {
		ALBEDO = wall_tint * (0.81 + 0.19 * NORMAL.y);
	} else if (abs(facade.z - 0.75) < 0.1) {
		float flute = 1.0 - smoothstep(0.09, 0.18, abs(fract(UV.x * 3.0) - 0.5));
		float cap = step(UV.y, 0.095);
		ALBEDO = wall_tint + window_light * (0.18 + 0.64 * max(flute, cap));
	} else {
		ALBEDO = building(UV);
	}
}
