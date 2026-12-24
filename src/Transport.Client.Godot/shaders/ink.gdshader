// One ribbon per pen stroke, turned towards the camera. Strokes come from the edges of models, so they never crawl.
// It is transparent only to be drawn after the contact shade.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, skip_vertex_transform, fog_disabled;
// Width and opacity of the lines along edges. Grass, twigs and rails keep their own. Zero opacity hides everything.
// The third value draws ink in a dark shade of what it belongs to instead of black.
global uniform vec3 ink;
#include "wind.gdshaderinc"
// Copies that stand still each get their own gaps. Moving ones would flicker.
uniform bool standing = false;
varying flat float seed;
varying flat float width;
varying flat float opacity;
varying flat float edge;
varying vec2 along;

float h(float x) { return fract(sin(x * 91.7) * 4375.5); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(h(i.x + i.y * 57.0), h(i.x + 1.0 + i.y * 57.0), f.x), mix(h(i.x + i.y * 57.0 + 57.0), h(i.x + 58.0 + i.y * 57.0), f.x), f.y);
}

void vertex() {
	// CUSTOM0 is the far end and a seed. CUSTOM1 and 2 are the faces on both sides, the kind of edge and the width.
	mat3 m = mat3(MODELVIEW_MATRIX);
	vec3 size = vec3(dot(MODEL_MATRIX[0].xyz, MODEL_MATRIX[0].xyz), dot(MODEL_MATRIX[1].xyz, MODEL_MATRIX[1].xyz), dot(MODEL_MATRIX[2].xyz, MODEL_MATRIX[2].xyz));
	vec3 a = (MODELVIEW_MATRIX * vec4(blown(VERTEX, MODEL_MATRIX, TIME), 1.0)).xyz, b = (MODELVIEW_MATRIX * vec4(blown(CUSTOM0.xyz, MODEL_MATRIX, TIME), 1.0)).xyz;
	float s1 = (m * (CUSTOM1.xyz / size)).z, s2 = (m * (CUSTOM2.xyz / size)).z;
	float kind = CUSTOM1.w, w = CUSTOM2.w, bow = UV2.x, taper = UV2.y, t = UV.x;
	seed = CUSTOM0.w;
	if (standing) seed = fract(seed + h(fract(MODEL_MATRIX[3].x * 0.137) + fract(MODEL_MATRIX[3].z * 0.311) * 3.0));
	float pixels = abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y * 0.5;
	bool on = ink.y > 0.0, outline = false;
	opacity = 1.0;
	edge = step(0.5, kind);
	if (kind > 0.5) { w *= ink.x; opacity = ink.y; }
	if (kind > 2.5) on = on && (s1 > 0.0 || dot(CUSTOM1.xyz, CUSTOM1.xyz) == 0.0);
	else if (kind > 0.5) {
		if (s1 <= 0.0 && s2 <= 0.0) on = false;
		else if (s1 > 0.0 && s2 > 0.0) {
			w *= 0.62;
			if (kind > 1.5 || h(seed) < 0.26) on = false;
		} else { w *= 1.5; outline = true; }
	}
	float px = w * pixels;
	// Far away only outlines are left. Taper 3 marks lines that must not break up, such as rails.
	if (taper < 2.5 && h(seed + 3.0) > (outline ? smoothstep(0.02, 0.22, px) : smoothstep(0.10, 0.60, px))) on = false;
	w = max(w, 0.95 / pixels);
	width = w * pixels;
	along = vec2(t, UV.y);
	vec2 d = b.xy - a.xy;
	float l = max(length(d), 1e-4);
	d /= l;
	vec2 across = vec2(-d.y, d.x);
	float u = taper < 0.5 ? mix(-0.025, 1.025, t) : t;
	float press = taper < 0.5 ? pow(max(sin(PI * clamp(t * 0.96 + 0.02, 0.0, 1.0)), 0.0), 0.42) * (0.72 + 0.5 * h(floor(t * 3.0 + 0.5) + seed * 7.0))
		: taper < 1.5 ? pow(max(1.0 - t, 0.0), 0.7) * (0.75 + 0.5 * sin(t * 3.0)) : taper < 2.5 ? sin(PI * pow(t * 0.96 + 0.02, 0.6)) : 1.0;
	vec3 p = mix(a, b, u);
	if (taper < 2.5) p.xy += across * (bow * l * sin(PI * t) + sin(t * 7.0 + seed * 40.0) * min(l * 0.008, w * 0.35));
	p.xy += across * UV.y * w * 0.5 * max(press, 0.12);
	p.z += 0.14;
	VERTEX = on ? p : vec3(0.0, 0.0, 1e6);
}

void fragment() {
	float r = noise(vec2(along.x * 9.0 + seed * 50.0, along.y * 1.5));
	if (width > 2.2 && abs(along.y) > 0.72 + r * 0.5) discard;
	if (width > 4.0 && along.x > 0.72 && noise(vec2(along.x * 5.0, along.y * 5.0 + seed * 90.0)) > 0.72) discard;
	// Ink has no alpha and carries the color of its model. Light strokes are drawn as they are.
	vec3 c = COLOR.rgb;
	if (COLOR.a < 0.5) {
		vec3 own = max(mix(vec3(dot(c, vec3(0.3, 0.6, 0.1))), c, 1.4), 0.0) * mix(0.42, 0.3, edge);
		c = mix(vec3(0.078, 0.035, 0.047), own, ink.z);
	}
	ALBEDO = mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(0.04045, c));
	ALPHA = opacity;
}
