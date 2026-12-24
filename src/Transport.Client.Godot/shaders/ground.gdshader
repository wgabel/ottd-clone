// Bare ground. The texture holds only the shapes of brush dabs: how far away the middle of the dab is, and its own random
// number. Color comes from noise at that middle, so each dab is one flat color and the picture never repeats.
shader_type spatial;
render_mode ambient_light_disabled, specular_disabled;
#include "brush.gdshaderinc"
uniform sampler2D dabs : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float span;
uniform float reach;
varying vec3 at;
varying vec3 shade;
varying vec3 lit;

const vec3 RAMP[8] = vec3[8](vec3(0.294, 0.243, 0.361), vec3(0.365, 0.294, 0.427), vec3(0.439, 0.361, 0.471), vec3(0.498, 0.427, 0.498),
	vec3(0.510, 0.467, 0.424), vec3(0.553, 0.529, 0.384), vec3(0.627, 0.592, 0.388), vec3(0.741, 0.663, 0.498));

void vertex() { at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	bool flowing = layer_paint && flow;
	// Bending the canvas bends the strokes with it. Colors are looked up on the bent canvas too, so they follow.
	vec2 on = at.xz;
	float size = 1.0;
	if (flowing) {
		size = 1.7;
		on += vec2(9.0 * sin(at.z / 41.0 + 0.7 * sin(at.x / 90.0)), 13.0 * sin(at.x / 21.0 + 1.1 * sin(at.z / 52.0)) + 21.0 * sin(at.x / 63.0 + at.z / 97.0 + 2.0));
	}
	vec4 d = texture(dabs, on / span / size);
	vec2 away = (d.rg - 0.5) * 2.0 * reach * size, q = on + away;
	if (!layer_paint) { q = at.xz; d = vec4(0.5); }
	float v = noise(q * vec2(0.017, 0.022) + 5.0) * 0.6 + noise(q * vec2(0.05, 0.065) + 31.0) * 0.4;
	// Calm from high above, where only the network matters.
	float metres = 2.0 / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y), calm = smoothstep(0.12, 0.7, metres);
	v = (v - 0.5) * mix(1.7, 0.55, calm) + mix(0.5, 0.36, calm) + (d.b - 0.5) * (flowing ? 0.21 : 0.26);
	vec3 c = layer_paint ? mix(RAMP[int(clamp(v * 8.0, 0.0, 7.0))], mix(RAMP[2], RAMP[4], smoothstep(0.2, 0.55, v)), calm) : mix(RAMP[2], RAMP[5], smoothstep(0.1, 0.9, v));
	if (flowing) {}
	else if (d.a > 0.992) c = vec3(0.357, 0.455, 0.502);
	else if (d.a < 0.008) c = vec3(0.788, 0.561, 0.518);
	float b = noise(at.xz * vec2(0.8, 3.1)) - 0.5;
	lit = linear(grained(pooled(c * vec3(1.12, 1.05, 0.98), at.xz), at.xz * 0.7));
	shade = linear(grained(pooled(mix(c * vec3(0.50, 0.42, 0.62), vec3(0.20, 0.15, 0.30), 0.4), at.xz), at.xz * 0.7));
	ALBEDO = vec3(0.0);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	EMISSION = shade;
	if (flowing) LIGHT_VERTEX = VERTEX + (VIEW_MATRIX * vec4(away.x * 0.16, 0.0, away.y * 0.4, 0.0)).xyz;
	else if (layer_paint) LIGHT_VERTEX = VERTEX + (VIEW_MATRIX * vec4(b * 1.6, 0.0, (noise(at.xz * 2.1) - 0.5) * 1.6, 0.0)).xyz;
}

void light() { SPECULAR_LIGHT += max(lit - shade, vec3(0.0)) * step(0.5, ATTENUATION); }
