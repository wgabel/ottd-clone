// Colored lines and chevrons on track, already placed on the screen. They lie over the land and everything on it, but under vehicles,
// which have left their mark in carried.gdshader.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_test_disabled, depth_draw_never, shadows_disabled, fog_disabled;
stencil_mode read, compare_not_equal, 1;

// X and Y run from -1 to 1, with Y upward. The projection says which way that is for the graphics card.
void vertex() { POSITION = vec4(VERTEX.x, VERTEX.y * sign(PROJECTION_MATRIX[1][1]), 1.0, 1.0); }

void fragment() {
	ALBEDO = mix(pow((COLOR.rgb + 0.055) / 1.055, vec3(2.4)), COLOR.rgb / 12.92, lessThan(COLOR.rgb, vec3(0.04045)));
	ALPHA = COLOR.a;
}
