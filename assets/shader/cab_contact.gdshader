shader_type spatial;
render_mode unshaded, world_vertex_coords, depth_draw_never, cull_disabled;

global uniform float ptx_contact_y;
uniform vec4 tube : source_color = vec4(.04,.82,1.,1.);
uniform vec3 lamps = vec3(.0); // brake, boost, speed
uniform sampler2D road_grain : repeat_enable, filter_linear_mipmap;
varying vec2 asphalt;
varying vec2 local;
varying float contact;

void vertex() {
	// Project onto the active road datum independently
	// of the animated body roll, so the light stays flush with the tarmac.
	vec3 offset = VERTEX - MODEL_MATRIX[3].xyz;
	local = vec2(dot(offset, MODEL_MATRIX[0].xyz), dot(offset, MODEL_MATRIX[2].xyz));
	contact = 1. - smoothstep(.22, .92, MODEL_MATRIX[3].y);
	asphalt = VERTEX.xz;
	VERTEX.y = ptx_contact_y;
}

void fragment() {
	vec2 q = abs(local);
	vec2 delta = max(q - vec2(.54,1.18), vec2(0.));
	float radius = length(delta);
	float shadow = 1. - smoothstep(.02, .62, radius);
	float tread = (1. - smoothstep(.0, .18, radius)) * (smoothstep(.34, .54, q.x) * (1. - smoothstep(.13, .35, abs(q.y - .89))));
	vec3 rough = texture(road_grain, asphalt * vec2(.095, .26)).rgb;
	float wet = clamp(.36 + rough.r + (rough.g - .5) * .92, .20, 1.);
	float ground = (1. - smoothstep(.14, .78, radius)) * smoothstep(.03, .24, radius);
	// Two broken columns trail the lenses. Under braking they extend towards the camera.
	float rear = -local.y - 1.35;
	float dx = (q.x - .65 + (rough.r - .5) * .085);
	float stripe = 1. / (1. + dx * dx * 67.);
	float tail = smoothstep(-.23,.02,rear) * (1. - smoothstep(.01, .82 + lamps.x * .88, rear));
	float pool = wet * ground * tube.a * (.62 + .18 * lamps.z);
	float red = tail * stripe * wet * (.60 + .74 * lamps.x);
	float jet = lamps.y * tail * (1. - smoothstep(.04, .42, q.x)) * wet;
	float opacity = clamp(shadow * 1.08 + tread * .34 + pool + red + jet, .0, .99);
	vec3 light = tube.rgb * pool + vec3(1.36,.020,.10) * red + vec3(.22,.74,1.05) * jet;
	ALBEDO = (vec3(.004,.004,.018) * (shadow + tread * .55) + light) / max(.01,opacity);
	ALPHA = opacity * contact;
}
