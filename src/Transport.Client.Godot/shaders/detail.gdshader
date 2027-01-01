shader_type spatial;
// Both sides, because the flaps below the edges of tiles are seen from either. World coordinates, because neighbours then compute exactly the
// same place for a vertex that they share. With a matrix for each tile, single pixels between them stayed empty.
render_mode world_vertex_coords, cull_disabled, specular_disabled;

// Land of the detail lab. Every vertex slides from the surface of the coarser level to its own as the camera comes closer. DetailTiles.cs
// sets everything here.

// The camera and the switches. They are global, because tiles with fine shading have materials of their own.
global uniform vec3 detail_eye;
global uniform float detail_scale;
global uniform bool detail_slides;
// The tricks in DetailTricks.cs.
global uniform bool detail_textured;
global uniform bool detail_refined;
global uniform bool detail_shifted;
global uniform bool detail_stacked;
global uniform bool detail_sided;
global uniform bool detail_lined;
global uniform bool detail_tinted;
// Whether height decides the color, and where the gradient begins and ends in metres.
global uniform bool detail_dyed;
global uniform vec2 detail_dye_ends;
// Snow: where it begins as a share of the gradient, and the angles at which it gets thin and ends.
global uniform bool detail_snowy;
global uniform vec3 detail_snow;
global uniform bool detail_hollows;
global uniform bool detail_dark;
uniform float dye_bare = 1.0;
uniform vec3 snow_color : source_color;
uniform vec3 bare_rock : source_color;
// The light on level land. Without it there, the warm sun would change the colors of the gradient.
uniform vec3 dye_light = vec3(1.0);
uniform sampler2D dyes : source_color, repeat_disable, filter_linear;

// How the land leans between the corners, see DetailMesh.Leans, with so many places along a side of a square.
uniform bool shaded = false;
uniform sampler2D leans : repeat_disable, filter_linear_mipmap_anisotropic;
uniform float finer = 4.0;
// Squares along a side of a tile.
uniform float side = 16.0;
// Vertices slide between these two shares of the distance at which their level begins.
uniform float whole = 0.85;
uniform float gone = 0.97;
// The textures of the game, see Terrain.cs: color with the height of each spot in alpha, and the way it leans.
uniform sampler2DArray tiles : repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2DArray tilts : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float tile_metres[28];
// Steppe, moor, scree and slate in the textures above.
uniform int kinds[4];
// Metres that a fine copy of any texture covers.
uniform float fine_metres = 3.5;
uniform vec3 low_grass : source_color;
uniform vec3 high_grass : source_color;
uniform vec3 stone : source_color;
uniform vec3 line_color : source_color;

// Metres between vertices, the distance at which this level begins, and how far a new tile has come from 0 to 1.
instance uniform float step_size = 1.0;
instance uniform float reach = 1.0;
instance uniform float grown = 1.0;
instance uniform vec4 tint : source_color = vec4(1.0);

varying vec3 up;
varying vec2 square;
varying float height;
varying float steep;
varying vec3 at;
// How much of its own shape a vertex has, from 0 to 1.
varying float part_own;

void vertex() {
	float own = detail_slides ? (1.0 - smoothstep(whole * reach, gone * reach, distance(VERTEX, detail_eye))) * grown : 1.0;
	part_own = own;
	// CUSTOM0 is the old height, the old slope in x and z, and 1 for the outer end of a flap below an edge.
	height = mix(CUSTOM0.x, VERTEX.y, own);
	up = normalize(mix(normalize(vec3(-CUSTOM0.y, 1.0, -CUSTOM0.z)), NORMAL, own));
	steep = mix(UV.y, UV.x, own);
	square = (VERTEX.xz - MODEL_MATRIX[3].xz) / step_size;
	VERTEX.y = height - CUSTOM0.w * step_size * 1.5;
	// Flaps reach below the neighbour, or one could look down between two of them.
	VERTEX.xz += (step(vec2(side - 0.01), square) - step(square, vec2(0.01))) * CUSTOM0.w * step_size * 0.25;
	// Textures lie on the land as it is before they lift it, like in DetailLift.cs.
	at = vec3(VERTEX.x, height - mix(UV2.y, UV2.x, own), VERTEX.z);
}

// From here to ground() DetailLift.cs does the same for vertices.
float drawn(vec2 p) {
	uint h = uint(int(p.x)) * 0x8da6b343u + uint(int(p.y)) * 0xd8163841u;
	h ^= h >> 13u;
	h *= 0x9e3779b1u;
	h ^= h >> 16u;
	return float(h & 0xffffffu) / 16777215.0;
}

float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(drawn(i), drawn(i + vec2(1.0, 0.0)), f.x), mix(drawn(i + vec2(0.0, 1.0)), drawn(i + vec2(1.0, 1.0)), f.x), f.y);
}

// A texture that covers so many metres. Slow noise picks one of several shifted places in it, and neighbours blend, so that no pattern repeats.
vec4 copy(int k, vec2 q, float size, out vec2 lean) {
	vec2 a = q / size, ax = dFdx(q) / size, ay = dFdy(q) / size;
	vec4 c = vec4(0.0);
	lean = vec2(0.0);
	float pick = detail_shifted ? noise(a * 0.7 + float(k)) * 8.0 : 0.0, first = floor(pick), next = smoothstep(0.3, 0.7, pick - first);
	for (int i = 0; i < 2; i++) {
		float part = i == 0 ? 1.0 - next : next;
		if (part <= 0.0) continue;
		vec2 b = a + sin(vec2(3.0, 7.0) * (first + float(i)));
		c += textureGrad(tiles, vec3(b, float(k)), ax, ay) * part;
		lean += (textureGrad(tilts, vec3(b, float(k)), ax, ay).rg * 2.0 - 1.0) * part;
	}
	return c;
}

// A texture at its own size. A wide copy adds spots in far views, where the first one is an even color, and a fine copy adds grain
// where the points of the first one would be larger than those of the screen. Alpha is how far the spot stands above the middle.
vec4 grain(int k, vec2 q, float metres, out vec2 lean) {
	float size = tile_metres[k], far = smoothstep(1.0, 5.0, metres * 512.0 / size), near = detail_refined ? 1.0 - smoothstep(0.05, 0.12, metres) : 0.0;
	vec4 middle = textureLod(tiles, vec3(0.5, 0.5, float(k)), 9.0), c = copy(k, q, size, lean);
	c.a -= middle.a;
	vec2 more;
	if (far > 0.0) {
		vec4 wide = copy(k, q, size * 12.0, more);
		c.rgb *= mix(vec3(1.0), wide.rgb / middle.rgb, far * 0.8);
	}
	if (near > 0.0) {
		vec4 fine = copy(k, q, fine_metres, more);
		c.rgb *= mix(vec3(1.0), fine.rgb / middle.rgb, near);
		c.a += (fine.a - middle.a) * near;
		lean += more * near;
	}
	return c;
}

// A texture from the sides and from above, so that it never stretches on cliffs. Lean is a slope in the world.
vec4 around(int k, vec3 n, float metres, out vec3 lean) {
	vec3 part = vec3(0.0, 1.0, 0.0);
	if (detail_sided) {
		part = pow(abs(n) + 0.001, vec3(6.0));
		part = max(part / (part.x + part.y + part.z) - 0.04, 0.0);
		part /= part.x + part.y + part.z;
	}
	vec4 sum = vec4(0.0);
	lean = vec3(0.0);
	vec2 t;
	// Pictures count down and tilts count up.
	if (part.x > 0.0) { sum += grain(k, vec2(at.z, -at.y), metres, t) * part.x; lean += vec3(0.0, t.y, t.x) * part.x; }
	if (part.y > 0.0) { sum += grain(k, at.xz, metres, t) * part.y; lean += vec3(t.x, 0.0, -t.y) * part.y; }
	if (part.z > 0.0) { sum += grain(k, vec2(at.x, -at.y), metres, t) * part.z; lean += vec3(t.x, t.y, 0.0) * part.z; }
	return sum;
}

// How high a spot is, from 0 at the lowest place of the ridges to 1 at the highest.
float share() {
	return (at.y - detail_dye_ends.x) / (detail_dye_ends.y - detail_dye_ends.x);
}

vec3 dye() {
	return texture(dyes, vec2(min(share(), detail_snowy ? dye_bare : 1.0), 0.5)).rgb / dye_light;
}

// How the land leans at a place in its tile, in squares. Wide is how many places of the picture to take together.
vec2 leaning(vec2 p, float wide) {
	vec4 l = textureLod(leans, (clamp(p, 0.0, side) * finer + 0.5) / (side * finer + 1.0), log2(max(wide, 1.0)));
	return mix(l.zw, l.xy, part_own);
}

// How much the land bends around a spot: above 0 in gullies and below 0 on crests. It looks a few pixels of the screen to each side, so that
// tiles of different levels agree.
float hollow(float metres) {
	float far = max(metres * 4.0 / step_size, 1.0 / finer);
	// A tile knows nothing beyond its edge, so there the two places are closer together.
	vec2 low = max(square - far, 0.0), high = min(square + far, side);
	float wide = far * finer;
	float bend = (leaning(vec2(high.x, square.y), wide).x - leaning(vec2(low.x, square.y), wide).x) / (high.x - low.x)
		+ (leaning(vec2(square.x, high.y), wide).y - leaning(vec2(square.x, low.y), wide).y) / (high.y - low.y);
	return bend * 2.0 * far;
}

// How much of a spot is white, and how far it is above the snow line from 0 to 1. The wide shape of the land decides together with the folds on it, or far views, where folds are smooth, would have
// much more snow than near ones.
vec2 snow(vec3 folds, float metres) {
	float angle = 0.7 * atan(steep) + 0.3 * acos(clamp(folds.y, 0.0, 1.0));
	if (detail_hollows && shaded) angle -= 0.35 * tanh(hollow(metres) * 0.9);
	// Without this the line would be as even as the edge of a lake. A line at the lowest place leaves nothing bare.
	float torn = (noise(at.xz * 0.006) - 0.5) * 0.12 + (noise(at.xz * 0.04) - 0.5) * 0.05;
	float high = smoothstep(-0.1, 0.0, share() + torn * smoothstep(0.0, 0.15, detail_snow.x) - detail_snow.x);
	return vec2(1.0 - smoothstep(detail_snow.y, detail_snow.z, angle), 1.0) * high;
}

// Grass, then loose stones, then rock where it is steeper. What stands out shows first, so grass fills the gaps between stones.
vec3 ground(vec3 broad, float metres, inout vec3 n) {
	float torn = (noise(at.xz * 0.021) - 0.5) * 0.30 + (noise(at.xz * 0.13) - 0.5) * 0.16;
	float rock = smoothstep(0.50, 0.78, steep + torn), green = 1.0 - smoothstep(0.30, 0.55, steep + torn), moor = smoothstep(0.35, 0.65, noise(at.xz * 0.006 + 9.0));
	float shares[4] = {green * (1.0 - moor), green * moor, max(1.0 - green - rock, 0.0), rock}, all = 0.0;
	vec3 sum = vec3(0.0), lean = vec3(0.0), even = vec3(0.0);
	for (int i = 0; i < 4; i++) {
		if (shares[i] < 0.02) continue;
		vec3 l;
		vec4 c = around(kinds[i], broad, metres, l);
		float much = detail_stacked ? shares[i] * shares[i] * exp2(c.a * 9.0) : shares[i];
		// Hollows lie in the shade.
		sum += c.rgb * clamp(1.0 + 0.7 * c.a, 0.3, 1.5) * much;
		even += textureLod(tiles, vec3(0.5, 0.5, float(kinds[i])), 9.0).rgb * much;
		lean += l * much * (i == 3 ? 1.0 : 0.7);
		all += much;
	}
	// From afar the folds of the land carry the picture, and a texture at full strength would hide them.
	float calm = shaded ? smoothstep(0.08, 0.8, metres) : 0.0;
	n = normalize(n + lean / all * 0.75 * (1.0 - 0.9 * calm));
	vec3 c = mix(sum / all, even / all, 0.75 * calm);
	if (!detail_dyed) return c;
	// Only how light a spot of the texture is beside the rest of it.
	const vec3 light = vec3(0.2126, 0.7152, 0.0722);
	return dye() * dot(c, light) / dot(even / all, light);
}

void fragment() {
	// Textures are laid by the smooth shape, and only the light follows the folds.
	vec3 broad = normalize(up), n = broad;
	if (shaded) {
		vec4 l = texture(leans, (clamp(square, 0.0, side) * finer + 0.5) / (side * finer + 1.0));
		vec2 lean = mix(l.zw, l.xy, part_own);
		n = normalize(vec3(-lean.x, 1.0, -lean.y));
	}
	vec3 c, folds = n;
	float metres = length(VERTEX) / detail_scale;
	if (detail_textured) c = ground(broad, metres, n);
	else if (detail_dyed) c = dye();
	else c = mix(mix(low_grass, high_grass, smoothstep(-60.0, 250.0, height)), stone, smoothstep(0.45, 0.65, steep));
	if (detail_snowy) {
		vec2 lies = snow(folds, metres);
		float white = lies.x;
		if (detail_dark) c = mix(c, bare_rock, 0.85 * lies.y);
		c = mix(c, snow_color, white);
		// It covers the stones.
		n = normalize(mix(n, folds, 0.7 * white));
	}
	if (detail_tinted) c = mix(c, tint.rgb, 0.65);
	if (detail_lined) {
		// Both directions and the cut of every square.
		vec3 w = vec3(square, square.x - square.y);
		vec3 away = abs(fract(w - 0.5) - 0.5) / max(fwidth(w), vec3(1e-5));
		c = mix(c, line_color, 0.8 * (1.0 - smoothstep(0.4, 1.3, min(away.x, min(away.y, away.z)))));
	}
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	ALBEDO = c;
	ROUGHNESS = 1.0;
}
