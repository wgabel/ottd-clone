// Shared by everything that is painted. Colors stay in display space until the last step.
global uniform bool layer_paint;
global uniform bool layer_grain;
// Soft light: wide warm and cold patches on the land, and haze.
global uniform float soft;
// Shade multiplies a color and is mixed with a deep tone. Both belong to the style of the map.
global uniform vec3 tone_shade;
global uniform vec3 tone_deep;

float hash(vec2 p) { p = fract(p * vec2(0.1031, 0.1030)); p += dot(p, p.yx + 33.33); return fract((p.x + p.y) * p.x * 7.13); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + 1.0), f.x), f.y);
}
// Paper grain fixed to the surface. Its cells double in size as the view moves away, so it always covers about a pixel.
vec3 grained(vec3 c, vec2 p) {
	if (!layer_grain) return c;
	vec2 w = fwidth(p);
	float s = log2(max(max(w.x, w.y), 1e-5) * 1.5), a = exp2(-floor(s));
	float g = mix(hash(floor(p * a)), hash(floor(p * a * 0.5)), fract(s)) - 0.5;
	c *= 1.0 + g * 0.18;
	return g > 0.487 ? mix(c, vec3(0.10, 0.05, 0.07), 0.55) : c;
}
vec3 pooled(vec3 c, vec2 at) {
	if (soft <= 0.0) return c;
	float v = smoothstep(0.32, 0.66, noise(at * 0.0075 + 17.0) * 0.65 + noise(at * 0.021 + 3.0) * 0.35);
	return c * mix(vec3(0.72, 0.78, 0.92), vec3(1.14, 1.09, 0.97), v);
}
// Never brighter than white, or paint would glow.
vec3 linear(vec3 c) { c = min(c, 1.0); return mix(c / 12.92, pow((max(c, 0.0) + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
