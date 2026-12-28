// The land as an oil painting. Every color comes from a soft field and is dragged along by brush strokes, so colors mix inside a
// stroke. Strokes are level on flat land, run down slopes and stand upright on rock. Part of ground.gdshader.
// Red says which color a stroke took from the palette, and green how thick the paint lies along its hairs.
uniform sampler2D strokes : repeat_enable, filter_linear_mipmap_anisotropic;
// Metres that the texture covers in close views.
const float CANVAS = 44.0;
const float TURNS = 16.0;

// Strokes along x. They get larger as the view moves away, or a wide view would lose them.
vec2 brushed(vec2 q, vec2 dx, vec2 dy, float metres) {
	float far = max(log2(metres / 0.09), 0.0) * 0.8, size = CANVAS * exp2(floor(far)), next = smoothstep(0.2, 0.8, fract(far));
	vec2 fine = mix(textureGrad(strokes, q / size, dx / size, dy / size).rg, textureGrad(strokes, q / size * 0.5 + 0.37, dx / size * 0.5, dy / size * 0.5).rg, next);
	vec2 broad = textureGrad(strokes, q / size * 0.27 + 0.61, dx / size * 0.27, dy / size * 0.27).rg;
	// Two pictures laid over each other are paler than one.
	return clamp((mix(fine, broad, 0.42) - 0.5) * 1.5 + 0.5, 0.0, 1.0);
}

vec2 turned(vec2 p, float step_of) { float a = step_of * PI / TURNS, s = sin(a), t = cos(a); return vec2(p.x * t + p.y * s, p.y * t - p.x * s); }

// Strokes in the direction of way. Only some directions exist and two of them are mixed, or strokes would tear where the land bends.
vec2 along_way(vec2 p, vec2 way, float metres) {
	float turn = atan(way.y, way.x) / PI * TURNS, one = floor(turn), part = smoothstep(0.25, 0.75, turn - one);
	vec2 dx = dFdx(p), dy = dFdy(p);
	return mix(brushed(turned(p, one), turned(dx, one), turned(dy, one), metres), brushed(turned(p, one + 1.0), turned(dx, one + 1.0), turned(dy, one + 1.0), metres), part);
}

vec2 ground_strokes(vec2 p, vec3 n, float metres) {
	float steep = smoothstep(0.02, 0.11, length(n.xz));
	vec2 level = brushed(p, dFdx(p), dFdy(p), metres);
	vec2 st = steep > 0.0 ? mix(level, along_way(p, normalize(n.xz + 1e-6), metres), steep) : level;
	// Lively strokes lie in groups with calm paint between them.
	return mix(vec2(0.5), st, mix(0.38, 1.12, smoothstep(0.36, 0.66, noise(p * 0.017 + 47.0) * 0.6 + noise(p * 0.006 + 27.0) * 0.4)));
}

vec3 ramp5(vec3 c[5], float t) {
	t = clamp(t, 0.0, 1.0) * 4.0;
	int i = min(int(t), 3);
	return mix(c[i], c[i + 1], smoothstep(0.0, 1.0, t - float(i)));
}
vec3 ramp3(vec3 a, vec3 b, vec3 c, float t) { t = clamp(t, 0.0, 1.0) * 2.0; return t < 1.0 ? mix(a, b, t) : mix(b, c, t - 1.0); }

// A soft or a crisp edge of two paints. Some parts of every edge are lost and others are found.
float edged(float much, float stroke, float lost) { return smoothstep(-0.5, 0.5, (much - 0.5 + (stroke - 0.5) * 0.55) / mix(0.12, 0.6, lost)); }

// Meadow, bare earth, sand, mud and the floor of forests.
vec3 meadow(vec2 spot, vec2 p, vec2 st, float metres, float high, float much) {
	vec4 here = textureLod(soil, on_sheet(spot), 0.0);
	vec2 w = p + (vec2(noise(p * 0.011 + 3.0), noise(p * 0.011 + 83.0)) - 0.5) * 70.0;
	float large = noise(w * vec2(0.0052, 0.0078) + 5.0), middle = noise(w * vec2(0.019, 0.034) + 31.0), lost = smoothstep(0.3, 0.7, noise(p * 0.014 + 61.0));
	float tone = (large - 0.5) * 1.15 + (middle - 0.5) * 0.55 + 0.50 - (here.r - 0.4) * 0.62 + (st.r - 0.5) * 0.34;
	vec3 c = ramp5(grass, tone);
	// Bare earth, and pale dust where ruins are.
	float bald = here.b * 0.95 - 0.06 + (middle - 0.5) * 0.75 + (large - 0.5) * 0.3;
	vec3 soiled = mix(ramp3(earth[1], earth[2], earth[3], 0.5 + (middle - 0.5) * 0.9 + (st.r - 0.5) * 0.8), ramp3(stone[1], stone[2], stone[3], 0.55 + (st.r - 0.5) * 0.9), 0.55 * smoothstep(0.35, 0.75, here.a));
	c = mix(c, soiled, 0.85 * edged(bald, st.r, lost));
	// Dry sand in long level shapes.
	float sands = edged(much + (middle - 0.5) * 0.35, st.r, 0.35 + 0.65 * lost);
	c = mix(c, ramp3(sand[0], sand[1], sand[2], 0.55 + (large - 0.5) * 0.7 + (st.r - 0.5) * 0.65), sands);
	float swamp = textureLod(shores, on_sheet(spot), 0.0).g;
	if (swamp > 0.0) {
		vec3 bog = ramp3(mud[0], mud[1], mud[2], 0.5 + (middle - 0.5) * 1.2 + (st.r - 0.5) * 0.6);
		bog = mix(bog, grass[0], 0.6 * edged(noise(p * 0.07 + 15.0), st.r, 0.6));
		c = mix(c, bog, 0.9 * edged(swamp + (middle - 0.5) * 0.4, st.r, lost));
	}
	// Leaves and shade below trees. Views without trees show forests as dark masses.
	float wood = smoothstep(0.15, 0.75, here.g + (st.r - 0.5) * 0.35), calm = smoothstep(0.12, 0.7, metres);
	c = mix(c, mix(litter[0], litter[1], st.r), wood * mix(0.55, 0.8, calm));
	return mix(c, mix(litter[0], grass[0], 0.35 + 0.4 * st.r) * 0.8, 0.75 * wood * smoothstep(1600.0, 1700.0, high));
}

// Light on grass and earth. L is 0 on level land, 1 where a slope faces the sun and -1 where it turns away.
vec3 sunlit(vec3 c, float l, vec2 st, out vec3 dark) {
	dark = mix(c * tone_shade, tone_deep, 0.30) * (0.94 + 0.12 * st.g);
	l += (st.r - 0.5) * 0.22 * smoothstep(0.02, 0.2, abs(l));
	vec3 bright = c * vec3(1.06, 1.02, 0.95);
	bright = l > 0.0 ? mix(bright, c * vec3(1.18, 1.08, 0.88) + vec3(0.07, 0.045, 0.0), min(l, 1.0)) : mix(bright, dark, min(-l, 1.0) * 0.88);
	// Thick paint catches the light along the hairs of the brush.
	return max(bright * (0.965 + 0.07 * st.g), dark);
}

// Clear shallows over sand, then turquoise, then the blue-green deep. The shore itself is where the rules have it.
vec3 oil_lake(vec3 c, vec2 p, vec2 st, float inside, float metres, float time) {
	float edge = inside + (st.r - 0.5) * mix(0.6, 5.0, smoothstep(0.2, 1.5, metres));
	if (edge < 0.0) {
		// A soft band of sand, wet at the water.
		float beach = smoothstep(-11.0 - 9.0 * noise(p * 0.02 + 9.0), -2.0, inside + (st.r - 0.5) * 5.0);
		c = mix(c, ramp3(sand[0], sand[1], sand[2], 0.55 + (st.r - 0.5) * 0.7), beach * 0.92);
		return mix(c, sand[0] * 0.80, 0.8 * smoothstep(-2.4, -0.2, edge));
	}
	// The surface moves slowly, its depth does not.
	vec2 q = p + WAY * time * 0.35 * wind;
	vec2 sheen = brushed(q, dFdx(p), dFdy(p), metres * 1.4);
	float deep = inside + (noise(p * 0.028 + 8.0) - 0.5) * 16.0 * smoothstep(0.0, 24.0, inside) + (sheen.r - 0.5) * 7.0 * smoothstep(0.0, 9.0, inside);
	vec3 o = mix(water[0], water[1], smoothstep(3.0, 21.0, deep));
	o = mix(o, water[2], smoothstep(16.0, 62.0, deep));
	o = mix(o, sand[1] * vec3(0.62, 0.92, 0.88), 0.6 * smoothstep(7.0, 0.0, deep));
	o *= 0.90 + 0.20 * sheen.r;
	if (wind <= 0.0) return o;
	float crest = smoothstep(0.80, 0.95, sheen.r) * smoothstep(0.45, 0.7, noise(vec2(p.x * 0.02 - time * 0.03, p.y * 0.02)));
	o = mix(o, ripple, 0.22 * crest * wind * smoothstep(8.0, 20.0, inside));
	return mix(o, ripple, 0.85 * surf(p, vec4(0.5, 0.5, st.r, 0.5), inside, metres, time) * wind);
}

// Rock cut into broad planes, as if with a palette knife. Each plane is a tall slab that is turned a little to one side.
vec3 slabs(vec2 s, float height, out float own) {
	s.x += (noise(vec2(s.x * 0.05, height * 0.045) + 21.0) - 0.5) * 13.0;
	float wide = 10.0, at_slab = s.x / wide + noise(vec2(floor(s.x / wide), 4.0)), i = floor(at_slab);
	// A slab ends at some height and another one stands behind it.
	float level = floor(height / 21.0 + hash(vec2(i, 11.0)) * 3.0 + (noise(s * 0.11 + 50.0) - 0.5) * 0.5);
	own = hash(vec2(i + 700.0, level + 300.0));
	float side = (own - 0.5) * 1.7, lean = hash(vec2(i + 40.0, level + 900.0)) - 0.5, f = fract(at_slab);
	return vec3(side, lean, min(f, 1.0 - f) * wide);
}

vec3 oil_rock(vec2 p, vec3 n, float metres, float wet, out vec3 dark) {
	// Strokes run down the face. Two sides are mixed where a face turns.
	vec2 part = pow(abs(n.xz) + 0.01, vec2(5.0));
	part /= part.x + part.y;
	vec2 sx = vec2(at.y * 1.1, p.y), sz = vec2(at.y * 1.1, p.x);
	vec2 st = brushed(sx, dFdx(sx), dFdy(sx), metres) * part.x + brushed(sz, dFdx(sz), dFdy(sz), metres) * part.y;
	float top = smoothstep(0.80, 0.93, n.y);
	st = mix(st, ground_strokes(p, n, metres), top);
	st = clamp((st - 0.5) * 1.2 + 0.5, 0.0, 1.0);
	bool east = part.x > part.y;
	float own;
	vec3 slab = slabs(vec2(east ? p.y : p.x, 0.0), at.y, own);
	float seen = (1.0 - top) * (1.0 - 0.55 * smoothstep(0.5, 1.8, metres));
	vec3 across = east ? vec3(0.0, 0.0, 1.0) : vec3(1.0, 0.0, 0.0);
	vec3 m = normalize(n + (across * slab.x + vec3(0.0, slab.y * 0.7, 0.0)) * 0.62 * seen);

	float tone = noise(p * 0.03 + 12.0) * 0.4 + own * 0.25 * seen + st.r * 0.5;
	vec3 c = mix(mix(cliff[0], cliff[1], tone), mix(slate[0], slate[1], tone), smoothstep(0.30, 0.62, wet + (noise(p * 0.012 + 40.0) - 0.5) * 0.5));
	float layer = noise(vec2(at.y * 0.13 + noise(p * 0.008 + 3.0) * 1.5, 7.0)) + (st.r - 0.5) * 0.15;
	c = mix(c, mix(mesa[1], ramp3(mesa[0], mesa[1], mesa[2], smoothstep(0.25, 0.75, layer)), 0.62) * (0.88 + 0.24 * tone), kinds.x);
	c = mix(c, mix(pillar[0], pillar[1], tone), kinds.y);
	c = mix(c, mix(basalt[0], basalt[1], tone), kinds.z);
	// Ash on the summits, and grass and dust on ledges.
	float ashen = at.y + (st.r - 0.5) * 26.0 - (1.0 - n.y) * 26.0 - gully.y * 16.0 - ash_from;
	c = mix(c, mix(ash[0], ash[1], st.r), smoothstep(-6.0, 8.0, ashen) * (1.0 - min(kinds.x + kinds.y + kinds.z, 1.0)));

	float t = dot(m, sun) + (st.r - 0.5) * 0.16;
	dark = mix(c * tone_shade * 0.92, tone_deep, 0.34) * (0.86 + 0.28 * smoothstep(-0.7, 0.1, t)) * (0.92 + 0.16 * st.g);
	// Light and shade meet in a crisp edge, and each side is a wash of its own.
	vec3 bright = mix(c * vec3(0.92, 0.84, 0.82), c * vec3(1.26, 1.13, 0.96) + vec3(0.06, 0.035, 0.0), smoothstep(0.15, 0.85, t));
	bright = mix(dark, bright, smoothstep(0.02, 0.13, t)) * (0.93 + 0.14 * st.g);
	// Shade in the gullies and in the cracks between slabs, and dust at the foot.
	float hollow = 0.55 * smoothstep(0.25, 0.95, gully.y + gully.w * 0.4 + (st.r - 0.5) * 0.3) + 0.5 * seen * smoothstep(1.1, 0.1, slab.z + metres) * step(0.35, own);
	bright = mix(bright, dark, min(hollow, 0.8));
	dark *= 1.0 - 0.2 * hollow;
	bright = mix(bright, earth[3] * 0.95, 0.35 * smoothstep(0.25, 0.6, foot + (st.r - 0.5) * 0.3) * smoothstep(0.0, 0.2, t));
	return max(bright, dark);
}
