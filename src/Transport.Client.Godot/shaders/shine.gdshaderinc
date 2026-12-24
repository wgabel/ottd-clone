// Highlights on metal and glass. The first value switches glints along edges and the second painted shine.
global uniform vec2 shine;
const vec3 CREAM = vec3(1.0, 0.95, 0.80);

// How well a surface throws the sun at the camera, from 0 to 1. Both are so far away that this is the same everywhere on
// a flat face. Flat tops are treated as brushed along the vehicle or rail, so that they change when it turns.
float caught(vec3 n, vec3 across, vec3 sun, vec3 eye) {
	vec2 h = sun.xz + eye.xz;
	h /= length(h) + 0.15;
	float side = dot(normalize(n.xz + 1e-5), h), top = abs(dot(normalize(across.xz + 1e-5), h));
	return clamp(mix(side, top, step(0.6, abs(n.y))), 0.0, 1.0);
}
// Fades out where marks would be only sparkle. Takes metres per pixel.
float near(float metres) { return 1.0 - smoothstep(0.09, 0.22, metres); }
