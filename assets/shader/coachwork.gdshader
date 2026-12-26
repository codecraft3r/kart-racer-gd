shader_type spatial;
render_mode unshaded;
#include "res://assets/shader/daylight.gdshaderinc"
#include "res://assets/shader/surface_detail.gdshaderinc"

// One opaque pass, including the rolling and steering wheel assemblies.
// Material and module IDs come from the offline bake, never a texture lookup.
uniform vec4 paint : source_color = vec4(1., .58, .03, 1.);
uniform vec4 trim : source_color = vec4(.13, .98, .96, 1.);
uniform vec4 sign_color : source_color = vec4(1., .78, .12, 1.);
uniform bool rival = false;
uniform vec4 axles;
uniform mat3 suspension = mat3(1.);
uniform vec4 drive; // roll, steer, braking, boost
uniform vec4 dents; // front, rear, -X, +X
uniform int missing = 0;
uniform vec2 door_mount; // absolute X and forward Z of the hinge
uniform vec2 door_swing; // opening in radians, -X then +X
varying vec3 base;
varying vec3 pos;
varying vec4 surface; // paint, glass, chrome, self-lit
varying float stress;
varying float crease;
varying float wheel;
varying float role_id;

mat2 turn(float a) {
	float x = cos(a);
	float y = sin(a);
	return mat2(vec2(x,y), vec2(-y,x));
}

void vertex() {
	int part = int(UV.y + .5);
	int role = int(UV.x + .5);
	role_id = float(role);
	stress = 0.;
	crease = 0.;
	wheel = 0.;
	if (part >= 20 && part <= 23) {
		wheel = 1.;
		vec3 pivot = vec3((part % 2 == 0 ? -1. : 1.) * axles.x, axles.y, part >= 22 ? axles.z : axles.w);
		VERTEX -= pivot;
		mat2 roll = turn(drive.x);
		VERTEX.yz = roll * VERTEX.yz;
		NORMAL.yz = roll * NORMAL.yz;
		if (part >= 22) {
			mat2 yaw = turn(-drive.y);
			VERTEX.xz = yaw * VERTEX.xz;
			NORMAL.xz = yaw * NORMAL.xz;
		}
		// Cancel chassis pitch and roll around the body origin while leaving
		// the tires on the ground plane, including during a steering slide.
		VERTEX = suspension * (VERTEX + pivot);
		NORMAL = suspension * NORMAL;
	} else if ((missing & (1 << part)) != 0) {
		// Degenerate the entire module. No discard or additional draw for a torn panel.
		VERTEX = vec3(0.);
	} else if (part != 7 && dot(dents,dents) > .00001) {
		float depth = VERTEX.z > 0. ? dents.x : dents.y;
		float flank = VERTEX.x < 0. ? dents.z : dents.w;
		float t_end = smoothstep(.54, 1.47, abs(VERTEX.z));
		float t_side = smoothstep(.28, .75, abs(VERTEX.x))
			* (1. - smoothstep(.43, 1.08, abs(VERTEX.z)));
		float end = depth * t_end;
		float side = flank * t_side;
		stress = max(end,side);
		// A hard hit folds the sheet hardest at the dent rim, so keep the crease
		// grain there instead of rippling the whole panel. Light rubs stay flat.
		crease = max(depth * 4. * t_end * (1. - t_end) * smoothstep(.04, .18, depth),
			flank * 4. * t_side * (1. - t_side) * smoothstep(.04, .18, flank));
		float fold = sin(VERTEX.z*23. + VERTEX.x*17. + VERTEX.y*28.);
		VERTEX.z -= sign(VERTEX.z) * (end * .36 + crease * .053 * fold);
		VERTEX.x -= sign(VERTEX.x) * (side * .216 + crease * .056 * fold);
		VERTEX.y += stress * .038 + crease * .056 * fold;
		NORMAL = normalize(NORMAL + vec3(.45,-.65,.28) * (stress * .28 + crease * fold * .62));
	}
	// Keep paint coordinates attached to the steel as the panel swings.
	pos = VERTEX;
	if (part == 5 || part == 6) {
		float angle = part == 5 ? -door_swing.x : door_swing.y;
		if (angle != 0.) {
			vec2 mount = vec2(part == 5 ? -door_mount.x : door_mount.x, door_mount.y);
			mat2 swing = turn(angle);
			VERTEX.xz = mount + swing * (VERTEX.xz - mount);
			NORMAL.xz = swing * NORMAL.xz;
		}
	}
	base = COLOR.rgb;
	surface = vec4(0.);
	if (role == 1 || role == 2) {
		base *= role == 1 ? paint.rgb : trim.rgb;
		surface.x = 1.;
	} else if (role == 3) {
		surface.y = 1.;
	} else if (role == 4) {
		surface.z = 1.;
	} else if (role >= 5) {
		surface.w = 1.;
		if (role == 5) base *= 1.14;
		if (role == 6) base = mix(base * .84, vec3(1.4,.23,.17), drive.z);
		if (role == 8) base = sign_color.rgb;
		// Rims, racing sidewall marks and center locks stay in the original
		// steering and rolling assemblies as tire upgrades are purchased.
		if (role == 9 && (missing & (1 << 15)) == 0) base = trim.rgb;
		if (role == 10 && (missing & (1 << 16)) == 0) base = vec3(.97,.91,.79);
		if (role == 11 && (missing & (1 << 17)) == 0) base = vec3(1.,.50,.065);
		if (role == 12) base = mix(base * .63, vec3(1.45,1.06,.50), drive.w);
	}
}

void fragment() {
	// Stylized clearcoat driven by view direction. Two softboxes and a reflected
	// sunset band are shared by the menu, city and highway without another camera.
	// Project in cab space so finish wear stays registered through steering and drift.
	vec4 micro = sample_surface(pos.xz + pos.y * vec2(.61, .82));
	float rough = clamp(.16 + .24 * micro.b + .42 * crease, .10, .86);
	float coat = surface.x + surface.z * .52;
	vec2 ripple = (micro.xy - .5) * (.046 + crease * .19) * coat;
	vec3 perturb = mat3(VIEW_MATRIX) * mat3(MODEL_MATRIX) * vec3(ripple.x, 0., ripple.y);
	vec3 n = normalize(NORMAL + perturb);
	vec3 N = normalize(mat3(INV_VIEW_MATRIX) * n);
	vec3 sky = mat3(INV_VIEW_MATRIX) * reflect(-VIEW, n);
	float fresnel = 1. - clamp(dot(n,VIEW), 0., 1.);
	float edge = fresnel*fresnel*fresnel;
	float rim = edge * edge;
	float sun = clamp(dot(N,key_direction_world()),0.,1.);
	float up = clamp(.5 + .5*N.y,0.,1.);
	float lamp = smoothstep(.89,.99,abs(dot(sky,vec3(.34,.81,.47))));
	float line = 1.-smoothstep(.02,.093,abs(sky.y-.27+sky.x*.09));
	vec3 ground = vec3(.085,.058,.16);
	vec3 zenith = sky_light(sky);
	vec3 env = mix(ground, zenith, smoothstep(-.16,.06,sky.y));
	vec3 ribbon = line*vec3(.88,.86,1.) + lamp*vec3(.80,.96,1.);
	ribbon *= 1.16 - .74 * rough;
	float fill = .46 + .36*up + .24*sun;
	float ao = .72 + .28*smoothstep(-.18,.24,pos.y);
	float rail = 1. - .14 * (1.-wheel) * (1.-smoothstep(.14,.26,abs(abs(pos.x)-.30))) * smoothstep(-.14,.02,pos.y) * (1.-smoothstep(.02,.30,pos.y));
	ao *= rail * mix(1., micro.a, coat * .14);
	ao *= 1. - .18 * crease * surface.x;
	vec3 horizon_tint = sky_light(vec3(0.));
	// Warm sunset key over a cool sky fill. Kept near neutral so every
	// custom coach colour still reads as itself at chase distance.
	vec3 key = mix(vec3(.95,.98,1.03), vec3(1.03,.99,.94), sun*.6);
	key *= mix(vec3(1.), horizon_tint, .14);
	vec3 col = base * vec3(fill,fill,fill+.074) * ao * key;
	// Enamel clearcoat stays restrained; the horizon streak keeps the
	// paint glossy instead of chalky when the car is small on screen.
	float horizon = 1. - smoothstep(.012,.12,abs(sky.y - .035));
	col += surface.x * (env*(.12+.52*edge) + ribbon*.24 + vec3(.042,.068,.135)*edge
		+ vec3(.18,.22,.32)*rim + horizon_tint * vec3(.34,.31,.24)*horizon*(.24+.30*edge));
	// Chrome swings darker to brighter than enamel so the two materials
	// separate by contrast, not just by hue.
	vec3 chrome = base * (.22 + .85*env + ribbon*.50) + env*.15 + vec3(.10,.12,.16)*rim;
	col = mix(col, chrome, surface.z);
	vec3 glass = vec3(.022,.050,.120) + env*(.25+.40*edge) + ribbon*.23;
	// Reflected sunset band plus a cool roof wash keep the windows legible
	// against both the bodywork and the road.
	glass += horizon_tint * .47 * horizon * (.42 + .24*edge);
	glass += vec3(.08,.23,.32) * smoothstep(.46,1.22,pos.y);
	// A row of silhouetted towers rolls over the windows with the view.
	// Fade before the columns become subpixel. No probe or scene color copy.
	float lane = dot(sky.xz, vec2(13., 18.));
	float footprint = fwidth(lane);
	if (surface.y > .5) {
		float block = fract(floor(lane) * .618 + .33);
		float crown = .20 + .46 * block;
		float tower = 1. - smoothstep(crown - .02, crown + .02, sky.y);
		float close_up = 1. - smoothstep(.085, .36, footprint);
		float trim_line = 1. - smoothstep(.015,.060, abs(fract(lane) - .12));
		float band = 1. - smoothstep(.02, .16, abs(sky.y - .39));
		glass += close_up * (vec3(.39,.15,.21) * band * .42
		    - tower * glass * .36 + tower * trim_line * vec3(.06,.15,.20));
	}
	col = mix(col,glass,surface.y);
	vec3 light = base;
	// Crisp emissive read for lamp lenses according to their baked role id.
	// Role 5 is the front headlamp lens (cool white-blue); role 6 is the
	// rear stop/brake lens (warm red). Other self-lit roles keep their color.
	if (role_id > 4.5 && role_id < 5.5) {
		light = base * 1.32 + vec3(.20,.34,.62) * (.35 + .65*edge);
	} else if (role_id > 5.5 && role_id < 6.5) {
		light = base * 1.24 + vec3(.46,.08,.05) * (.25 + .75*edge) * (1.0 + drive.z * .8);
	} else if (role_id > 11.5 && role_id < 12.5) {
		light = base * 1.18 + vec3(.10,.42,.72) * (.20 + .50*edge) * (.35 + .65*drive.w);
		light += vec3(.40, .67, 1.) * drive.w;
	}
	if (rival && surface.w > .5 && pos.y > .72 && mod(floor(pos.x*19.+pos.y*15.),2.) > .5) {
		light *= .52;
	}
	// Dark rubber and trim pick up a little sky, so tires keep a round read
	// at chase distance. Lamps, rims and sidewalls are already bright.
	float dark = 1. - clamp(max(light.r,max(light.g,light.b)),0.,1.);
	light += env * (.13 + .11*edge) * dark * wheel;
	col = mix(col,light,surface.w);
	// Wear and folded paint belong to the painted bodywork. Glass, chrome and
	// self-lit parts keep their cosmetic glow.
	float wear = stress * surface.x;
	col = mix(col,col*vec3(.44,.43,.53),wear);
	float scuff = crease * surface.x;
	if (scuff > .001) {
		float grain = .5 + .5*sin(pos.z*67. + pos.y*53. + pos.x*41.);
		col += vec3(.085,.079,.066) * (grain * scuff * .5);
	}
	ALBEDO = col;
}
