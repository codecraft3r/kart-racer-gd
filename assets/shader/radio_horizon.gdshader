shader_type spatial;
render_mode unshaded, depth_draw_never, fog_disabled, blend_add, cull_disabled;
#include "res://assets/shader/radio.gdshaderinc"

varying vec3 ray;
void vertex() {
    // Let the depth buffer reject all foreground pixels, including the cab.
    POSITION = vec4(VERTEX.xy, CLIP_SPACE_FAR, 1.);
    ray = mat3(INV_VIEW_MATRIX) * (INV_PROJECTION_MATRIX * POSITION).xyz;
}
void fragment() {
    float h = normalize(ray).y;
    float rim = smoothstep(.005,.17,h) * (1. - smoothstep(.19,.58,h));
    float breath_phase = .5 + .5 * sin(ptx_wave.x * 1.57079633);
    float breath = mix(1.0, .82 + .36 * radio_scurve(breath_phase), radio_scurve(ptx_tint.a * .75 + ptx_wave.w * .25));
    float lift = 1.0 + .10 * radio_scurve(ptx_tint.a) * (ptx_music.x * .25 + ptx_wave.w * .35);
    ALBEDO = ptx_tint.rgb * (.22 * ptx_tint.a) * rim * breath * lift;
    ALPHA = 1.;
}
