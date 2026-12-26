shader_type spatial;
render_mode unshaded, depth_draw_never, cull_disabled, blend_add;
#include "res://assets/shader/radio.gdshaderinc"
uniform sampler2D halo : filter_linear_mipmap;
varying vec3 lamp_world;
void vertex() {
    lamp_world = MODEL_MATRIX[3].xyz;
    MODELVIEW_MATRIX = mat4(vec4(1.,0.,0.,0.), vec4(0.,1.,0.,0.), vec4(0.,0.,1.,0.), MODELVIEW_MATRIX[3]);
}
void fragment() {
    float sweep = radio_sweep(lamp_world.z + lamp_world.x * .12);
    float drive = radio_scurve(clamp(ptx_wave.w * .75 + ptx_wave.y * .45, 0., 1.));
    float pulse = 1.0 + sweep * (.45 + .85 * drive);
    float accent = ptx_music.w * (.30 + .25 * drive) + ptx_music.x * (.16 + .10 * drive);
    ALBEDO = (COLOR.rgb + ptx_tint.rgb * (.28 * accent + .12 * ptx_tint.a)) * pulse;
    ALPHA = COLOR.a * texture(halo, UV).a * (1.0 + sweep * .16 * drive);
}
