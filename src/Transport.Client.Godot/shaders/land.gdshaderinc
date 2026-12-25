// Grass with splats of earth and concrete. Land.cs has the same formulas, so keep the two files alike.
uniform sampler2D splats : repeat_enable, filter_linear_mipmap_anisotropic;
const float SPLATS = 192.0;
const float FAR = 24.0;
const float BORDER = 3.0;
const float DEEP = 8.0;

// Zero is grass, one is earth and two is concrete. Depth is the distance from the edge, negative on the grass around it.
int land(vec4 s, vec2 at, out float depth) {
	depth = -BORDER;
	vec2 m = at + (s.rg - 0.5) * 2.0 * FAR;
	if (s.b <= 0.0 || s.a > noise(m * 0.011 + 3.0) * 1.5 - 0.2) return 0;
	depth = s.b * DEEP - BORDER + (noise(at * vec2(0.31, 0.42) + 9.0) - 0.5) * 4.0;
	return noise(m * 0.013 + 71.0) > 0.58 ? 2 : 1;
}
float drift(vec2 at) { return noise(at * vec2(0.045, 0.06) + 80.0); }
int bloom(vec2 at) { float v = noise(at * 0.021 + 140.0); return v < 0.42 ? 0 : v < 0.58 ? 1 : 2; }
