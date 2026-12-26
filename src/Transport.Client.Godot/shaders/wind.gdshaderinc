// Bends plants. Paint and ink must use the same function, or outlines would come off.
// The client sets the strength, because the shadow pass does not know how wide the view is.
global uniform float wind;
// Where it blows to, on the map.
const vec2 WAY = vec2(0.92, 0.39);
// How far the top leans as a share of the plant's size, the height of the top in the model, and the flutter.
uniform vec3 sway = vec3(0.0, 1.0, 0.0);

vec3 blown(vec3 v, mat4 model, float time) {
	if (wind <= 0.0 || sway.x <= 0.0) return v;
	const vec2 way = WAY;
	vec2 root = model[3].xz;
	// Gusts are fronts about 110 m apart that cross the map at 10 m/s, bent and uneven sideways.
	float along = dot(root, way) / 18.0 - time * 0.55, side = dot(root, vec2(-way.y, way.x)) / 31.0;
	float gust = smoothstep(0.1, 0.95, 0.5 + 0.3 * sin(along + 0.9 * sin(side)) + 0.2 * sin(along * 0.43 + side * 1.3));
	// Every plant also swings on its own.
	float swing = sin(time * 1.5 + root.x * 1.7 + root.y * 2.3) * (0.1 + 0.15 * gust);
	float flutter = sin(time * 6.0 + v.x * 2.1 + v.z * 2.9 + root.x) * sway.z * (0.2 + 0.8 * gust);
	float height = max(v.y, 0.0) / sway.y;
	vec3 lean = vec3(way.x, 0.0, way.y) * (0.1 + 0.8 * gust + swing) * sway.x + vec3(-way.y, 0.0, way.x) * flutter;
	return v + transpose(mat3(model)) * lean / length(model[1].xyz) * height * height * wind;
}
