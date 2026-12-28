shader_type spatial;
render_mode unshaded, cull_back;
#include "res://assets/shader/daylight.gdshaderinc"

// Skeletal-style swing driven per passenger (set once per frame, no per-frame allocations).
// limb id is encoded in UV.y: 0=static, 1=left leg, 2=right leg, 3=left arm, 4=right arm.
// pivot is encoded as vec3(UV2.x, UV2.y, UV.x).
uniform float swing = 0.0;
uniform bool seated = false;

varying flat vec3 v_world_normal;
varying vec3 v_local_pos;

void vertex() {
	float limb = UV.y;
	vec3 p = VERTEX;
	vec3 n = NORMAL;
	if (limb > 0.5) {
		vec3 pivot = vec3(UV2.x, UV2.y, UV.x);
		float angle = swing;
		if (limb < 1.5) {
			angle = swing;            // left leg
		} else if (limb < 2.5) {
			angle = -swing;           // right leg
		} else if (limb < 3.5) {
			angle = -swing * 0.75;    // left arm
		} else {
			angle = swing * 0.75;     // right arm
		}
		// Keep legs inside the footwell and hands forward on the lap.
		if (seated) angle = limb < 2.5 ? -0.94 : -0.48;
		float c = cos(angle);
		float s = sin(angle);
		vec3 d = p - pivot;
		p = pivot + vec3(d.x, c * d.y - s * d.z, s * d.y + c * d.z);
		n = vec3(n.x, c * n.y - s * n.z, s * n.y + c * n.z);
	}
	VERTEX = p;
	NORMAL = normalize(n);
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_local_pos = p;
}

void fragment() {
	vec3 n = normalize(v_world_normal);
	vec3 base_col = COLOR.rgb;

	// Sunset key over a cool fill, matched to the cab's dusk read.
	vec3 sun_dir = key_direction_world();
	float sun = clamp(dot(n, sun_dir), 0.0, 1.0);
	float up = clamp(0.5 + 0.5 * n.y, 0.0, 1.0);
	vec3 key = vec3(1.04, 0.96, 0.86);
	vec3 fill = vec3(0.56, 0.62, 0.82);
	vec3 lit = mix(fill, key, 0.34 + 0.66 * sun);

	// Contact shadow grounds the feet; underside darkening keeps boxy folds readable.
	float foot_ao = smoothstep(0.02, 0.58, v_local_pos.y);
	float under_ao = mix(0.76, 1.0, up);
	float ao = mix(0.58, 1.0, foot_ao) * under_ao;

	// Warm materials (skin/leather) keep warmer shadows; cooler cloth stays crisper.
	float warmth = clamp((base_col.r - base_col.b) * 1.25, 0.0, 1.0);
	float luma = dot(base_col, vec3(0.299, 0.587, 0.114));
	float dark_detail = 1.0 - smoothstep(0.06, 0.22, luma);
	vec3 shadow_tint = mix(vec3(0.72, 0.76, 0.90), vec3(0.90, 0.78, 0.68), warmth * 0.55);
	float shade = mix(0.62, 1.0, 0.35 + 0.65 * sun);

	// Subtle sunset rim separates silhouettes at close distance without blowing highlights.
	float fresnel = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	float rim = fresnel * fresnel * (0.05 + 0.10 * (1.0 - up));

	vec3 col = base_col * mix(shadow_tint, lit, shade) * ao;
	// A small warm edge and a touch of lift on dark accessories preserves read.
	vec3 ambient = sky_light(vec3(0., .18, 0.));
	col *= mix(vec3(1.), ambient, .22);
	col += ambient * rim * .20;
	col += base_col * dark_detail * (0.05 * up);

	ALBEDO = clamp(col, vec3(0.0), vec3(1.0));
	ROUGHNESS = 0.9;
}
