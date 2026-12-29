// Cold dust in the air. It lifts the darkest places and lies below clouds, near the ground. Drawn after ink and before lamps.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_test_disabled, depth_draw_never, shadows_disabled, fog_disabled;
#include "contact.gdshaderinc"
// How wide the view is, from 0 to 1, for the haze over textured land.
global uniform float distant;
global uniform vec3 tone_haze;

void vertex() { POSITION = soft > 0.0 || PROJECTION_MATRIX[3][3] == 0.0 ? vec4(VERTEX.xy, 1.0, 1.0) : vec4(2.0, 2.0, 2.0, 1.0); }

void fragment() {
	vec3 seen = place(SCREEN_UV, INV_PROJECTION_MATRIX), at = (INV_VIEW_MATRIX * vec4(seen, 1.0)).xyz;
	float cloud = (1.0 - open_sky(at.xz - sun.xz / sun.y * at.y)) * sky;
	ALBEDO = linear(tone_haze);
	ALPHA = soft * (0.035 + 0.11 * cloud * (1.0 - 0.7 * smoothstep(0.0, 14.0, at.y)));
	// Blue air over the far side of a wide view. Summits stand out of it.
	if (textured) ALPHA = soft * (0.07 * cloud + distant * (0.05 + 0.34 * smoothstep(0.62, 0.0, SCREEN_UV.y)) * (1.0 - 0.5 * smoothstep(20.0, 200.0, at.y)));
	// With perspective it closes where the land ends that is loaded.
	if (PROJECTION_MATRIX[3][3] == 0.0) ALPHA = max(ALPHA, smoothstep(0.6, 0.95, -seen.z / behind));
}
