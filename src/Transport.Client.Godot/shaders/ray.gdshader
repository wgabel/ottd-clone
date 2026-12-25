// Rays of light: dust that the sun lights up below an opening in the clouds. Each is one flat shape that points at the sun,
// narrow at the top and wide at the bottom. It never moves. It fades in when an opening comes over its place and out when
// a cloud does. The shader finds the places around the view. Drawn like haze, after ink and before lamps.
shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;
#include "brush.gdshaderinc"
uniform vec3 sun;
// Metres between the places that can have a ray, and how many there are along each side.
uniform float pitch;
uniform int side;
varying flat float power;
// The distance from the middle line and half the width there. Their ratio is exact on a shape that widens.
varying vec2 wide;

void vertex() {
	vec2 cell = floor(MODEL_MATRIX[3].xz / pitch) + vec2(float(INSTANCE_ID % side), float(INSTANCE_ID / side)) - float(side / 2);
	vec2 own = mod(cell, 64.0);
	vec2 foot = (cell + vec2(hash(own + 11.3), hash(own + 27.1))) * pitch;
	vec3 eye = INV_VIEW_MATRIX[2].xyz, across = cross(sun, eye);
	// Looking along the light there is nothing to see.
	power = soft * sky.y * smoothstep(0.45, 1.0, open_sky(foot)) * (0.4 + 0.6 * hash(own + 41.9)) * smoothstep(0.1, 0.5, length(across));
	wide.y = mix(8.0, 18.0, hash(own + 53.3)) * 0.5 * mix(0.25, 1.0, UV.y);
	wide.x = (UV.x * 2.0 - 1.0) * wide.y;
	vec3 p = vec3(foot.x, 0.0, foot.y) + sun * (1.0 - UV.y) * mix(50.0, 85.0, hash(own + 3.7)) + normalize(across + 1e-5) * wide.x;
	VERTEX = power > 0.004 ? (VIEW_MATRIX * vec4(p, 1.0)).xyz : vec3(0.0, 0.0, 1e6);
}

void fragment() {
	// Brightest near the top and gone at the lower end, with soft sides. The short fade at the top hides where the shape starts.
	float body = 1.0 - smoothstep(0.2, 1.0, abs(wide.x) / wide.y);
	float ends = smoothstep(0.0, 0.18, UV.y) * clamp(1.0 - UV.y, 0.0, 1.0);
	ALBEDO = linear(vec3(1.0, 0.80, 0.48));
	ALPHA = power * body * ends * 0.38;
}
