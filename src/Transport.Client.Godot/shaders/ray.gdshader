// Rays of light below openings in the clouds. Each is one slanted ribbon that leans towards the sun. The shader finds its
// place, so nothing has to be moved by the client. Drawn like haze, after ink and before lamps.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;
#include "brush.gdshaderinc"
uniform vec3 sun;
// Metres between the places that can have a ray, and how many there are along each side.
uniform float pitch;
uniform int side;
varying flat float seed;
varying flat float power;

void vertex() {
	// Places drift with the large clouds and repeat with their texture, so a ray stays the same while it is in view.
	vec2 wind = drift.xy * 2048.0;
	vec2 cell = floor((MODEL_MATRIX[3].xz - wind) / pitch) + vec2(float(INSTANCE_ID % side), float(INSTANCE_ID / side)) - float(side / 2);
	vec2 own = mod(cell, 2048.0 / pitch);
	seed = hash(own + 3.7);
	vec2 foot = (cell + vec2(hash(own + 11.3), hash(own + 27.1))) * pitch + wind;
	vec3 eye = INV_VIEW_MATRIX[2].xyz, wide = cross(sun, eye);
	// Looking along the light there is nothing to see.
	power = soft * sky.y * smoothstep(0.6, 1.0, open_sky(foot)) * (0.4 + 0.6 * hash(own + 41.9)) * smoothstep(0.1, 0.5, length(wide));
	vec3 p = vec3(foot.x, 0.0, foot.y) + sun * (1.0 - UV.y) * mix(45.0, 80.0, seed) + normalize(wide + 1e-5) * (UV.x - 0.5) * mix(8.0, 22.0, hash(own + 53.3));
	VERTEX = power > 0.02 ? (VIEW_MATRIX * vec4(p, 1.0)).xyz : vec3(0.0, 0.0, 1e6);
}

void fragment() {
	// Dry brush: streaks along the ray that start and end at different heights.
	float across = abs(UV.x - 0.5) * 2.0, streak = noise(vec2(UV.x * 7.0 + seed * 90.0, UV.y * 1.3 + seed * 7.0));
	// Smoothing can take samples just outside the ribbon, so nothing here may fail beyond its edge.
	float body = (1.0 - smoothstep(0.1, 1.0, across)) * smoothstep(0.15, 0.75, streak);
	float ends = smoothstep(0.0, 0.7, UV.y - 0.2 * streak) * (1.0 - smoothstep(0.7, 1.0, UV.y));
	ALBEDO = linear(vec3(1.0, 0.88, 0.62));
	ALPHA = power * body * ends * 0.36;
}
