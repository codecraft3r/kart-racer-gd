shader_type spatial;
render_mode unshaded, fog_disabled, depth_draw_never, cull_disabled;

// One logical 3D grid: at 1920x1080, pixel_size=3 yields 640x360 blocks (16:9).
// The shell may also render the world into a low-res SubViewport (grid mode); in
// that case the viewport is already small and we skip block sampling to avoid
// double pixelation while keeping the same grade/haze/vignette finish.
uniform int pixel_size : hint_range(1, 16) = 3;
uniform int grid_scale = 1;
uniform int treatment = 0;
uniform float color_steps : hint_range(4.0, 48.0) = 36.0;
uniform float dither_strength : hint_range(0.0, 1.0) = 0.035;
uniform float contrast : hint_range(0.75, 1.5) = 1.03;
uniform float saturation : hint_range(0.0, 2.0) = 1.04;
uniform vec3 shadow_tint : source_color = vec3(0.22, 0.14, 0.42);
uniform float shadow_tint_strength : hint_range(0.0, 0.6) = 0.06;

// Depth cues. Both are sampled once per pixel block, so the cost is one extra
// texture fetch and a handful of ALU ops on top of a pass that is already running.
uniform sampler2D depth_texture : hint_depth_texture, repeat_disable, filter_nearest;
uniform vec3 haze_color : source_color = vec3(0.36, 0.13, 0.31);
uniform float haze_strength : hint_range(0.0, 1.0) = 0.48;
uniform float haze_start = 28.0;
uniform float haze_end = 210.0;
uniform float haze_desaturate : hint_range(0.0, 1.0) = 0.24;
uniform float vignette_strength : hint_range(0.0, 0.8) = 0.14;

// Crushed blacks read as a void rather than shadow. This lifts the darkest values
// slightly, keeping hue in the foreground instead of clipping the road to black.
uniform float shadow_lift : hint_range(0.0, 1.0) = 0.18;
uniform vec3 shadow_lift_color : source_color = vec3(0.10, 0.07, 0.20);

// Neon clips to the ceiling over ~7.6% of the frame, which flattens every sign and rail.
// A hue-preserving shoulder above the knee restores gradient inside the bright areas
// instead of letting them saturate to a solid block of colour.
uniform float highlight_knee : hint_range(0.4, 0.95) = 0.74;
uniform float highlight_rolloff : hint_range(0.0, 1.0) = 0.50;
uniform float highlight_desaturate : hint_range(0.0, 0.6) = 0.14;

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_nearest;

float bayer4(vec2 position) {
    ivec2 p = ivec2(floor(position));
    int xy = p.x ^ p.y;
    int value = (xy & 1) * 8 + (p.y & 1) * 4 + (xy & 2) + ((p.y & 2) >> 1);
    return float(value) / 16.0;
}

void vertex() {
    POSITION = vec4(VERTEX.xy, 1.0, 1.0);
}

// Hue-preserving highlight shoulder. Applied after the grade, because the saturation
// and contrast expansion pushes bright channels back past 1.0 and re-clips them.
vec3 highlight_shoulder(vec3 c) {
    float peak = max(max(c.r, c.g), c.b);
    if (peak > highlight_knee) {
        float t = (peak - highlight_knee) / max(1e-5, 1.0 - highlight_knee);
        float eased = t / (1.0 + t * 3.0 * highlight_rolloff);
        float target = highlight_knee + eased * (1.0 - highlight_knee);
        c *= target / peak;
        float grey = dot(c, vec3(0.2126, 0.7152, 0.0722));
        c = mix(c, vec3(grey), highlight_desaturate * smoothstep(highlight_knee, 1.0, peak));
    }
    return c;
}

void fragment() {
    float requested = max(1.0, float(pixel_size) / float(max(1, grid_scale)));
    // If the world is already rendered into a low-res viewport (e.g. the shell's
    // 640x360 SubViewport grid), sampling in blocks again would double-pixelate.
    // Keep grading, but sample 1:1 so the existing pixel grid stays crisp.
    float size = VIEWPORT_SIZE.x <= 960.0 ? 1.0 : requested;
    vec2 block = floor(FRAGCOORD.xy / size);
    vec2 sample_coord = block * size + floor(size * 0.5) + 0.5;

    vec2 coord = sample_coord / VIEWPORT_SIZE;
    vec3 color = texture(screen_texture, coord).rgb;

    // Atmospheric perspective: everything past haze_start drifts toward the dusk haze
    // colour and loses saturation, so the near road and the far skyline separate.
    float depth_raw = texture(depth_texture, coord).r;
    vec3 ndc = vec3(coord, depth_raw) * 2.0 - 1.0;
    vec4 view = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
    view.xyz /= view.w;
    float view_depth = -view.z;
    float haze = smoothstep(haze_start, haze_end, view_depth) * haze_strength;
    if (haze > 0.0001) {
        float haze_luma = dot(color, vec3(0.2126, 0.7152, 0.0722));
        vec3 far_color = mix(vec3(haze_luma), color, 1.0 - haze_desaturate);
        color = mix(color, mix(far_color, haze_color, 0.55), haze);
    }

    // Vignette pulls the eye to the road without touching the centre of frame.
    float vignette = smoothstep(0.52, 1.08, distance(coord, vec2(0.5)) * 1.30);
    color *= 1.0 - vignette_strength * vignette;

    // Lift only the darkest values, so mid-tones and highlights stay untouched.
    float lifted = 1.0 - smoothstep(0.0, 0.26, dot(color, vec3(0.2126, 0.7152, 0.0722)));
    color += shadow_lift_color * (shadow_lift * lifted);

    float luma = dot(color, vec3(0.2126, 0.7152, 0.0722));

    if (treatment == 1) {
        // A short halation around saturated lights, sampled at world resolution.
        // The sharp centre sample carries the road markings and distant windows.
        vec2 d = 1.35 / VIEWPORT_SIZE;
        vec3 glow = max(texture(screen_texture, coord + d).rgb - 0.53, vec3(0.0));
        glow += max(texture(screen_texture, coord - d).rgb - 0.53, vec3(0.0));
        glow += max(texture(screen_texture, coord + vec2(d.x, -d.y)).rgb - 0.53, vec3(0.0));
        glow += max(texture(screen_texture, coord + vec2(-d.x, d.y)).rgb - 0.53, vec3(0.0));
        color = mix(vec3(luma), color, 1.09) + glow * 0.19;
        color += vec3(0.018, 0.024, 0.058) * (1.0 - smoothstep(0.03, 0.45, luma));
        color *= vec3(1.04, 1.015, 1.02);
        color = highlight_shoulder(color);
    } else if (treatment == 2) {
        color = mix(vec3(luma), color, 1.18);
        color = color * vec3(1.08, 1.01, 0.91) + vec3(0.065, 0.035, 0.12);
        color = highlight_shoulder(color);
        color = floor(clamp(color, vec3(0.0), vec3(1.0)) * 18.0 + 0.18 + 0.62 * bayer4(block)) / 18.0;
    } else {
        color = mix(vec3(luma), color, saturation);
        color = (color - vec3(0.5)) * contrast + vec3(0.5);

        float shadow_amount = 1.0 - smoothstep(0.08, 0.58, luma);
        vec3 tinted_shadow = color * mix(vec3(1.0), shadow_tint * 2.25, shadow_tint_strength);
        color = mix(color, tinted_shadow, shadow_amount);
        color = highlight_shoulder(color);

        float steps = max(4.0, color_steps);
        float dither = (bayer4(block) - 0.5) * dither_strength;
        color = floor(clamp(color, vec3(0.0), vec3(1.0)) * steps + dither) / steps;
    }

    ALBEDO = clamp(color, vec3(0.0), vec3(1.0));
    ALPHA = 1.0;
}
