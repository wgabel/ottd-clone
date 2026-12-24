// Two tones instead of smooth shading: peach in the sun, violet in the shade, with a brushed border between them.
shader_type spatial;
render_mode cull_disabled, ambient_light_disabled, specular_disabled;
#include "brush.gdshaderinc"
#include "wind.gdshaderinc"
// How bright lit windows and lamps are.
global uniform float glow;
uniform vec3 sun;
// Standing things take their texture from the ground they stand on. Moving ones carry it along.
uniform bool standing = false;
varying vec3 at;
varying vec3 facing;
varying vec3 local;
varying vec3 shade;
varying vec3 lit;
varying vec2 land;
uniform sampler2D dabs : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float span;
uniform float reach;

void vertex() {
	vec3 size = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	local = VERTEX;
	facing = NORMAL;
	at = standing ? (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz : VERTEX * size;
	if (standing) facing = normalize(MODEL_MATRIX[0].xyz * NORMAL.x / (size.x * size.x) + MODEL_MATRIX[1].xyz * NORMAL.y / (size.y * size.y) + MODEL_MATRIX[2].xyz * NORMAL.z / (size.z * size.z));
	land = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
	// Last, so that the texture bends with the plant.
	VERTEX = blown(VERTEX, MODEL_MATRIX, TIME);
}

void fragment() {
	vec3 c = COLOR.rgb, l = abs(facing);
	int kind = int(COLOR.a * 10.0 + 0.5);
	vec2 p = (l.y > 0.6 ? at.xz : l.x > 0.6 ? at.zy : at.xy) * 0.7;
	vec2 fine = p;
	// Where the middle of the brush dab lies, seen from this point. Dabs run down slopes and across flat tops.
	vec3 middle = vec3(0.0);
	float own = 0.5;
	bool flowing = layer_paint && flow;
	if (flowing) {
		vec3 f = normalize(facing), along = abs(f.y) > 0.92 ? vec3(0.0, 0.0, 1.0) : normalize(vec3(0.0, -1.0, 0.0) + f * f.y), over = cross(f, along);
		const float SMALLER = 6.0;
		vec4 d = texture(dabs, vec2(dot(at, along), dot(at, over)) * SMALLER / span);
		middle = (along * (d.r - 0.5) + over * (d.g - 0.5)) * 2.0 * reach / SMALLER;
		own = d.b;
		vec3 m = at + middle;
		p = (l.y > 0.6 ? m.xz : l.x > 0.6 ? m.zy : m.xy) * 0.7;
	}
	float b = noise(p * vec2(1.3, 5.0)) * 0.6 + noise(p * vec2(3.1, 14.0) + 7.0) * 0.4;
	float s = noise(p * 1.1 + 3.0) * 0.6 + noise(p * 3.7) * 0.4;
	if (flowing) b = mix(b, own, 0.6);
	// The bed of the track has a ragged edge.
	if (kind == 6 && abs(local.z) > 0.36 + 0.14 * noise(at.xz * 1.7)) discard;
	if (layer_paint) {
		if (kind == 1) {
			vec2 q = l.y > 0.6 ? p : p * vec2(1.8, 0.55);
			float r = noise(q * 1.5 + 11.0) * 0.6 + noise(q * 5.0) * 0.4;
			c = mix(c, vec3(0.50, 0.25, 0.19), step(0.6, r) * 0.75);
			c *= 1.0 + 0.18 * step(r, 0.28);
		} else if (kind == 2) c *= 1.0 - 0.22 * step(0.62, b);
		else if (kind == 3) {
			vec2 q = vec2(fine.x * 2.2, fine.y * 4.6);
			q.x += 0.5 * mod(floor(q.y), 2.0);
			c *= 0.82 + 0.36 * hash(floor(q));
		} else if (kind == 4) {
			c *= 1.0 - 0.16 * step(0.58, s);
			c = mix(c, vec3(0.45, 0.31, 0.27), step(0.72, noise(p * vec2(3.2, 0.6) + 5.0)) * 0.6);
		} else if (kind >= 5) c *= 0.86 + 0.3 * step(0.5, s);
	}
	vec3 n = normalize(NORMAL), day = normalize((VIEW_MATRIX * vec4(sun, 0.0)).xyz);
	float k = dot(n, day) + (layer_paint ? (b - 0.5) * 0.42 : 0.0);
	vec3 dark = mix(c * vec3(0.44, 0.36, 0.58), vec3(0.215, 0.165, 0.33), 0.45) * (k < -0.52 ? 0.62 : 1.0);
	vec3 bright = k > 0.36 ? c * vec3(1.24, 1.07, 0.95) + vec3(0.05, 0.015, 0.0) : k > 0.02 ? c * vec3(0.86, 0.77, 0.82) : dark;
	if (kind == 7) { dark = c; bright = c; }
	else { dark = pooled(dark, land); bright = pooled(bright, land); }
	shade = linear(grained(dark, fine));
	lit = linear(grained(bright, fine));
	if (kind == 7) { shade *= glow; lit *= glow; }
	ALBEDO = vec3(0.0);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	EMISSION = shade;
	if (layer_paint) {
		// Brushed borders of shadows. The point moves along the surface and never into it, or the surface would shade itself.
		vec3 off = (VIEW_MATRIX * vec4((vec3(b, s, noise(p * 2.0)) - 0.5) * 0.5, 0.0)).xyz;
		if (flowing) off = (VIEW_MATRIX * vec4(middle * 0.5, 0.0)).xyz;
		LIGHT_VERTEX = VERTEX + off - n * dot(off, n) + n * 0.03;
	}
}

void light() {
	SPECULAR_LIGHT += max(lit - shade, vec3(0.0)) * step(0.5, ATTENUATION);
}
