shader_type canvas_item;
render_mode unshaded;

// Only the garage preview uses this background. Its foreground is the same
// paused, single-frame vehicle viewport that the title screen uses.
uniform bool impact = false;

float thin_line(float d, float width) {
	return 1. - smoothstep(width, width + max(fwidth(d), .001), abs(d));
}

void fragment() {
	vec4 car = texture(TEXTURE, UV);
	vec2 p = (UV - .5) * vec2(2., 1.);
	vec3 ice = vec3(.10,.78,.93);
	vec3 rose = vec3(.96,.13,.47);
	vec3 neon = mix(ice,rose,smoothstep(-.6,.65,p.x));
	if (impact) neon = mix(neon,vec3(1.,.42,.07),.67);
	vec3 bg = vec3(.024,.053,.125);
	float glow = 1. / (1. + 8. * dot(p*vec2(.66,1.35),p*vec2(.66,1.35)));
	bg += glow * (neon*.25 + vec3(.076,.051,.15));
	float ground = p.y - .12;
	float edge = .92-abs(p.x);
	if (ground < 0.) {
		float rail = abs(p.x) - .75 - .24*p.y;
		float diffuser = 1.-smoothstep(.11,.155,abs(rail));
		bg += neon * (.071*diffuser+.45*thin_line(rail,.004)+.16*thin_line(rail-.036,.002));
		float fins = step(.44,abs(p.x)) * step(.84,fract((p.y-abs(p.x)*.09)*21.));
		bg += neon*.08*fins*diffuser;
	} else {
		float depth = .82/(ground+.16);
		vec2 tile = vec2(p.x*depth,depth);
		vec2 grid = abs(fract(tile-.5)-.5) / max(fwidth(tile),vec2(.001));
		float seams = 1.-smoothstep(.12,.95,min(grid.x,grid.y));
		bg *= .62;
		bg += neon * (.041+.08*seams) * min(1.,ground*8.);
		float disk = length(vec2(p.x*.93,(p.y-.248)*4.9));
		bg += neon * (.25*thin_line(disk-.665,.005)+.10*thin_line(disk-.695,.004));
	}
	bg += neon * (.038/(1.+25.*abs(ground)) + .39*thin_line(ground,.002));
	float feather = smoothstep(0.,.14,min(1.-abs(p.x),.5-abs(p.y)));
	bg = mix(vec3(.043,.082,.171),bg,feather);
	COLOR = vec4(mix(bg, car.rgb,car.a),1.);
}
