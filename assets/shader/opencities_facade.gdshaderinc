// Facade material for the OpenCities-derived Vancouver building meshes.
// Vertex attributes: UV = wall bay coordinate / height, COLOR = baked paint,
// TANGENT = (facade code, seed, building height, 1).
#ifdef SERVICE_LANES
uniform vec4 service_lanes[3];
#endif
#include "res://assets/shader/radio.gdshaderinc"
uniform int atmosphere = 0;
#include "res://assets/shader/daylight.gdshaderinc"
#include "res://assets/shader/surface_detail.gdshaderinc"

varying vec3 world_pos;
varying vec3 world_normal;
varying vec2 wall_uv;
varying vec2 build_meta;
varying float build_height;
varying vec3 paint_color;
varying vec2 district_weight;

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

// Keep the warm window light behind the shelf edges and door frames.
// Reuse the bay coordinates so detail stays fixed as the camera passes.
float shop_light(vec2 uv, float variation, float shelves, float frame, float close) {
    float column = floor(uv.x * 12.0);
    float stock_h = .04 + .15 * fract((column + variation) * 3.819);
    float stock = step(.15, fract(uv.x * 12.0)) * step(.25, uv.y)
        * step(uv.y, .25 + stock_h) * step(.11, uv.x) * step(uv.x, .89);
    float door = 1.0 - smoothstep(.008, .019, abs(uv.x - .5));
    float transom = 1.0 - smoothstep(.012, .026, abs(uv.y - .73));
    float shade = max(max(door, transom), max(frame, max(stock * .75, shelves)));
    return mix(.84, (.44 + .55 * uv.y) * (1.0 - .84 * shade), close);
}

void vertex() {
	paint_color = COLOR.rgb;
	wall_uv = UV;
	// ArrayMesh normalizes tangents, so the loader forwards the baked build
	// metadata through UV2 and the free alpha channel instead.
	build_meta = UV2;
	build_height = COLOR.a * 256.0;
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	district_weight = vec2(
			1.0 - smoothstep(90.0, 245.0, distance(world_pos.xz, vec2(666.62, -155.81))),
			1.0 - smoothstep(110.0, 275.0, distance(world_pos.xz, vec2(503.05, -615.05))));
	world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
#ifdef SERVICE_LANES
	if (world_pos.y < 5.4) {
		for (int i = 0; i < 3; i++) {
			vec4 lane = service_lanes[i];
			vec2 delta = world_pos.xz - lane.xy;
			if (dot(lane.zw, lane.zw) > 0.5 && abs(dot(delta, lane.zw)) < 25.0 &&
					abs(dot(delta, vec2(lane.w, -lane.z))) < 4.85) {
				discard;
			}
		}
	}
#endif
	float facade = floor(build_meta.x + 0.5);
	float seed = build_meta.y;
	float tall = max(build_height, 1.0);
	vec3 n = normalize(world_normal);
	vec3 eye = normalize(CAMERA_POSITION_WORLD - world_pos);
	float cam_dist = length(CAMERA_POSITION_WORLD - world_pos);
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
	float sun = max(dot(n, key_direction_world()), 0.0);
	vec3 light = ambient * (0.82 + 0.18 * n.y) + sun_colour * sun * (0.54 * daylight + 0.10);

	vec3 paint = paint_color;
	// Grade only street-facing lower floors, centred on the clock and Canada Place.
	float base_weight = roof ? 0.0 : 1.0 - smoothstep(5.0, 22.0, wall_uv.y);
	float old_town = base_weight * district_weight.x;
	float harbour = base_weight * district_weight.y;
	paint = mix(paint, paint * vec3(0.92, 0.43, 0.31) + vec3(0.065, 0.02, 0.013), old_town);
	paint = mix(paint, paint * vec3(0.44, 0.76, 0.95) + vec3(0.02, 0.07, 0.09), harbour);
	paint *= 0.94 + 0.12 * hash13(vec3(seed, 8.1, 2.6));
	vec3 glow_glass = vec3(0.0);
	vec3 lamp_colour = vec3(0.0);
	float pane = 0.0;
	float lamp = 0.0;
	float storefront = 0.0;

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
		float shop_close = 1.0 - smoothstep(70.0, 260.0, cam_dist);
		float bay = floor(wall_uv.x * 0.22 + seed * 0.17);
		float bay_f = fract(wall_uv.x * 0.22 + seed * 0.17);
		float wall_var = 0.93 + 0.10 * hash13(vec3(bay, seed, 11.0));
		wall_var *= 1.0 - 0.06 * step(0.84, bay_f) * shop_close;
		paint *= wall_var;
		float shop_band = smoothstep(0.55, 0.95, wall_uv.y) * (1.0 - smoothstep(3.35, 3.85, wall_uv.y));
		vec2 su = vec2(wall_uv.x * 0.5, (wall_uv.y - 0.8) / 2.7);
		vec2 sid = floor(su);
		vec2 sf = fract(su);
		float shop_bays = band(su.x, 0.08, 0.92, max(fwidth(su.x), 0.001));
		pane = shop_band * shop_bays;
		float kind = hash13(vec3(sid.x, seed, 6.2));
		float shop_tint = hash13(vec3(sid.x, seed, 1.4));
		float is_case = step(0.62, kind);
		float is_cafe = step(kind, 0.34);
		float lit_shop = step(mix(0.30, 0.46, is_case), hash13(vec3(sid.x, seed, 4.7)));
		float frame = max(step(sf.x, 0.04), step(0.96, sf.x));
		frame = max(frame, max(step(sf.y, 0.05), step(0.95, sf.y)));
		frame = max(frame, step(abs(sf.x - 0.5), 0.018) * step(0.42, sf.y) * (1.0 - is_case));
		float awning = is_cafe * step(0.78, sf.y) * step(sf.y, 0.96) * step(0.06, sf.x) * step(sf.x, 0.94);
		float stripe = step(0.5, fract(sf.x * 5.0 + sid.x * 0.3));
		vec3 awning_col = mix(vec3(0.62, 0.18, 0.16), vec3(0.86, 0.78, 0.62), stripe);
		float shelves = step(0.22, sf.y) * step(sf.y, 0.26) * step(0.12, sf.x) * step(sf.x, 0.88);
		shelves += step(0.48, sf.y) * step(sf.y, 0.51) * step(0.58, sf.x) * step(sf.x, 0.90);
		shelves += step(0.10, sf.y) * step(sf.y, 0.18) * step(0.14, sf.x) * step(sf.x, 0.42) * step(0.45, hash13(vec3(sid.x, 2.0, seed)));
		shelves = max(shelves, is_case * step(0.34, sf.y) * step(sf.y, 0.38) * step(0.10, sf.x) * step(sf.x, 0.90));
		shelves = max(shelves, is_case * step(0.62, sf.y) * step(sf.y, 0.66) * step(0.10, sf.x) * step(sf.x, 0.52));
		float recess = smoothstep(0.0, 0.10, sf.x) * smoothstep(0.0, 0.10, 1.0 - sf.x) * smoothstep(0.0, 0.10, sf.y);
		vec3 shop_interior = mix(vec3(0.05, 0.07, 0.10), vec3(0.30, 0.21, 0.14), lit_shop);
		shop_interior = mix(shop_interior, vec3(0.10, 0.12, 0.14) + vec3(0.22, 0.20, 0.18) * lit_shop, is_case);
		shop_interior += vec3(0.96, 0.64, 0.34) * lit_shop * (0.32 + 0.28 * (1.0 - sf.y)) * mix(1.0, 0.72, is_case);
		shop_interior *= 1.0 - 0.55 * shelves * shop_close;
		shop_interior *= mix(0.72, 1.0, recess);
		glow_glass = mix(shop_interior, mix(vec3(0.10, 0.15, 0.20), vec3(0.88, 0.66, 0.38), 0.28 + 0.48 * shop_tint), 0.16);
		glow_glass = mix(glow_glass, glow_glass * vec3(0.74, 0.80, 0.86) + vec3(0.03, 0.04, 0.06), (1.0 - lit_shop) * 0.35);
		paint = mix(paint, paint * 0.42, frame * pane * shop_close);
		paint = mix(paint, awning_col * (0.55 + 0.25 * lit_shop), awning * pane * shop_close * 0.85);
		pane *= mix(0.92, 0.76, frame * shop_close);
		pane *= 1.0 - awning * 0.92;
		lamp = mix(0.05, 0.30 + 0.50 * shop_tint + 0.10 * is_cafe, lit_shop);
		lamp *= shop_light(sf, shop_tint, shelves, frame, shop_close);
		storefront = max(storefront, pane);
	} else if (facade > 3.5 && facade < 4.5) {
		float w = fwidth(wall_uv.y / 0.9);
		paint *= 1.0 - 0.13 * band(wall_uv.y / 0.9, 0.0, 0.16, w);
		paint *= mix(0.72, 1.0, smoothstep(0.0, 14.0, wall_uv.y));
		float bay4 = floor(wall_uv.x * 0.18 + seed * 0.13);
		paint *= 0.95 + 0.08 * hash13(vec3(bay4, seed, 12.3));
		paint *= 1.0 - 0.04 * step(0.86, fract(wall_uv.x * 0.18 + seed * 0.13)) * (1.0 - smoothstep(120.0, 320.0, cam_dist));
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
		float mirror_mix = (facade > 0.5 && facade < 1.5 ? 0.30 : 0.18) + 0.36 * graze + (odd - 0.5) * 0.10 * near;
		glass = mix(glass, mirrored, clamp(mirror_mix, 0.05, 0.72));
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
			float shop_close = 1.0 - smoothstep(60.0, 220.0, cam_dist);
			vec2 su = vec2(wall_uv.x * 0.5, (wall_uv.y - 0.5) / 3.1);
			vec2 sid = floor(su);
			vec2 sf = fract(su);
			float shop = band(su.x, 0.06, 0.94, px.x * 0.5) * smoothstep(0.5 - w, 0.5 + w, wall_uv.y) * (1.0 - smoothstep(3.6 - w, 3.6 + w, wall_uv.y));
			pane = shop;
			float kind = hash13(vec3(sid.x, seed, 13.2));
			float is_case = step(0.64, kind);
			float is_cafe = step(kind, 0.32);
			float lit_shop = step(mix(0.34, 0.48, is_case), hash13(vec3(sid.x, seed, 2.0)));
			float frame = max(step(sf.x, 0.05), step(0.95, sf.x));
			frame = max(frame, max(step(sf.y, 0.06), step(0.94, sf.y)));
			frame = max(frame, step(abs(sf.x - 0.5), 0.02) * step(0.40, sf.y) * (1.0 - is_case));
			float awning = is_cafe * step(0.80, sf.y) * step(sf.y, 0.96) * step(0.08, sf.x) * step(sf.x, 0.92);
			float stripe = step(0.5, fract(sf.x * 4.5 + sid.x * 0.4));
			vec3 awning_col = mix(vec3(0.58, 0.16, 0.14), vec3(0.84, 0.76, 0.60), stripe);
			float shelves = step(0.24, sf.y) * step(sf.y, 0.28) * step(0.12, sf.x) * step(sf.x, 0.86);
			shelves += step(0.52, sf.y) * step(sf.y, 0.55) * step(0.58, sf.x) * step(sf.x, 0.90);
			shelves += step(0.12, sf.y) * step(sf.y, 0.20) * step(0.16, sf.x) * step(sf.x, 0.44) * step(0.5, hash13(vec3(sid.x, 7.0, seed)));
			shelves = max(shelves, is_case * step(0.36, sf.y) * step(sf.y, 0.40) * step(0.10, sf.x) * step(sf.x, 0.90));
			float recess = smoothstep(0.0, 0.10, sf.x) * smoothstep(0.0, 0.10, 1.0 - sf.x) * smoothstep(0.0, 0.10, sf.y);
			vec3 interior = mix(vec3(0.06, 0.08, 0.11), vec3(0.31, 0.22, 0.14), lit_shop);
			interior = mix(interior, vec3(0.10, 0.12, 0.14) + vec3(0.20, 0.19, 0.17) * lit_shop, is_case);
			interior += vec3(0.95, 0.64, 0.36) * lit_shop * (0.32 + 0.28 * (1.0 - sf.y)) * mix(1.0, 0.74, is_case);
			interior *= 1.0 - 0.60 * shelves * shop_close;
			interior *= mix(0.74, 1.0, recess);
			glass = mix(interior, vec3(0.14, 0.19, 0.24), 0.16);
			glass = mix(glass, glass * vec3(0.72, 0.78, 0.84) + vec3(0.03, 0.04, 0.06), (1.0 - lit_shop) * 0.35);
			paint = mix(paint, paint * 0.42, frame * pane * shop_close);
			paint = mix(paint, awning_col * (0.56 + 0.24 * lit_shop), awning * pane * shop_close * 0.82);
			pane *= mix(0.94, 0.76, frame * shop_close);
			pane *= 1.0 - awning * 0.92;
			lamp = mix(0.05, 0.28 + 0.52 * hash13(vec3(sid.x, seed, 2.0)) + 0.10 * is_cafe, lit_shop);
			lamp *= shop_light(sf, kind, shelves, frame, shop_close);
			storefront = max(storefront, pane);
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

	vec2 wall_axis = abs(n.x) > abs(n.z) ? world_pos.zy : world_pos.xy;
	vec4 detail_map = sample_surface(roof ? world_pos.xz : wall_axis);
	vec2 slope = (detail_map.rg - .5) * .36;
	vec3 bump = roof ? vec3(slope.x, 0., slope.y) :
		(abs(n.x) > abs(n.z) ? vec3(0., slope.y, slope.x) : vec3(slope, 0.));
	float relief = dot(bump, key_direction_world()) * daylight * .52;
	float footing = roof ? 0. : .19 * (1. - smoothstep(.05, .88, wall_uv.y));
	paint *= (1. + relief - footing) * mix(1., detail_map.a, .78);
	vec3 reflection = reflect(-eye, n);
	float edge_light = .04 + .48 * grazing(abs(dot(n, eye)));
	glow_glass += sky_light(reflection) * edge_light * (.82 - .25 * detail_map.b) * (0.78 + 0.22 * (1.0 - pane));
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
	lamp_colour = mix(lamp_colour, vec3(0.20, 0.91, 1.0), harbour);
	float lift = radio_sweep(world_pos.z + world_pos.x * .5 + wall_uv.y * .7);
	float music_gate = 0.35 + 0.65 * night;
	float pulse = 0.65 + 0.65 * lift;
	float shop_mask = clamp(storefront * 2.0, 0.0, 1.0);
	float window_mask = pane * (1.0 - shop_mask);
	lit += lamp_colour * pane * lamp * (night * 0.72 + 0.16 * max(old_town, harbour));
	lit += ptx_tint.rgb * music_gate * pane * lamp * (
		shop_mask * pulse * (0.09 + 0.60 * ptx_music.y + 0.24 * lift) +
		window_mask * pulse * (0.03 + 0.34 * ptx_music.z) * (0.55 + 0.45 * smoothstep(0.18, 0.75, lamp)));
	lit += ptx_tint.rgb * music_gate * street_bounce * (0.04 * ptx_music.y + 0.05 * ptx_wave.w) * (0.6 + 0.4 * lift);
	if (facade > 5.5) lit = mix(lit, glow_glass * (0.50 + 0.35 * night), 0.75);
	ALBEDO = clamp(lit, vec3(0.0), vec3(1.45));
}
