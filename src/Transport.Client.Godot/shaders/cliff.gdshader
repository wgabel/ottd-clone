// Rocks of cliffs with a soft texture, in the light of textured or painted land. See Cliffs.cs.
shader_type spatial;
render_mode cull_back, ambient_light_disabled, specular_disabled;
#include "brush.gdshaderinc"
uniform sampler2D rock : repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D bump : repeat_enable, filter_linear_mipmap_anisotropic;
uniform bool worn = true;
uniform vec3 daytime[3];
uniform vec3 dye = vec3(1.0);
varying vec3 own;
varying vec3 there;
varying vec3 shade;
varying vec3 lit;
void vertex() {
	own = NORMAL;
	there = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	// Every rock has another piece of the texture.
	vec2 cell = floor(MODEL_MATRIX[3].xz * 4.0);
	UV += vec2(hash(cell), hash(cell + 7001.0));
}
void fragment() {
	float metres = 2.0 / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y) * (PROJECTION_MATRIX[3][3] == 0.0 ? -VERTEX.z : 1.0);
	vec3 c = COLOR.rgb * dye, n = normalize(own);
	if (worn) {
		c *= texture(rock, UV).rgb / 0.8;
		vec3 t = texture(bump, UV).rgb * 2.0 - 1.0, up = abs(n.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(0.0, 0.0, -1.0);
		vec3 v = normalize(up - n * dot(up, n)), u = cross(v, n);
		n = normalize(n * t.z + (u * t.x + v * t.y) * 1.3 * (1.0 - smoothstep(0.5, 1.6, metres)));
	}
	n = normalize(MODEL_NORMAL_MATRIX * n);
	vec3 dark = c * mix(daytime[0], daytime[1], 0.5 + 0.5 * n.y), bright = dark + c * daytime[2] * min(max(dot(n, sun), 0.0) / sun.y, 1.55);
	if (!textured) {
		// Two tones, like everything that is painted.
		dark = mix(c * tone_shade, tone_deep, 0.4);
		bright = dot(n, sun) > 0.05 ? c * vec3(1.12, 1.05, 0.98) : dark;
	}
	vec3 day = daylight(open_sky(there.xz - sun.xz / sun.y * there.y));
	bright *= day;
	// Light that is too strong keeps its color.
	bright /= max(1.0, max(bright.r, max(bright.g, bright.b)));
	shade = linear(day * dark); lit = linear(bright);
	ALBEDO = vec3(0.0); ROUGHNESS = 1.0; SPECULAR = 0.0; EMISSION = shade;
}
void light() { SPECULAR_LIGHT += max(lit - shade, vec3(0.0)) * step(0.5, ATTENUATION); }
