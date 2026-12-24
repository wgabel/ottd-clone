// Ambient occlusion as paint. It darkens the finished picture where surfaces meet, before ink and lamps are drawn.
// Vehicles have already drawn their own, see carried.gdshader.
shader_type spatial;
render_mode unshaded, blend_mul, cull_disabled, depth_test_disabled, depth_draw_never, shadows_disabled, fog_disabled;
stencil_mode read, compare_not_equal, 1;
#include "contact.gdshaderinc"

void vertex() { POSITION = layer_contact ? vec4(VERTEX.xy, 1.0, 1.0) : vec4(2.0, 2.0, 2.0, 1.0); }

void fragment() {
	vec2 uv = SCREEN_UV, px = 1.0 / VIEWPORT_SIZE;
	vec3 p = place(uv, INV_PROJECTION_MATRIX);
	vec3 l = p - place(uv - vec2(px.x, 0.0), INV_PROJECTION_MATRIX), r = place(uv + vec2(px.x, 0.0), INV_PROJECTION_MATRIX) - p;
	vec3 d = p - place(uv - vec2(0.0, px.y), INV_PROJECTION_MATRIX), t = place(uv + vec2(0.0, px.y), INV_PROJECTION_MATRIX) - p;
	vec3 n = normalize(cross(abs(l.z) < abs(r.z) ? l : r, abs(d.z) < abs(t.z) ? d : t));
	if (n.z < 0.0) n = -n;
	vec3 at = (INV_VIEW_MATRIX * vec4(p, 1.0)).xyz;
	ALBEDO = contact(p, n, uv, px, at.xz + at.y * vec2(0.5, 0.8), PROJECTION_MATRIX, INV_PROJECTION_MATRIX);
}
