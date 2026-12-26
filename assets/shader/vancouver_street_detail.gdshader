shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque;

#include "res://assets/shader/daylight.gdshaderinc"
#include "res://assets/shader/surface_detail.gdshaderinc"
uniform int atmosphere = 0;

varying vec4 v_color;
varying vec2 cloth_uv;

void vertex() {
	v_color = COLOR;
	cloth_uv = vec2(VERTEX.x + VERTEX.z, VERTEX.y);
}

void fragment() {
	vec3 col = v_color.rgb;
	float daylight = atmosphere == 0 ? 1.0 : (atmosphere == 3 ? 0.78 : 0.68);
	if (atmosphere == 3) {
		col *= vec3(1.02, 0.86, 0.92);
	}
	// Cloth only: thin pennants scatter the warm key through the unlit side.
	float cloth = 1. - smoothstep(.5, .8, v_color.a);
	if (cloth > .5) col *= sample_surface(cloth_uv).a;
	vec3 eye = mat3(INV_VIEW_MATRIX) * VIEW;
	float backlight = max(0., dot(-eye, key_direction_world()));
	ALBEDO = col * daylight + cloth * col * sky_light(vec3(0.)) * (.12 + .42 * backlight);
}
