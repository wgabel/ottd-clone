// Ambient occlusion as paint. It darkens the finished picture where surfaces meet, before ink and lamps are drawn.
shader_type spatial;
render_mode unshaded, blend_mul, cull_disabled, depth_test_disabled, depth_draw_never, shadows_disabled, fog_disabled;
#include "brush.gdshaderinc"
global uniform bool layer_contact;
uniform highp sampler2D depth : hint_depth_texture, filter_nearest;
uniform sampler2D dabs : repeat_enable, filter_nearest;
uniform float span;

vec3 place(vec2 uv, mat4 back) {
	vec4 v = back * vec4(uv * 2.0 - 1.0, textureLod(depth, uv, 0.0).r, 1.0);
	return v.xyz / v.w;
}

void vertex() { POSITION = layer_contact ? vec4(VERTEX.xy, 1.0, 1.0) : vec4(2.0, 2.0, 2.0, 1.0); }

void fragment() {
	const float R = 3.4;
	const int COUNT = 18;
	float pixels = abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y * 0.5, wide = R * pixels;
	ALBEDO = vec3(1.0);
	// Too small to see from high above.
	if (wide > 5.0) {
		vec2 px = 1.0 / VIEWPORT_SIZE, uv = SCREEN_UV;
		vec3 p = place(uv, INV_PROJECTION_MATRIX);
		vec3 l = p - place(uv - vec2(px.x, 0.0), INV_PROJECTION_MATRIX), r = place(uv + vec2(px.x, 0.0), INV_PROJECTION_MATRIX) - p;
		vec3 d = p - place(uv - vec2(0.0, px.y), INV_PROJECTION_MATRIX), t = place(uv + vec2(0.0, px.y), INV_PROJECTION_MATRIX) - p;
		vec3 n = normalize(cross(abs(l.z) < abs(r.z) ? l : r, abs(d.z) < abs(t.z) ? d : t));
		if (n.z < 0.0) n = -n;
		vec3 at = (INV_VIEW_MATRIX * vec4(p, 1.0)).xyz;
		vec2 q = at.xz + at.y * vec2(0.5, 0.8);
		// Every dab looks around in its own direction, so the shade gets brushed edges instead of screen noise.
		float turn = layer_paint ? texture(dabs, q * 2.0 / span).b * TAU : 0.0, sum = 0.0;
		for (int i = 0; i < COUNT; i++) {
			float a = turn + float(i) * 2.39996;
			vec2 o = uv + vec2(cos(a), sin(a)) * max(wide * (float(i) + 0.5) / float(COUNT), 1.5) * px;
			if (any(lessThan(o, vec2(0.0))) || any(greaterThan(o, vec2(1.0)))) continue;
			vec3 v = place(o, INV_PROJECTION_MATRIX) - p;
			float vv = dot(v, v), f = max(1.0 - vv / (R * R), 0.0);
			sum += f * f * max(dot(v, n) - 0.08, 0.0) / sqrt(vv + 0.03);
		}
		float o = clamp(pow(sum / float(COUNT) * 6.8, 0.85), 0.0, 1.0) * smoothstep(5.0, 14.0, wide);
		if (layer_paint) o += (noise(q * vec2(0.9, 3.4)) - 0.5) * 0.28;
		vec3 c = mix(vec3(1.0), vec3(0.66, 0.57, 0.77), smoothstep(0.20, 0.26, o));
		c *= mix(vec3(1.0), vec3(0.60, 0.52, 0.70), smoothstep(0.38, 0.44, o));
		c *= mix(vec3(1.0), vec3(0.36, 0.32, 0.36), smoothstep(0.60, 0.66, o));
		ALBEDO = pow(c, vec3(2.2));
	}
}
