// The sheet of numbers about the land around the view. Surface.cs explains them and reads them in the same way.
uniform sampler2D splats : repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D soil : repeat_disable, filter_linear;
uniform sampler2D flowers : repeat_disable, filter_linear;
// How far a place is above or below the shore, with water above 0, and how swampy it is.
uniform sampler2D shores : repeat_disable, filter_linear;
// How dry and sandy a place is without the help of a shore, and the chance of a small crater.
uniform sampler2D dryness : repeat_disable, filter_linear;
// How much coal, iron and oil is in the ground and how fertile it is, see Riches.cs.
uniform sampler2D riches : repeat_disable, filter_linear;
uniform vec2 corner;
uniform float extent;
uniform vec2 shift;
const float SPLATS = 192.0;
const float FAR = 24.0;
const float BORDER = 3.0;
const float DEEP = 8.0;

vec2 on_sheet(vec2 at) { return (at - corner) / extent; }

// Zero is grass, one is earth and two is concrete. Depth is the distance from the edge, negative on the grass around it.
int land(vec4 s, vec2 at, out float depth) {
	depth = -BORDER;
	if (s.b <= 0.0) return 0;
	vec4 here = textureLod(soil, on_sheet(at + (s.rg - 0.5) * 2.0 * FAR), 0.0);
	if (s.a - 0.5 / 255.0 > here.b) return 0;
	depth = s.b * DEEP - BORDER;
	return here.a > 0.5 ? 2 : 1;
}
int bloom(vec2 at) { float v = textureLod(flowers, on_sheet(at), 0.0).g; return v < 0.42 ? 0 : v < 0.65 ? 1 : 2; }
