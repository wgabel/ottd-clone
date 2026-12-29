// Shared by everything that is painted. Colors stay in display space until the last step.
// Land with textures and smooth light, see terrain.gdshaderinc. Otherwise everything is painted like a comic book.
global uniform bool textured;
// Direction towards the sun. It stands lower over textured land.
global uniform vec3 sun;
// Soft light: shadows of clouds, and haze. Sky is how strong clouds are. Sky.cs explains the others.
global uniform float soft;
global uniform float sky;
global uniform vec4 drift;
global uniform sampler2D clouds : repeat_enable, filter_linear;
// Shade multiplies a color and is mixed with a deep tone. Both belong to the style of the map.
global uniform vec3 tone_shade;
global uniform vec3 tone_deep;
// The light on textured land: shade below a surface, shade that the sky reaches, and the light of the sun.
global uniform vec3 day_shade;
global uniform vec3 day_sky;
global uniform vec3 day_sun;

// Random numbers from 0 to 1 for whole numbers. The arithmetic is exact on purpose. Fractions are rounded differently from one
// line of a shader to the next on some graphics cards, and then squares of noise disagree about a corner and the ground shows cuts.
const uvec2 SCATTER = uvec2(2654435761u, 2246822519u);
float scattered(uint n) {
	n = (n ^ (n >> 15u)) * 739982445u;
	n = (n ^ (n >> 12u)) * 695872825u;
	return float((n ^ (n >> 15u)) >> 8u) / 16777216.0;
}
float hash(vec2 whole) { uvec2 n = uvec2(ivec2(whole)) * SCATTER; return scattered(n.x ^ n.y); }
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	uvec2 a = uvec2(ivec2(i)) * SCATTER, b = a + SCATTER;
	return mix(mix(scattered(a.x ^ a.y), scattered(b.x ^ a.y), f.x), mix(scattered(a.x ^ b.y), scattered(b.x ^ b.y), f.x), f.y);
}
// Paper grain fixed to the surface. Its cells double in size as the view moves away, so it always covers about a pixel.
vec3 grained(vec3 c, vec2 p) {
	// Paper belongs to the comic book.
	if (textured) return c;
	vec2 w = fwidth(p);
	float s = log2(max(max(w.x, w.y), 1e-5) * 1.5), a = exp2(-floor(s));
	float g = mix(hash(floor(p * a)), hash(floor(p * a * 0.5)), fract(s)) - 0.5;
	c *= 1.0 + g * 0.18;
	return g > 0.487 ? mix(c, vec3(0.10, 0.05, 0.07), 0.55) : c;
}
// Zero below a cloud and one in an opening. Takes the place on level ground that lies on the same line to the sun.
float open_sky(vec2 at) {
	return smoothstep(0.32, 0.66, textureLod(clouds, at / 2048.0 - drift.xy, 0.0).r * 0.65 + textureLod(clouds, at / 1266.0 - drift.zw, 0.0).g * 0.35);
}
// The warm or cold tint of light.
vec3 daylight(float open) { return soft > 0.0 ? mix(textured ? vec3(0.84, 0.90, 0.88) : vec3(0.72, 0.78, 0.92), textured ? vec3(1.12, 1.07, 0.96) : vec3(1.14, 1.09, 0.97), mix(0.5, open, sky)) : vec3(1.0); }
// Never brighter than white, or paint would glow.
vec3 linear(vec3 c) { c = min(c, 1.0); return mix(c / 12.92, pow((max(c, 0.0) + 0.055) / 1.055, vec3(2.4)), step(0.04045, c)); }
