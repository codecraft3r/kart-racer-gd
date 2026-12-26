// Shared once per viewport frame. x/y/z/w = bass, mid attacks, highs, onset pulse.
global uniform vec4 ptx_music;
global uniform vec4 ptx_tint; // station RGB, slow harmonic/section energy
global uniform vec4 ptx_wave; // bar phase, moving light amplitude, return, broadband level

float radio_sweep(float position) {
    float band = abs(fract(position * .006 - ptx_wave.x) - .5);
    return (1. - smoothstep(.02, .27, band)) * ptx_wave.y;
}

float radio_scurve(float x) {
    x = clamp(x, 0., 1.);
    return x * x * (3. - 2. * x);
}
