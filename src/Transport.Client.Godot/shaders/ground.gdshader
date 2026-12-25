// Bare ground. The texture of dabs holds only the shapes of brush strokes: how far away the middle of the dab is, and its
// own random number. Color comes from noise at that middle, so each dab is one flat color and the picture never repeats.
// The maps of the world decide what the ground is made of.
shader_type spatial;
render_mode ambient_light_disabled, specular_disabled;
#include "brush.gdshaderinc"
#include "land.gdshaderinc"
uniform sampler2D shown : repeat_disable, filter_linear;
uniform bool show_map;
uniform sampler2D dabs : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float span;
uniform float reach;
varying vec3 at;
varying vec3 shade;
varying vec3 lit;

const vec3 GRASS[5] = vec3[5](vec3(0.34, 0.30, 0.37), vec3(0.42, 0.40, 0.37), vec3(0.50, 0.49, 0.36), vec3(0.60, 0.56, 0.37), vec3(0.70, 0.63, 0.44));
const vec3 FLOOR[2] = vec3[2](vec3(0.33, 0.27, 0.32), vec3(0.52, 0.41, 0.34));
const vec3 EARTH[4] = vec3[4](vec3(0.34, 0.26, 0.31), vec3(0.43, 0.31, 0.32), vec3(0.53, 0.38, 0.33), vec3(0.63, 0.49, 0.39));
const vec3 STONE[4] = vec3[4](vec3(0.43, 0.39, 0.46), vec3(0.54, 0.50, 0.53), vec3(0.63, 0.59, 0.58), vec3(0.71, 0.66, 0.61));
// Bone, dull orange and sickly violet. Red and green belong to signals.
const vec3 PETALS[3] = vec3[3](vec3(0.89, 0.84, 0.72), vec3(0.82, 0.52, 0.30), vec3(0.62, 0.47, 0.70));

// A soft wash with only a few flat strokes left crisp on top. V is the smooth tone and w that of the dab.
vec3 wash(vec3 a, vec3 b, vec3 c, vec3 d, float v, float w, float own) {
	float t = clamp(own > 0.8 ? w : v, 0.0, 1.0) * 3.0;
	return t < 1.0 ? mix(a, b, t) : t < 2.0 ? mix(b, c, t - 1.0) : mix(c, d, t - 2.0);
}

// Spot is the place in the world. P and q are shifted, so that every world has its own strokes.
vec3 patched(vec2 spot, vec2 p, vec2 q, vec4 d, float metres, float calm) {
	vec4 here = textureLod(soil, on_sheet(spot), 0.0);
	float broad = noise(p * vec2(0.017, 0.022) + 5.0), fine = noise(p * vec2(0.09, 0.14) + 31.0);
	float w = noise(q * vec2(0.017, 0.022) + 5.0) * 0.6 + noise(q * vec2(0.09, 0.14) + 31.0) * 0.4 + (d.b - 0.5) * 0.3;
	float v = broad * 0.6 + fine * 0.4;
	// Wet land is darker.
	v = (v - 0.5) * 1.5 + 0.58 - here.r * 0.26 + (d.b - 0.5) * 0.12;
	w = (w - 0.5) * 1.6 + 0.58 - here.r * 0.26;
	// Blades of grass reach over the edge of a splat. They fade before they get too small to see.
	float detail = 1.0 - smoothstep(0.1, 0.3, metres);
	vec4 s = texture(splats, p / SPLATS);
	float depth;
	int around = land(s, spot, depth);
	depth -= (noise(vec2(p.x * 3.2 + p.y * 0.8, p.y * 0.9)) * 0.9 - 0.1) * detail;
	int kind = depth > 0.0 ? around : 0;
	vec3 c;
	if (kind == 0) {
		c = wash(GRASS[0], GRASS[1], GRASS[2], v > 0.85 ? GRASS[4] : GRASS[3], v, w, d.b);
		// Lush where it is wet, straw where it is dry and covered with needles and leaves under trees.
		c = mix(c, c * vec3(0.92, 0.98, 0.88), smoothstep(0.4, 0.8, here.r));
		c = mix(c, mix(c, GRASS[4], 0.45), smoothstep(0.35, 0.05, here.r));
		c = mix(c, mix(FLOOR[0], FLOOR[1], clamp(d.b > 0.7 ? w : v, 0.0, 1.0)), 0.65 * smoothstep(0.15, 0.9, here.g + (d.b - 0.5) * 0.4));
		// Dabs of dry grass and dust around a splat, fewer farther away.
		if (around > 0 && d.b * 2.6 > -depth) c = mix(c, around == 1 ? mix(GRASS[3], EARTH[2], 0.55) : mix(GRASS[3], STONE[2], 0.5), 0.8);
		// Short dry strokes, close together in lush places.
		c *= 1.0 - 0.09 * detail * step(0.66, noise(vec2(p.x * 2.6 + p.y * 0.9, p.y * 0.8))) * step(0.45, fine);
		if (detail > 0.0) {
			// One flower in each small square at most, never across its border.
			vec2 cell = floor(p / 0.75), o = vec2(hash(cell + 7.3), hash(cell * 1.7 + 2.9));
			vec2 root = (cell + 0.28 + 0.44 * o) * 0.75, away = p - root, there = spot - away;
			float r = length(away), size = (0.08 + 0.11 * hash(cell + 31.7)) * detail;
			if (r < size * 1.35 && hash(cell * 1.3 + 11.1) < textureLod(flowers, on_sheet(there), 0.0).r * smoothstep(0.35, 0.65, noise(root * 0.4 + 90.0))) {
				vec3 petal = PETALS[hash(cell + 3.1) > 0.9 ? 0 : bloom(there)];
				c = r < size * 0.3 && size > 0.15 ? petal * vec3(0.72, 0.56, 0.42) : r < size ? petal * (away.y > 0.0 ? 0.84 : 1.05) : c * 0.72;
			}
		}
	} else {
		if (kind == 1) {
			c = wash(EARTH[0], EARTH[1], EARTH[2], EARTH[3], v, w, d.b);
			// Pebbles.
			c = mix(c, EARTH[3] * 1.08, detail * step(0.86, noise(p * 2.2 + 50.0)) * 0.5);
		} else {
			float turn = s.a * TAU;
			vec2 g = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn))) * p / 3.6;
			g += (vec2(noise(p * 0.35), noise(p * 0.35 + 20.0)) - 0.5) * 0.22;
			vec2 slab = floor(g), side = abs(fract(g) - 0.5);
			float own = mix(0.5, hash(slab + 5.0), 0.25 + 0.75 * detail), crack = abs(noise(p * 0.27 + own * 40.0) - 0.5);
			c = wash(STONE[0], STONE[1], STONE[2], STONE[3], v * 0.6 + own * 0.45, w * 0.6 + own * 0.45, d.b);
			if (own < 0.16) c = wash(EARTH[0], EARTH[1], EARTH[2], EARTH[3], v, w, d.b);
			else if (detail > 0.0 && max(side.x, side.y) > 0.475) c = mix(c, noise(p * 0.8) > 0.5 ? GRASS[2] * 0.85 : STONE[0] * 0.62, detail);
			else if (own < 0.6 && crack < 0.011) c = mix(c, STONE[0] * 0.7, detail);
		}
		// A thin broken line of shade below the blades.
		if (depth < 0.22 && noise(p * 0.9 + 60.0) > 0.36) c = mix(c, c * vec3(0.52, 0.44, 0.58), detail);
	}
	// From high above, patches stay but their contrast goes.
	return mix(c, mix(vec3(0.47, 0.41, 0.44), c, 0.62), calm);
}

void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	// Calm from high above, where only the network matters.
	float metres = 2.0 / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y), calm = smoothstep(0.12, 0.7, metres);
	vec2 p = at.xz + shift;
	vec4 d = texture(dabs, p / span);
	float plain = noise(p * vec2(0.017, 0.022) + 5.0) * 0.6 + noise(p * vec2(0.05, 0.065) + 31.0) * 0.4;
	vec3 c = layer_paint ? patched(at.xz, p, p + (d.rg - 0.5) * 2.0 * reach, d, metres, calm) : mix(vec3(0.439, 0.361, 0.471), vec3(0.553, 0.529, 0.384), smoothstep(0.1, 0.9, plain));
	if (show_map) {
		// Ten steps from sand to deep blue. Red and green belong to signals.
		float share = floor(textureLod(shown, on_sheet(at.xz), 0.0).r * 9.99) / 9.0;
		c = share < 0.5 ? mix(vec3(0.86, 0.74, 0.50), vec3(0.62, 0.62, 0.60), share * 2.0) : mix(vec3(0.62, 0.62, 0.60), vec3(0.16, 0.28, 0.52), share * 2.0 - 1.0);
	}
	float b = noise(at.xz * vec2(0.8, 3.1)) - 0.5;
	vec3 day = daylight(open_sky(at.xz));
	lit = linear(grained(day * c * vec3(1.12, 1.05, 0.98), at.xz * 0.7));
	shade = linear(grained(day * mix(c * vec3(0.50, 0.42, 0.62), vec3(0.20, 0.15, 0.30), 0.4), at.xz * 0.7));
	ALBEDO = vec3(0.0);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	EMISSION = shade;
	if (layer_paint) LIGHT_VERTEX = VERTEX + (VIEW_MATRIX * vec4(b * 1.6, 0.0, (noise(at.xz * 2.1) - 0.5) * 1.6, 0.0)).xyz;
}

void light() { SPECULAR_LIGHT += max(lit - shade, vec3(0.0)) * step(0.5, ATTENUATION); }
