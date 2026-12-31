// The land from painted textures. The maps of the world say what kind of ground a place has, and each kind is a family of textures.
// Nothing is stored for the mix, so it fits every world. Part of ground.gdshader. Terrain.cs lists the textures in the same order.
uniform sampler2DArray tiles : repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2DArray tilts : repeat_enable, filter_linear_mipmap_anisotropic;
const int STEPPE = 0, PASTURE = 1, LOESS = 2, SAGE = 3, MOOR = 4, HARDPAN = 5, SALT = 6,
	PALE = 7, RIDGES = 8, SUNWASH = 9, MINT = 10, OLIVE = 11, ROSE = 12, BLOOM = 13,
	MOSS = 14, LICHEN = 15, SILT = 16, MUD = 17, CLAY = 18, MARL = 19, ASH = 20, SAND = 21, GRAVEL = 22, SCREE = 23,
	SLATE = 24, LIMESTONE = 25, OXIDE = 26, BASALT = 27, ALL = 28;
// Metres that one tile covers in close views.
uniform float tile_metres[ALL];
// Shade below a surface, shade that the sky reaches, and the light of the sun.
uniform vec3 daytime[3];
// Which country a place belongs to, how wet it is, and the way downhill in both directions with one half for none.
uniform sampler2D country : repeat_disable, filter_linear;

// Color, and in alpha from -0.5 to 0.5 how high a spot stands. Tilt goes to the right and up in the picture. Tiles grow in wide
// views, or their repeats would show.
vec4 tile(int k, vec2 q, float metres, out vec2 tilt) {
	float far = max(log2(metres / 0.16), 0.0), size = tile_metres[k] * exp2(floor(far)), next = smoothstep(0.1, 0.9, fract(far)), layer = float(k);
	vec2 a = q / size, ax = dFdx(q) / size, ay = dFdy(q) / size;
	vec4 c = textureGrad(tiles, vec3(a, layer), ax, ay);
	vec2 t = textureGrad(tilts, vec3(a, layer), ax, ay).rg;
	if (next > 0.0) {
		vec2 b = a * 0.5 + 0.37;
		c = mix(c, textureGrad(tiles, vec3(b, layer), ax * 0.5, ay * 0.5), next);
		t = mix(t, textureGrad(tilts, vec3(b, layer), ax * 0.5, ay * 0.5).rg, next);
	}
	tilt = t * 2.0 - 1.0;
	return vec4(c.rgb, c.a - 0.5);
}

// How much of a texture is seen where several meet. What stands out shows first, so grass reaches between stones. No share ever
// ends suddenly, or a border would look cut out. From afar single stones are too small and textures only fade into each other.
float share_of(float weight, float height, float metres) { return weight * weight * exp2(height * mix(9.0, 2.0, smoothstep(0.15, 0.9, metres))); }

// Long streaks that run downhill, like soil and seeds that rain has washed. Way is the way downhill. Noise is stretched along one of
// twelve fixed ways, and the two nearest ones blend, so that streaks bend with the land without a search for their path. Around one half.
float streaked(vec2 p, vec2 way, vec2 size, float key) {
	float turn = atan(way.y, way.x) * 12.0 / PI, first = floor(turn), sum = 0.0, next = smoothstep(0.2, 0.8, turn - first);
	for (int i = 0; i < 2; i++) {
		// The same streaks lie along a way and against it.
		float number = mod(first + float(i), 12.0), a = number * PI / 12.0;
		vec2 along = vec2(cos(a), sin(a));
		sum += noise(vec2(dot(p, along) / size.y, dot(p, vec2(-along.y, along.x)) / size.x) + key + number * 17.0) * (i == 0 ? 1.0 - next : next);
	}
	return sum;
}

// Spot is the place in the world and p the same place shifted, so that every world has its own patches. High is how many metres the
// view shows from top to bottom. Much is how sandy a place is, stony how close it is to rock, dug how much of it is
// earthworks and level_land how level it is.
vec3 textured_ground(vec2 spot, vec2 p, float metres, float high, float much, float stony, float dug, float level_land, out vec2 tilt) {
	vec4 here = textureLod(soil, on_sheet(spot), 0.0);
	// Uneven land of several sizes tears every border.
	float large = noise(p * 0.0055 + 5.0), middle = noise(p * 0.021 + 31.0), small = noise(p * 0.09 + 77.0), torn = noise(p * 0.37 + 101.0);
	float ragged = (middle - 0.5) * 0.45 + (small - 0.5) * 0.35 + (torn - 0.5) * 0.2;
	vec4 lie = textureLod(country, on_sheet(spot), 0.0);
	// How much grows here, see Growth.cs: bare soil, then dry grass, meadow and forest. Only neighbours on this scale ever meet. Streaks
	// carry one a little into the next. They fade out on tops and in hollows, and thin ones in wide views.
	vec2 way = lie.ba * 2.0 - 1.0;
	float runs = smoothstep(0.12, 0.6, length(way)), near = 1.0 - smoothstep(0.7, 2.2, metres), broad = 0.0, thin = 0.0;
	if (runs > 0.0) {
		vec2 q = p + (vec2(middle, noise(p * 0.021 + 63.0)) - 0.5) * 34.0;
		broad = (streaked(q, way, vec2(24.0, 170.0), 601.0) - 0.5) * runs;
		if (near > 0.0) thin = (streaked(q, way, vec2(6.0, 60.0), 701.0) - 0.5) * runs * near;
	}
	float grows = here.r + ragged * 0.14 + broad * 0.20 + thin * 0.13;

	// First the kind of ground. Together all kinds are 1.
	float left = 1.0 - dug;
	float stones = left * smoothstep(0.1, 0.9, stony + ragged * 0.7); left -= stones;
	float sands = left * smoothstep(0.15, 0.85, much + ragged * 0.5); left -= sands;
	// Swamps end quickly on the map, so their border is spread out here. Mud lies in patches between wet meadows.
	vec2 s = on_sheet(spot), e = vec2(28.0 / extent, 0.0);
	float swamp = 0.2 * (textureLod(shores, s, 0.0).g + textureLod(shores, s + e.xy, 0.0).g + textureLod(shores, s - e.xy, 0.0).g + textureLod(shores, s + e.yx, 0.0).g + textureLod(shores, s - e.yx, 0.0).g);
	float mire = left * smoothstep(0.1, 0.9, swamp + ragged * 0.7), bog = mire * smoothstep(0.32, 0.72, noise(p * 0.028 + 221.0) * 0.6 + small * 0.4); left -= mire;
	float forest = left * smoothstep(0.15, 0.85, here.g + ragged * 0.9); left -= forest;
	// Trees never stand on salt or bare earth. Meadow lies around every forest.
	float treeless = 1.0 - smoothstep(0.02, 0.25, here.g);
	float ruined = smoothstep(0.35, 0.8, here.a + ragged * 0.3), barren = smoothstep(0.54, 0.28, grows);
	// Ash lies in small patches at ruins, and open earth only where hardly anything grows.
	float bald = left * treeless * max(ruined * smoothstep(0.70, 0.84, noise(p * 0.028 + 251.0) * 0.75 + small * 0.25), barren * smoothstep(0.45, 1.05, here.b * 0.75 + ragged + thin * 0.8)); left -= bald;
	float parched = left * treeless * barren; left -= parched;
	float green = left * max(smoothstep(0.64, 0.86, grows), smoothstep(0.0, 0.3, here.g)); left -= green;
	float dry = left;
	green += mire - bog;

	// Two countries. Each stretches over several regions and has families of its own for open land.
	float plains = smoothstep(0.50, 0.62, lie.r + ragged * 0.14), steppe = 1.0 - plains;

	// Then the family: a main texture, a companion in patches of some 30 m, and small accents that only close views show.
	float close = 1.0 - smoothstep(0.30, 0.95, metres);
	vec2 bent = p + (vec2(noise(p * 0.07 + 401.0), noise(p * 0.07 + 431.0)) - 0.5) * 22.0 + (vec2(torn, noise(p * 0.33 + 491.0)) - 0.5) * 7.0;
	float frayed = (noise(p * 0.6 + 521.0) - 0.5) * 0.22 + (noise(p * 1.7 + 551.0) - 0.5) * 0.14;
	float b = mix(0.35, smoothstep(0.30, 0.72, noise(bent * 0.034 + 301.0) * 0.7 + noise(bent * 0.11 + 311.0) * 0.3 + frayed * 0.5 + thin * 0.5 + broad * 0.3), close), a = 1.0 - b;
	float spots = smoothstep(0.50, 0.86, noise(bent * 0.055 + 331.0) * 0.65 + noise(bent * 0.19 + 341.0) * 0.35 + frayed) * close;
	float specks = smoothstep(0.54, 0.92, noise(bent * 0.13 + 361.0) * 0.6 + noise(bent * 0.31 + 371.0) * 0.4 + frayed) * close;
	float rest = 1.0 - max(spots, specks), either = max(spots, specks);
	float lush = 0.6 * max(smoothstep(0.80, 0.96, grows), mire), autumn = smoothstep(0.38, 0.68, noise(p * 0.013 + 141.0) + ragged * 0.25), crust = smoothstep(0.42, 0.80, noise(p * 0.009 + 201.0) + ragged * 0.3) * smoothstep(0.30, 0.18, lie.g) * level_land;
	// Salt lies only on level ground in the driest parts.

	float w[ALL];
	w[STEPPE] = steppe * dry * rest * a;
	w[PASTURE] = steppe * (dry * rest * b + green * spots * 0.5);
	w[LOESS] = steppe * (dry * spots * 0.7 + parched * rest * b) + plains * parched * rest * a;
	w[SAGE] = steppe * (green * rest * a * (1.0 - lush) + dry * spots * 0.3);
	w[MOOR] = steppe * green * rest * b * (1.0 - lush);
	w[HARDPAN] = steppe * parched * (rest * a * (1.0 - crust) + spots * 0.6) + plains * parched * rest * b * (1.0 - crust);
	w[SALT] = parched * rest * (steppe * a + plains * b) * crust;
	w[PALE] = plains * green * rest * a * (1.0 - lush);
	w[RIDGES] = plains * (green * rest * b * (1.0 - lush) + dry * spots * 0.5);
	w[SUNWASH] = plains * (dry * rest * a + parched * spots * 0.5);
	w[MINT] = plains * green * rest * a * lush * 1.6;
	w[OLIVE] = plains * green * (rest * b * lush * 1.6 + spots);
	w[ROSE] = plains * (dry * rest * b + parched * spots * 0.5 + bald * rest * (1.0 - ruined) * a);
	w[BLOOM] = plains * (dry * 0.5 + green) * specks;
	w[MOSS] = forest * rest * (1.0 - autumn) + steppe * green * (specks + rest * lush);
	w[LICHEN] = forest * rest * autumn;
	w[SILT] = forest * either + bog * b + dug * 0.5 + plains * bald * rest * (1.0 - ruined) * b;
	w[MUD] = bog * a;
	w[CLAY] = steppe * bald * rest * (1.0 - ruined) * a * 0.6;
	w[MARL] = steppe * bald * rest * (1.0 - ruined) * mix(0.5, 1.0, b);
	w[ASH] = bald * rest * ruined;
	w[SAND] = sands;
	w[GRAVEL] = (steppe * dry + parched) * specks * 0.9 + bald * either + stones * b + dug * 0.5;
	w[SCREE] = stones * a;
	w[SLATE] = w[LIMESTONE] = w[OXIDE] = w[BASALT] = 0.0;

	vec3 sum = vec3(0.0);
	float all = 0.0;
	tilt = vec2(0.0);
	for (int k = 0; k < SLATE; k++) {
		// Too little to see.
		float weight = w[k] - 0.02;
		if (weight <= 0.0) continue;
		vec2 t;
		vec4 c = tile(k, p, metres, t);
		float much_of = share_of(weight, c.a, metres);
		sum += c.rgb * much_of;
		tilt += t * much_of;
		all += much_of;
	}
	tilt /= all;
	// Broad lighter and darker areas hide the repeats. The floor of forests is darker, most of all in views without trees.
	return sum / all * (0.86 + 0.28 * large) * (1.0 - forest * mix(0.15, 0.45, smoothstep(1600.0, 1700.0, high)));
}

// One rock from the sides and from above. Layers that lean in the picture are turned until they are level.
vec4 cut_rock(int k, vec2 p, vec3 part, float metres, float turn, out vec3 tilt) {
	float s = sin(turn), t = cos(turn);
	mat2 m = mat2(vec2(t, s), vec2(-s, t));
	vec2 tx, ty, tz;
	vec4 c = tile(k, m * vec2(p.y, -at.y), metres, tx) * part.x + tile(k, p, metres, ty) * part.y + tile(k, m * vec2(p.x, -at.y), metres, tz) * part.z;
	// Pictures count down and tilts count up.
	tx = vec2(tx.x * t - tx.y * s, tx.y * t + tx.x * s);
	tz = vec2(tz.x * t - tz.y * s, tz.y * t + tz.x * s);
	tilt = vec3(0.0, tx.y, tx.x) * part.x + vec3(ty.x, 0.0, -ty.y) * part.y + vec3(tz.x, tz.y, 0.0) * part.z;
	return c;
}

// Slate where the land is wet and limestone where it is dry, both over large areas. Tables have level red layers and volcanoes
// basalt. Alpine summits are covered with pale ash.
vec3 textured_rock(vec2 p, vec3 n, float metres, float wet, out vec3 tilt) {
	vec3 part = pow(abs(n) + 0.001, vec3(6.0));
	part /= part.x + part.y + part.z;
	float ragged = (noise(p * 0.021 + 31.0) - 0.5) * 0.5 + (noise(p * 0.09 + 77.0) - 0.5) * 0.3, usual = 1.0 - min(kinds.x + kinds.y + kinds.z, 1.0);
	float damp = smoothstep(0.26, 0.66, wet * 0.5 + 0.22 + (noise(p * 0.0021 + 40.0) - 0.5) * 0.9 + ragged * 0.25);
	float w[4] = {usual * damp, usual * (1.0 - damp) + kinds.y, kinds.x, kinds.z}, all = 0.0, height = 0.0;
	vec3 sum = vec3(0.0);
	tilt = vec3(0.0);
	for (int k = 0; k < 4; k++) {
		float weight = w[k] - 0.02;
		if (weight <= 0.0) continue;
		vec3 t;
		vec4 c = cut_rock(SLATE + k, p, part, metres, k == 2 ? -0.38 : 0.0, t);
		float much_of = share_of(weight, c.a, metres);
		// The planes of slate are strong enough without help.
		sum += c.rgb * much_of;
		tilt += t * (k == 0 ? 0.6 : 1.0) * much_of;
		height += c.a * much_of;
		all += much_of;
	}
	sum /= all;
	tilt /= all;
	float ashen = at.y + ragged * 40.0 + height / all * 24.0 - (1.0 - n.y) * 26.0 - gully.y * 16.0 - ash_from;
	sum = mix(sum, mix(ash[0], ash[1], 0.5 + height / all) * 0.95, smoothstep(-10.0, 14.0, ashen) * usual);
	// Gullies lie in the shade, and dust gathers at the foot.
	return mix(sum, earth[3] * 0.85, 0.35 * smoothstep(0.25, 0.7, foot + ragged * 0.4)) * (1.0 - 0.25 * smoothstep(0.2, 1.0, gully.y));
}

// Light on a surface that leans to n. Bumps get light and shade of their own. Broad is the slope without its bumps. Where it turns
// away from the sun it loses light faster than in nature, so that also gentle hills have a dark side. Level land keeps its light.
vec3 lighted(vec3 c, vec3 n, vec3 broad, out vec3 dark) {
	dark = c * mix(daytime[0], daytime[1], 0.5 + 0.5 * n.y);
	float turned = clamp(dot(broad, sun) / sun.y, 0.0, 1.0);
	return dark + c * daytime[2] * min(max(dot(n, sun), 0.0) / sun.y, 1.55) * turned * turned;
}

// Clear shallows over sand, then turquoise, then the blue-green deep. The shore itself is where the rules have it.
vec3 clear_lake(vec3 c, vec2 p, float inside, float metres, float time) {
	float edge = inside + (noise(p * 0.9 + 19.0) - 0.5) * mix(0.6, 5.0, smoothstep(0.2, 1.5, metres));
	// Wet ground at the water.
	if (edge < 0.0) return c * (1.0 - 0.28 * smoothstep(-3.0, -0.2, edge));
	// The surface moves slowly, its depth does not.
	vec2 q = p + WAY * time * 0.35 * wind;
	float sheen = 0.5 + ((noise(q * vec2(0.11, 0.42)) - 0.5) * 0.6 + (noise(q * vec2(0.35, 1.3) + 57.0) - 0.5) * 0.6) * (1.0 - smoothstep(0.4, 1.4, metres));
	float deep = inside + (noise(p * 0.028 + 8.0) - 0.5) * 16.0 * smoothstep(0.0, 24.0, inside) + (sheen - 0.5) * 7.0 * smoothstep(0.0, 9.0, inside);
	vec3 o = mix(water[0], water[1], smoothstep(3.0, 21.0, deep));
	o = mix(o, water[2], smoothstep(16.0, 62.0, deep));
	// The bed shows through where it is shallow.
	o = mix(o, c * vec3(0.62, 0.92, 0.88), 0.6 * smoothstep(7.0, 0.0, deep)) * (0.90 + 0.20 * sheen);
	if (wind <= 0.0) return o;
	float crest = smoothstep(0.68, 0.85, sheen) * smoothstep(0.45, 0.7, noise(vec2(p.x * 0.02 - time * 0.03, p.y * 0.02)));
	o = mix(o, ripple, 0.22 * crest * wind * smoothstep(8.0, 20.0, inside));
	return mix(o, ripple, 0.85 * surf(p, vec4(0.5), inside, metres, time) * wind);
}
