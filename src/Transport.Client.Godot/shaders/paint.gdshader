// Smooth light like that on textured land. In the comic book two tones instead: warm in the sun, the cooler shade of the map elsewhere, with a brushed border between them.
shader_type spatial;
render_mode cull_disabled, ambient_light_disabled, specular_disabled;
#include "brush.gdshaderinc"
#include "wind.gdshaderinc"
#include "shine.gdshaderinc"
// How bright lit windows and lamps are.
global uniform float glow;
// A picture in a window has its own sun.
uniform vec3 own_sun;
// Standing things take their texture from the ground they stand on. Moving ones carry it along.
uniform bool standing = false;
// A picture in a window lies under no cloud.
uniform bool posed = false;
#define SUN (posed ? own_sun : sun)
varying vec3 at;
varying vec3 facing;
varying vec3 local;
varying vec3 shade;
varying vec3 lit;
// Where the shadow of this point falls on level ground.
varying vec2 land;
varying vec3 across;

void vertex() {
	vec3 size = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	local = VERTEX;
	facing = NORMAL;
	at = standing ? (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz : VERTEX * size;
	if (standing) facing = normalize(MODEL_MATRIX[0].xyz * NORMAL.x / (size.x * size.x) + MODEL_MATRIX[1].xyz * NORMAL.y / (size.y * size.y) + MODEL_MATRIX[2].xyz * NORMAL.z / (size.z * size.z));
	vec3 there = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	land = there.xz - SUN.xz / SUN.y * there.y;
	across = MODEL_MATRIX[2].xyz;
	// Last, so that the texture bends with the plant.
	VERTEX = blown(VERTEX, MODEL_MATRIX, TIME);
}

void fragment() {
	vec3 c = COLOR.rgb, l = abs(facing);
	int kind = int(COLOR.a * 10.0 + 0.5);
	vec2 p = (l.y > 0.6 ? at.xz : l.x > 0.6 ? at.zy : at.xy) * 0.7;
	float b = noise(p * vec2(1.3, 5.0)) * 0.6 + noise(p * vec2(3.1, 14.0) + 7.0) * 0.4;
	// How much of the surface can shine. Only metal and glass do.
	float gloss = kind > 7 ? 1.0 : 0.0;
	float s = noise(p * 1.1 + 3.0) * 0.6 + noise(p * 3.7) * 0.4;
	// The bed of the track has a ragged edge.
	if (kind == 6 && abs(local.z) > 0.36 + 0.14 * noise(at.xz * 1.7)) discard;
	{
		if (kind == 1) {
			vec2 q = l.y > 0.6 ? p : p * vec2(1.8, 0.55);
			float r = noise(q * 1.5 + 11.0) * 0.6 + noise(q * 5.0) * 0.4;
			c = mix(c, vec3(0.50, 0.25, 0.19), step(0.6, r) * 0.75);
			c *= 1.0 + 0.18 * step(r, 0.28);
			gloss = r < 0.28 ? 1.0 : 0.85 * step(r, 0.57);
		} else if (kind == 2) c *= 1.0 - 0.22 * step(0.62, b);
		else if (kind == 3) {
			vec2 q = vec2(p.x * 2.2, p.y * 4.6);
			q.x += 0.5 * mod(floor(q.y), 2.0);
			c *= 0.82 + 0.36 * hash(floor(q));
		} else if (kind == 4) {
			c *= 1.0 - 0.16 * step(0.58, s);
			c = mix(c, vec3(0.45, 0.31, 0.27), step(0.72, noise(p * vec2(3.2, 0.6) + 5.0)) * 0.6);
		} else if (kind >= 5 && kind < 8) c *= 0.86 + 0.3 * step(0.5, s);
	}
	vec3 n = normalize(NORMAL), day = normalize((VIEW_MATRIX * vec4(SUN, 0.0)).xyz);
	float k = dot(n, day) + (textured ? 0.0 : (b - 0.5) * 0.42);
	vec3 dark = mix(c * tone_shade * 0.92, tone_deep, 0.42) * (k < -0.52 ? 0.62 : 1.0);
	vec3 bright = k > 0.36 ? c * vec3(1.24, 1.07, 0.95) + vec3(0.05, 0.015, 0.0) : k > 0.02 ? c * vec3(0.86, 0.77, 0.82) : dark;
	if (textured) {
		dark = c * mix(day_shade, day_sky, 0.5 + 0.5 * (INV_VIEW_MATRIX * vec4(n, 0.0)).y);
		bright = dark + c * day_sun * min(max(dot(n, day), 0.0) / SUN.y, 1.55);
		// Light that is too strong keeps its color.
		bright /= max(1.0, max(bright.r, max(bright.g, bright.b)));
	}
	if (kind == 7) { dark = c; bright = c; }
	float open = soft > 0.0 && !posed ? open_sky(land) : 1.0;
	if (kind != 7) { dark *= daylight(open); bright *= daylight(open); }
	if (!textured && gloss > 0.0 && open > 0.25 && dot(n, day) > 0.02) {
		// Dry brush marks. Where they lie belongs to the surface. The angle to the sun only decides how many of them show.
		vec2 px = fwidth(p) / 0.7;
		float angle = caught((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz, across, SUN, (INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
		float amount = gloss * smoothstep(0.25, 0.6, open) * smoothstep(0.15, 1.0, angle) * near(max(px.x, px.y));
		vec2 q = kind == 9 ? vec2(p.x + p.y, p.x - p.y) * vec2(2.4, 0.3) : vec2(p.x + p.y * 0.35, p.y - p.x * 0.12) * vec2(0.5, 4.4);
		float mark = noise(q + 23.0) * 0.7 + noise(q * vec2(2.3, 3.1) + 61.0) * 0.3;
		if (mark > mix(0.84, 0.57, amount)) bright = mix(bright, CREAM, 0.75);
	}
	shade = linear(grained(dark, p));
	lit = linear(grained(bright, p));
	if (kind == 7) { shade *= glow; lit *= glow; }
	ALBEDO = vec3(0.0);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	EMISSION = shade;
	if (textured) LIGHT_VERTEX = VERTEX + n * 0.03;
	else {
		// Brushed borders of shadows. The point moves along the surface and never into it, or the surface would shade itself.
		vec3 off = (VIEW_MATRIX * vec4((vec3(b, s, noise(p * 2.0)) - 0.5) * 0.5, 0.0)).xyz;
		LIGHT_VERTEX = VERTEX + off - n * dot(off, n) + n * 0.03;
	}
}

void light() {
	SPECULAR_LIGHT += max(lit - shade, vec3(0.0)) * step(0.5, ATTENUATION);
}
