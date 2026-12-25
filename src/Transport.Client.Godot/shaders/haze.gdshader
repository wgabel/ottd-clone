// Cold dust in the air. It lifts the darkest places and lies in patches near the ground. Drawn after ink and before lamps.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_test_disabled, depth_draw_never, shadows_disabled, fog_disabled;
#include "contact.gdshaderinc"
global uniform vec3 tone_haze;

void vertex() { POSITION = soft > 0.0 ? vec4(VERTEX.xy, 1.0, 1.0) : vec4(2.0, 2.0, 2.0, 1.0); }

void fragment() {
	vec3 at = (INV_VIEW_MATRIX * vec4(place(SCREEN_UV, INV_PROJECTION_MATRIX), 1.0)).xyz;
	float patches = smoothstep(0.45, 0.8, noise(at.xz * 0.011 + 40.0) * 0.7 + noise(at.xz * vec2(0.03, 0.045)) * 0.3);
	ALBEDO = linear(tone_haze);
	ALPHA = soft * (0.035 + 0.13 * patches * (1.0 - 0.7 * smoothstep(0.0, 14.0, at.y)));
}
