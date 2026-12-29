// How dark a place gets where surfaces meet. The brush pattern comes from q, so q must stay with the surface.
#include "brush.gdshaderinc"
global uniform bool layer_contact;
global uniform vec3 tone_corner;
uniform highp sampler2D depth : hint_depth_texture, filter_nearest;
uniform sampler2D dabs : repeat_enable, filter_nearest;
uniform float span;
// Land below the plain lies in front of the plain, which ground.gdshader moves this far away. 0 without such land.
global uniform float behind;
// With perspective the plain is so many times as far away instead, and behind is where the haze closes.
global uniform float apart;

vec3 place(vec2 uv, mat4 back) {
	vec4 v = back * vec4(uv * 2.0 - 1.0, textureLod(depth, uv, 0.0).r, 1.0);
	vec3 p = v.xyz / v.w;
	if (back[2][3] != 0.0) { if (apart > 1.0 && p.z < -behind) p /= apart; }
	else if (behind > 0.0 && p.z < -behind) p.z += behind;
	return p;
}

// The surface is at p and faces n, both as the camera sees them.
vec3 contact(vec3 p, vec3 n, vec2 uv, vec2 px, vec2 q, mat4 project, mat4 back) {
	const float R = 3.4;
	const int COUNT = 18;
	float pixels = abs(project[1][1]) * 0.5 / px.y / (project[3][3] == 0.0 ? max(-p.z, 0.1) : 1.0), wide = R * pixels;
	// Too small to see from high above.
	if (wide <= 5.0) return vec3(1.0);
	// Every dab looks around in its own direction, so the shade gets brushed edges instead of screen noise.
	float turn = !textured ? texture(dabs, q * 2.0 / span).b * TAU : 0.0, sum = 0.0;
	for (int i = 0; i < COUNT; i++) {
		float a = turn + float(i) * 2.39996;
		vec2 o = uv + vec2(cos(a), sin(a)) * max(wide * (float(i) + 0.5) / float(COUNT), 1.5) * px;
		if (any(lessThan(o, vec2(0.0))) || any(greaterThan(o, vec2(1.0)))) continue;
		vec3 v = place(o, back) - p;
		float vv = dot(v, v), f = max(1.0 - vv / (R * R), 0.0);
		sum += f * f * max(dot(v, n) - 0.08, 0.0) / sqrt(vv + 0.03);
	}
	float o = clamp(pow(sum / float(COUNT) * 6.8, 0.85), 0.0, 1.0) * smoothstep(5.0, 14.0, wide);
	// Soft under smooth light, and in painted steps in the comic book.
	if (textured) return pow(mix(vec3(1.0), tone_corner * 0.75, smoothstep(0.06, 0.62, o)), vec3(2.2));
	o += (noise(q * vec2(0.9, 3.4)) - 0.5) * 0.28;
	vec3 c = mix(vec3(1.0), tone_corner, smoothstep(0.20, 0.26, o));
	c *= mix(vec3(1.0), tone_corner * 0.91, smoothstep(0.38, 0.44, o));
	c *= mix(vec3(1.0), vec3(0.36, 0.32, 0.36), smoothstep(0.60, 0.66, o));
	return pow(c, vec3(2.2));
}
