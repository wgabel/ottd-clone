// The ambient occlusion of a vehicle. Its brush pattern travels with the vehicle instead of staying on the map.
shader_type spatial;
render_mode unshaded, blend_mul, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;
stencil_mode write, 1;
#include "contact.gdshaderinc"
varying vec3 local;

void vertex() {
	local = VERTEX * vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
	NORMAL = normalize(MODELVIEW_NORMAL_MATRIX * NORMAL);
	// A centimetre in front of the paint, so that both never compete for a pixel.
	// Without this layer it still marks the vehicle, because lines on track lie below it.
	VERTEX = (MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz + vec3(0.0, 0.0, 0.01);
}

void fragment() {
	vec3 n = normalize(NORMAL);
	ALBEDO = vec3(1.0);
	if (layer_contact) ALBEDO = contact(VERTEX, n.z < 0.0 ? -n : n, SCREEN_UV, 1.0 / VIEWPORT_SIZE, local.xz + local.y * vec2(0.5, 0.8), PROJECTION_MATRIX, INV_PROJECTION_MATRIX);
}
