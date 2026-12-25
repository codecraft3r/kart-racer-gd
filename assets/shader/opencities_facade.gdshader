shader_type spatial;
render_mode unshaded, cull_disabled;

// Facade material for the OpenCities-derived Vancouver building meshes.
// Vertex attributes: UV = wall bay coordinate / height, COLOR = baked paint,
// TANGENT = (facade code, seed, building height, 1).
uniform int atmosphere = 0;
uniform vec3 sun_direction = vec3(0.28, 0.78, 0.56);

varying vec3 world_pos;
varying vec3 world_normal;
varying vec2 wall_uv;
varying vec2 build_meta;
varying float build_height;
varying vec3 paint_color;

float hash13(vec3 p) {
	return fract(sin(dot(p, vec3(12.9898, 78.233, 37.719))) * 43758.5453);
}

float upTo(float x, float a, float b) {
	return floor(x) * (b - a) + clamp(fract(x) - a, 0.0, b - a);
}

float band(float x, float a, float b, float w) {
	w = max(w, 0.001);
	return (upTo(x + w * 0.5, a, b) - upTo(x - w * 0.5, a, b)) / w;
}

void vertex() {
	paint_color = COLOR.rgb;
	wall_uv = UV;
	// ArrayMesh normalizes tangents, so the loader forwards the baked build
	// metadata through UV2 and the free alpha channel instead.
	build_meta = UV2;
	build_height = COLOR.a * 256.0;
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
	float facade = floor(build_meta.x + 0.5);
	float seed = build_meta.y;
	float tall = max(build_height, 1.0);
	vec3 n = normalize(world_normal);
	vec3 eye = normalize(CAMERA_POSITION_WORLD - world_pos);
	bool roof = wall_uv.y < -0.5;
	bool inner = !roof && dot(n, eye) < 0.0;
	if (inner) n = -n;

	float daylight = atmosphere == 0 ? 1.0 : (atmosphere == 3 ? 0.20 : 0.06);
	float night = atmosphere == 0 ? 0.52 : 0.94;
	vec3 sun_colour = atmosphere == 0 ? vec3(1.0, 0.68, 0.52) :
		(atmosphere == 1 ? vec3(0.29, 0.34, 0.74) :
		(atmosphere == 2 ? vec3(0.22, 0.31, 0.46) : vec3(0.84, 0.21, 0.25)));
	vec3 ambient = atmosphere == 0 ? vec3(0.55, 0.54, 0.70) :
		(atmosphere == 1 ? vec3(0.24, 0.27, 0.52) :
		(atmosphere == 2 ? vec3(0.25, 0.31, 0.47) : vec3(0.43, 0.22, 0.34)));
	float sun = max(dot(n, normalize(sun_direction)), 0.0);
	vec3 light = ambient * (0.82 + 0.18 * n.y) + sun_colour * sun * (0.54 * daylight + 0.10);

	vec3 paint = paint_color;
	paint *= 0.94 + 0.12 * hash13(vec3(seed, 8.1, 2.6));
	vec3 glow_glass = vec3(0.0);
	vec3 lamp_colour = vec3(0.0);
	float pane = 0.0;
	float lamp = 0.0;

	if (roof) {
		float close = 1.0 - smoothstep(160.0, 620.0, length(CAMERA_POSITION_WORLD - world_pos));
		float weather = sin(world_pos.x * 0.43 + seed) * sin(world_pos.z * 0.37 + seed * 0.71);
		paint *= 1.0 + close * 0.045 * weather;
		if (inner) paint *= 0.88;
	} else if (facade > 4.5 && facade < 5.5) {
		// Plain concrete podiums get a restrained storefront band so the
		// street floor still reads as occupied and grounds the towers above.
		float w = fwidth(wall_uv.y / 0.62);
		paint *= 1.0 - 0.22 * band(wall_uv.y / 0.62, 0.0, 0.43, w);
		paint *= mix(0.62, 1.0, smoothstep(0.0, 11.0, wall_uv.y));
		float shop_band = smoothstep(0.55, 0.95, wall_uv.y) * (1.0 - smoothstep(3.35, 3.85, wall_uv.y));
		float shop_bays = band(wall_uv.x * 0.5, 0.08, 0.92, max(fwidth(wall_uv.x * 0.5), 0.001));
		pane = shop_band * shop_bays * 0.82;
		float shop_tint = hash13(vec3(floor(wall_uv.x * 0.5), seed, 1.4));
		glow_glass = mix(vec3(0.07, 0.11, 0.17), vec3(0.86, 0.64, 0.38), 0.34 + 0.48 * shop_tint);
		lamp = 0.28 + 0.52 * shop_tint;
	} else if (facade > 3.5 && facade < 4.5) {
		float w = fwidth(wall_uv.y / 0.9);
		paint *= 1.0 - 0.13 * band(wall_uv.y / 0.9, 0.0, 0.16, w);
		paint *= mix(0.72, 1.0, smoothstep(0.0, 14.0, wall_uv.y));
	} else if (facade > 5.5) {
		paint = mix(paint, vec3(1.0, 0.76, 0.46), 0.42);
		glow_glass = paint * (0.64 + 0.22 * abs(n.x * 0.8 + n.z * 0.6));
		pane = 0.38;
	} else {
		float base = tall > 12.0 ? 4.6 : 0.0;
		float top = tall > 7.0 ? 1.2 : 0.3;
		float span = max(2.6, tall - base - top);
		float floors = max(1.0, floor(span / 3.5 + 0.5));
		vec2 at = vec2(wall_uv.x, (wall_uv.y - base) / span * floors);
		vec2 px = max(fwidth(at), vec2(0.0001));
		float near = 1.0 - smoothstep(0.35, 0.9, max(px.x, px.y));
		vec4 hole = facade < 0.5 ? vec4(0.27, 0.73, 0.28, 0.80) :
			(facade < 1.5 ? vec4(0.035, 0.965, 0.0, 1.0) :
			(facade < 2.5 ? vec4(0.02, 0.98, 0.36, 0.86) : vec4(0.2, 0.8, 0.0, 1.0)));
		float body = smoothstep(-0.02, 0.02, at.y) * (1.0 - smoothstep(floors - 0.02, floors + 0.02, at.y));
		pane = band(at.x, hole.x, hole.y, px.x) * band(at.y, hole.z, hole.w, px.y) * body;

		float tint = hash13(vec3(seed, 5.3, 9.4));
		vec3 glass = tint < 0.35 ? vec3(0.21, 0.29, 0.38) :
			tint < 0.6 ? vec3(0.22, 0.31, 0.34) :
			tint < 0.8 ? vec3(0.15, 0.20, 0.27) : vec3(0.34, 0.45, 0.55);
		float rise = clamp(wall_uv.y / max(tall, 30.0), 0.0, 1.0);
		float graze = pow(1.0 - max(dot(n, eye), 0.0), 3.0);
		vec3 horizon = atmosphere == 0 ? vec3(0.84, 0.44, 0.37) :
			(atmosphere == 1 ? vec3(0.10, 0.20, 0.48) :
			(atmosphere == 2 ? vec3(0.17, 0.28, 0.45) : vec3(0.66, 0.16, 0.26)));
		vec3 mid_sky = atmosphere == 0 ? vec3(0.48, 0.28, 0.56) :
			(atmosphere == 1 ? vec3(0.07, 0.10, 0.32) :
			(atmosphere == 2 ? vec3(0.10, 0.14, 0.29) : vec3(0.42, 0.09, 0.22)));
		vec3 top_sky = atmosphere == 0 ? vec3(0.10, 0.15, 0.43) :
			(atmosphere == 1 ? vec3(0.035, 0.055, 0.24) :
			(atmosphere == 2 ? vec3(0.07, 0.09, 0.20) : vec3(0.25, 0.06, 0.18)));
		vec3 mirrored = mix(mix(horizon, mid_sky, smoothstep(0.0, 0.55, rise)), top_sky,
			smoothstep(0.5, 1.1, rise));
		vec2 cell = floor(at);
		float odd = hash13(vec3(cell, seed));
		glass = mix(glass, mirrored, (facade > 0.5 && facade < 1.5 ? 0.34 : 0.20) + 0.44 * graze + (odd - 0.5) * 0.22 * near);
		if (facade > 0.5 && facade < 1.5)
			glass *= 1.0 - 0.27 * band(at.y, 0.0, 0.24, px.y);
		if (facade > 2.5)
			glass = mix(glass, paint * 0.62, band(at.y, 0.0, 0.32, px.y));

		// Blinds and occasional warm interior lights.
		vec2 within = fract(at);
		if (hash13(vec3(cell.yx, seed + 6.0)) > 0.72)
			glass = mix(glass, vec3(0.70, 0.68, 0.63), near * (facade > 0.5 && facade < 1.5 ? 0.16 : 0.38) * smoothstep(0.5, 0.54, within.y));
		float busy = 0.14 + 0.38 * hash13(vec3(seed, 3.3, 7.7));
		float lod = max(0.0, log2(max(px.x, px.y) * 2.2));
		float step0 = floor(lod);
		for (int i = 0; i < 2; i++) {
			float size = exp2(step0 + float(i));
			vec2 patch = floor(at / size);
			float share = busy * (hash13(vec3(patch.y, seed, 1.1)) > 0.3 ? 1.25 : 0.4);
			float one = step(1.0 - share, hash13(vec3(patch.yx, seed + 3.0))) * (0.55 + 0.45 * hash13(vec3(patch, seed)));
			lamp += (i == 0 ? 1.0 - fract(lod) : fract(lod)) * mix(busy * 0.45, one, 1.0 / (1.0 + 0.3 * (step0 + float(i))));
		}

		if (facade < 0.5 || facade > 1.5)
			glass *= 1.0 - near * 0.42 * max(smoothstep(hole.w - 0.13, hole.w, within.y) * step(hole.w, 0.95), 1.0 - smoothstep(hole.x, hole.x + 0.09, within.x));
		if (facade < 0.5 || (facade > 1.5 && facade < 2.5))
			paint *= 1.0 + 0.10 * band(at.y, hole.z - 0.09, hole.z, px.y) - 0.09 * band(at.y, 0.0, 0.06, px.y);
		if (facade > 0.5 && facade < 1.5)
			paint = mix(paint, vec3(0.55, 0.60, 0.64), 0.55);

		// Shopfronts and lobbies along the street.
		if (base > 0.0 && wall_uv.y < base) {
			float w = fwidth(wall_uv.y);
			float shop = band(wall_uv.x * 0.5, 0.06, 0.94, px.x * 0.5) * smoothstep(0.5 - w, 0.5 + w, wall_uv.y) * (1.0 - smoothstep(3.6 - w, 3.6 + w, wall_uv.y));
			pane = shop;
			glass = mix(vec3(0.16, 0.20, 0.25), vec3(0.80, 0.66, 0.46), 0.42 * hash13(vec3(floor(wall_uv.x * 0.5), seed, 2.0)) * near);
			lamp = 0.3 + 0.6 * hash13(vec3(floor(wall_uv.x * 0.5), seed, 2.0));
		}

		// Sails, geodesic panels and steep model roofs carry the ribbon code in
		// the source data. Soften that pattern into painted seams on non-vertical
		// faces so landmarks read as architecture rather than striped ramps.
		float sloped = smoothstep(0.04, 0.22, n.y) * (1.0 - smoothstep(0.80, 0.97, n.y));
		if (sloped > 0.01 && facade < 3.5) {
			glass = mix(glass, paint * 1.10 + vec3(0.045), sloped * 0.90);
			pane *= mix(1.0, 0.07, sloped);
		}

		// Parapet cap and contact shade make the roofline readable.
		float w = fwidth(wall_uv.y);
		float cap = smoothstep(tall - top - w, tall - top + w, wall_uv.y);
		paint *= 1.0 + 0.10 * cap;
		paint *= 1.0 - 0.16 * smoothstep(tall - top - 0.7 - w, tall - top - 0.1, wall_uv.y) * (1.0 - cap);
		glow_glass = glass;
	}

	vec3 lit = mix(paint * light, glow_glass * (ambient * 0.58 + light * 0.42), pane);
	lit *= mix(0.58, 1.0, smoothstep(0.0, 17.0, max(wall_uv.y, 0.0)));
	// Restrained cyan/magenta bounce from the wet street grounds the facade
	// without adding another light pass in GL Compatibility.
	float street_bounce = exp(-max(wall_uv.y, 0.0) / 6.5);
	float street_side = smoothstep(-0.55, 0.55,
		sin(world_pos.x * 0.034 + seed * 0.71) * sin(world_pos.z * 0.029 + seed * 0.37));
	vec3 bounce_a = atmosphere == 0 ? vec3(0.04, 0.55, 0.72) : vec3(0.03, 0.42, 0.62);
	vec3 bounce_b = atmosphere == 0 ? vec3(0.90, 0.10, 0.42) : vec3(0.74, 0.08, 0.40);
	lit += mix(bounce_a, bounce_b, street_side) * street_bounce * (0.10 + 0.11 * night) * paint * (1.0 - pane);
	if (!roof)
		lit += paint * vec3(0.55, 0.36, 0.19) * night * exp(-max(wall_uv.y, 0.0) / 7.0) * (1.0 - pane);
	if (!roof && tall > 82.0 && hash13(vec3(seed, 9.0, 1.0)) > 0.46) {
		float crown = smoothstep(tall - 18.0, tall, wall_uv.y);
		lit += mix(vec3(1.0, 0.84, 0.62), vec3(0.80, 0.88, 1.0), step(0.78, hash13(vec3(seed, 1.0, 8.0)))) * crown * night * 0.34;
	}
	lamp_colour = mix(vec3(1.0, 0.72, 0.40), vec3(0.86, 0.90, 0.92), hash13(vec3(seed, 2.9, 5.1)));
	lit += lamp_colour * pane * lamp * night;
	if (facade > 5.5) lit = mix(lit, glow_glass * (0.50 + 0.35 * night), 0.75);
	ALBEDO = clamp(lit, vec3(0.0), vec3(1.45));
}
