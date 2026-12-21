shader_type spatial;
render_mode unshaded, cull_disabled;

uniform int atmosphere = 0;
varying vec3 finish_color;

void vertex() {
	vec3 pigment = COLOR.rgb;
	float high = max(pigment.r, max(pigment.g, pigment.b));
	float low = min(pigment.r, min(pigment.g, pigment.b));
	// Keep vivid sign lettering and amber glass above the surrounding stucco.
	float colored = smoothstep(0.16, 0.63, high - low);
	float lamp = smoothstep(0.52, 1.0, high) * colored;
	float floor_fill = smoothstep(0.0, 7.5, VERTEX.y);
	vec3 exterior = mix(vec3(.65, .61, .79), vec3(.94, .86, .94), floor_fill);
	vec3 night = mix(vec3(.25, .31, .54), vec3(.38, .45, .65), floor_fill);
	vec3 lockdown = mix(vec3(.42, .24, .40), vec3(.61, .35, .52), floor_fill);
	vec3 grade = atmosphere == 0 ? exterior : (atmosphere == 3 ? lockdown : night);
	finish_color = pigment * mix(grade, vec3(1.0), lamp * .88);
}

void fragment() {
	ALBEDO = finish_color;
}
