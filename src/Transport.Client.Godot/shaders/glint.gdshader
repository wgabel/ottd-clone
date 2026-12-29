// Light pen strokes on metal. Unlike ink they are lit, so that they vanish in shadow. The layout is that of ink.gdshader.
// Kind 4 is a glint beside an edge, with the face it lies on and the direction of the edge. Kind 5 runs along a rail.
shader_type spatial;
render_mode cull_disabled, depth_draw_never, ambient_light_disabled, specular_disabled, skip_vertex_transform, fog_disabled;
#include "brush.gdshaderinc"
#include "shine.gdshaderinc"
varying vec2 along;
varying flat float width;
varying flat float seed;

void vertex() {
	mat3 m = mat3(MODEL_MATRIX);
	vec3 size = vec3(dot(m[0], m[0]), dot(m[1], m[1]), dot(m[2], m[2]));
	vec3 n = normalize(m * (CUSTOM1.xyz / size)), edge = normalize(m * (CUSTOM2.xyz / size));
	vec3 a = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, b = (MODELVIEW_MATRIX * vec4(CUSTOM0.xyz, 1.0)).xyz;
	// Without perspective every line of sight is the same.
	bool deep = PROJECTION_MATRIX[3][3] == 0.0;
	vec3 between = (a + b) * 0.5, sight = deep ? normalize(-between) : vec3(0.0, 0.0, 1.0), eye = mat3(INV_VIEW_MATRIX) * sight;
	float pixels = abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y * 0.5 / (deep ? max(-between.z, 0.1) : 1.0), w = CUSTOM2.w, t = UV.x, press = 1.0, strength;
	seed = CUSTOM0.w;
	if (CUSTOM1.w < 4.5) {
		strength = step(0.05, dot(n, eye)) * step(0.05, dot(n, sun)) * smoothstep(0.25, 0.85, dot(edge, sun));
		press = pow(max(sin(PI * t), 0.0), 0.5);
		vec3 middle = (a + b) * 0.5;
		a = mix(middle, a, 0.4 + 0.6 * strength);
		b = mix(middle, b, 0.4 + 0.6 * strength);
	} else strength = smoothstep(0.55, 0.85, caught(vec3(0.0, 1.0, 0.0), m[2], sun, eye));
	strength *= !textured ? near(1.0 / pixels) : 0.0;
	// No sun, no glint.
	vec3 there = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	if (soft > 0.0) strength *= smoothstep(0.25, 0.6, open_sky(there.xz - sun.xz / sun.y * there.y));
	w = max(w * strength, 0.9 / pixels);
	width = w * pixels;
	along = vec2(t, UV.y);
	if (deep && max(a.z, b.z) > -0.1) strength = 0.0;
	vec2 d = deep && strength > 0.0 ? (b.xy / b.z - a.xy / a.z) * between.z : b.xy - a.xy;
	d /= max(length(d), 1e-4);
	vec3 p = mix(a, b, t);
	p.xy += vec2(-d.y, d.x) * UV.y * w * 0.5 * max(press, 0.1);
	p += sight * 0.17;
	VERTEX = strength > 0.08 ? p : vec3(0.0, 0.0, 1e6);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
}

void fragment() {
	if (width > 2.2 && abs(along.y) > 0.65 + 0.5 * noise(vec2(along.x * 9.0 + seed * 50.0, along.y * 1.5))) discard;
	ALBEDO = vec3(0.0);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	ALPHA = 0.0;
}

void light() {
	float day = step(0.5, ATTENUATION);
	SPECULAR_LIGHT += linear(CREAM) * day;
	ALPHA = max(ALPHA, day);
}
