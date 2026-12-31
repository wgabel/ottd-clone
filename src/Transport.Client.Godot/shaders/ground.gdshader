// The ground, flat or raised. The texture of dabs holds only the shapes of brush strokes: how far away the middle of the dab is, and its
// own random number. Color comes from noise at that middle, so each dab is one flat color and the picture never repeats.
// The maps of the world decide what the ground is made of. Rock is drawn exactly where the rules forbid building, except in the mountain workshop when it lets green climb.
shader_type spatial;
render_mode ambient_light_disabled, specular_disabled;
#include "brush.gdshaderinc"
#include "land.gdshaderinc"
#include "wind.gdshaderinc"
uniform sampler2D shown : repeat_disable, filter_linear;
// 0 shows the land, 1 a map in color and 2 one in gray.
uniform int show_map;
// Above 0 the land is a gray relief, and mountains of this height are the brightest.
uniform float relief;
// The plan view: land that can be built on, water and rock in one flat color each.
uniform bool planned = false;
uniform vec3 plan[3];
// The plain is drawn this far behind everything else, so that hollows show in front of it. The camera has no perspective, so it
// looks the same there. 0 in worlds without land below the plain.
global uniform float behind;
varying flat float moved;
// With perspective the plain is so many times as far away instead. Lens is how far away the middle of the picture is then, or 0.
global uniform float apart;
global uniform float lens;
varying flat float times;
uniform sampler2D dabs : repeat_enable, filter_linear_mipmap_anisotropic;
uniform float span;
uniform float reach;
varying vec3 at;
varying vec3 up;
// How bare the land is, with rock above 1, and whether somebody dug here.
varying vec2 bare;
// How deep the place lies below its surroundings.
varying float foot;
// How burnt it is.
varying float burnt;
varying float crater;
// Gullies in rock of two sizes, see Erosion.cs.
varying vec4 gully;
// How much of the rock belongs to tables, towers and volcanoes.
varying vec3 kinds;
// How far down a chasm the place lies.
varying float abyss;
varying vec3 shade;
varying vec3 lit;

// Colors of the map from dark to light, see Palette.cs. Petals never use the red and green of signals.
uniform vec3 grass[5];
uniform vec3 earth[4];
uniform vec3 stone[4];
uniform vec3 petals[3];
// Needles and leaves under trees.
uniform vec3 litter[2];
// Rock where it is dry and where it is wet, and ash on summits above some height.
uniform vec3 cliff[2];
uniform vec3 slate[2];
// Rock of other kinds of mountains, tables with a color for stripes.
uniform vec3 mesa[3];
uniform vec3 pillar[2];
uniform vec3 basalt[2];
uniform vec3 ash[2];
// Ink in the gullies of rock.
uniform vec3 crease;
// Lakes from the shore to the deep, their waves, and the mud of swamps.
uniform vec3 water[3];
uniform vec3 ripple;
uniform vec3 mud[3];
// Beaches and dunes.
uniform vec3 sand[3];
uniform float ash_from = 140.0;
// Width and strength of the ink and the contrast between light and shade, see RockPaint in Workshop.cs.
uniform vec3 rock_look = vec3(1.0);

// A soft wash with only a few flat strokes left crisp on top. V is the smooth tone and w that of the dab.
vec3 wash(vec3 a, vec3 b, vec3 c, vec3 d, float v, float w, float own) {
	float t = clamp(own > 0.8 ? w : v, 0.0, 1.0) * 3.0;
	return t < 1.0 ? mix(a, b, t) : t < 2.0 ? mix(b, c, t - 1.0) : mix(c, d, t - 2.0);
}

// Mud with murky puddles. Its edge is made of dabs, so it runs into the grass. Puddles stay small and brown, because blue means
// that nobody can build there.
vec3 swampy(vec3 c, float swamp, vec2 p, vec4 d, float v, float w, float metres) {
	float much = swamp + (d.b - 0.5) * 0.55 + (noise(p * 0.06 + 70.0) - 0.5) * 0.5;
	if (swamp <= 0.0 || much < 0.42) return c;
	vec3 m = mix(mud[1], mud[2], clamp(d.b > 0.75 ? w : v, 0.0, 1.0));
	// Moss on the higher spots.
	if (noise(p * 0.13 + 15.0) + (d.b - 0.5) * 0.35 > 0.62) m = mix(m, grass[1], 0.7);
	float pool = noise(p * vec2(0.17, 0.24) + 44.0) + (noise(p * 0.9) - 0.5) * 0.09, detail = 1.0 - smoothstep(0.25, 0.8, metres);
	if (pool > 0.70) m = mix(m, mud[0], detail);
	else if (pool > 0.665 && noise(p * 0.7 + 21.0) > 0.4) m = mix(m, mud[0] * 0.6, detail * 0.8);
	if (pool > 0.76 && noise(vec2(p.x * 0.35, p.y * 2.2)) > 0.68) m = mix(m, mud[2] * 1.25, detail);
	return m;
}

// How sandy a place is. Dry land has sand by itself and a shore needs less dryness, see Planting.Sand. Inside tells how many
// metres away the shore is, negative on land.
float sandy(vec2 spot, float inside) { return clamp(textureLod(dryness, on_sheet(spot), 0.0).r + 2.45 * clamp(1.0 + inside / 26.0, 0.0, 1.0), 0.0, 1.0); }

// Flat sand in large quiet shapes, with short straight strokes for the ripples that wind leaves. Its edge is made of dabs.
vec3 dunes(vec3 c, float much, vec2 p, vec4 d, float v, float w, float metres) {
	if (much <= 0.0) return c;
	much += (d.b - 0.5) * 0.45 + (noise(p * 0.09 + 25.0) - 0.5) * 0.45;
	if (much < 0.42) return much > 0.30 && d.b > 0.45 ? mix(c, sand[0], 0.45) : c;
	float tone = noise(p * vec2(0.022, 0.05) + 52.0) * 0.7 + (d.b > 0.7 ? w : v) * 0.3, detail = 1.0 - smoothstep(0.2, 0.7, metres);
	vec3 s = tone < 0.40 ? mix(sand[0], sand[1], 0.6) : tone < 0.58 ? sand[1] : sand[2];
	// Ripples lie in groups, with a dark stroke and a light one below it.
	float group = noise(p * 0.035 + 71.0), row = noise(vec2(p.x * 0.16, p.y * 1.15) + 14.0), lit_row = noise(vec2(p.x * 0.16, (p.y - 0.45) * 1.15) + 14.0);
	if (group > 0.42) {
		if (row > 0.70) s = mix(s, sand[0] * 0.92, 0.75 * detail);
		else if (lit_row > 0.70) s = mix(s, sand[2] * 1.05, 0.7 * detail);
	}
	// Pebbles.
	return mix(s, sand[0] * 0.72, detail * step(0.9, noise(p * 2.4 + 12.0)) * 0.6);
}

// The bed of a lake, painted on the plain: sand off a beach, dark earth elsewhere, with weeds and stones. It never moves.
vec3 lakebed(vec2 p, vec4 d, float metres, bool beach) {
	float tone = noise(p * vec2(0.10, 0.17) + 38.0) + (d.b - 0.5) * 0.3, detail = 1.0 - smoothstep(0.2, 0.7, metres);
	vec3 c = beach ? (tone < 0.45 ? sand[0] : sand[1]) : tone < 0.45 ? earth[0] : tone < 0.62 ? earth[1] : earth[2];
	if (noise(p * 0.12 + 81.0) > 0.66 && noise(vec2(p.x * 1.9 + p.y * 0.7, p.y * 0.45) + 29.0) > 0.58) c = mix(c, grass[0] * 0.6, 0.8 * detail);
	// Stones are lit on top and dark below.
	float stony = noise(p * 0.95 + 54.0), above = noise((p + vec2(0.0, 0.35)) * 0.95 + 54.0);
	if (stony > 0.80) c = mix(c, stone[2], detail);
	else if (above > 0.80) c = mix(c, tone_deep, 0.6 * detail);
	return c;
}

// Foam that rolls to the shore, from 0 to 1. A new line comes every 5 s, 4 m behind the last one. It appears 8 m from the shore,
// swells, and dies at the bank. Each line has its own gaps, and its timing changes along the shore.
float surf(vec2 p, vec4 d, float inside, float metres, float time) {
	if (inside > 8.5) return 0.0;
	float phase = inside / 4.0 + time / 5.0 + (noise(p * 0.035 + 11.0) - 0.5) * 1.6 + (noise(p * 0.45 + 66.0) - 0.5) * 0.16;
	float own = floor(phase), off = (phase - own - 0.5) * 4.0;
	float swell = smoothstep(8.0, 4.0, inside) * smoothstep(0.1, 1.8, inside) * smoothstep(0.38, 0.62, noise(p * 0.13 + own * 37.0));
	// The front is a stroke of the brush. Dry flecks trail behind it.
	float pen = max(0.42, metres * 0.9) * swell * (0.7 + 0.6 * noise(p * 1.3 + 7.0));
	if (abs(off) < pen) return 0.85;
	return off > 0.0 && off < 1.5 * swell && noise(p * vec2(1.6, 2.1) + own * 13.0) + (d.b - 0.5) * 0.2 > 0.68 ? 0.4 : 0.0;
}

// Clear water over a painted bed. It hides the bed in steps made of dabs, and beyond about 30 m only the dark paint of the deep is
// left. Outside is a strip of wet earth. Inside tells how many metres away the shore is, negative on land. The shore itself never
// moves, because it shows where nobody can build. Waves end there and fade out with the wind.
vec3 lake(vec3 c, vec2 p, vec4 d, float inside, float metres, float much, float time) {
	float torn = inside + ((d.b - 0.5) * 1.6 + (noise(p * 0.55) - 0.5) * 1.4) * (1.0 + smoothstep(0.3, 2.0, metres) * 3.0);
	bool beach = much > 0.5;
	if (torn < 0.0) {
		// Wet sand on a beach.
		if (torn > -3.2) c = mix(c, beach ? sand[0] * 0.82 : mix(earth[0], earth[1], step(0.5, d.b)), 0.8);
		else if (torn > -6.5 && d.b > 0.55) c = mix(c, beach ? sand[0] : earth[1], 0.45);
		return c;
	}
	// The border between two depths frays more where the water is deeper.
	float far = inside + ((d.b - 0.5) * 9.0 + (noise(p * 0.03 + 8.0) - 0.5) * 16.0) * smoothstep(-4.0, 24.0, inside);
	vec3 o = far < 9.0 ? water[0] : far < 34.0 ? water[1] : water[2];
	float seen = far < 4.0 ? 0.72 : far < 9.0 ? 0.58 : far < 16.0 ? 0.42 : far < 24.0 ? 0.26 : far < 32.0 ? 0.12 : 0.0;
	// Water swallows red first. So the bed looks blue even where it is shallow and is never taken for mud.
	if (seen > 0.0) o = mix(o, lakebed(p, d, metres, beach) * vec3(0.50, 0.84, 1.08), seen);
	o *= 0.96 + 0.08 * d.b;
	// A dark broken line below the bank.
	if (inside < max(0.28, metres * 0.8) * 2.6 + 0.6 && noise(p * 0.4 + 60.0) > 0.3) o = mix(o, water[2] * 0.6, 0.8);
	if (wind <= 0.0) return o;
	// Lighter and darker water drifts with the wind, and so do short strokes that come and go in groups.
	vec2 q = vec2(dot(p, WAY), dot(p, vec2(-WAY.y, WAY.x)));
	float open = smoothstep(9.0, 16.0, inside), tone = noise(vec2(q.x * 0.10 - time * 0.07, q.y * 0.035) + 23.0) + (d.b - 0.5) * 0.25;
	o *= 1.0 + wind * open * (tone > 0.62 ? 0.09 : tone < 0.38 ? -0.08 : 0.0);
	float crest = noise(vec2((q.x - time * 0.6 + noise(p * 0.09 + 5.0) * 3.0) * 2.1, q.y * 0.07) + 17.0);
	float group = noise(vec2(q.x * 0.035 - time * 0.03, q.y * 0.035 + time * 0.045) + 3.0);
	if (crest > 1.0 - 0.15 * open * smoothstep(0.45, 0.65, group)) o = mix(o, ripple, 0.5 * wind);
	return mix(o, ripple, surf(p, d, inside, metres, time) * wind);
}

// Spot is the place in the world. P and q are shifted, so that every world has its own strokes.
vec3 patched(vec2 spot, vec2 p, vec2 q, vec4 d, float metres, float calm, float lean, float high, float much) {
	vec4 here = textureLod(soil, on_sheet(spot), 0.0);
	float broad = noise(p * vec2(0.017, 0.022) + 5.0), fine = noise(p * vec2(0.09, 0.14) + 31.0);
	float w = noise(q * vec2(0.017, 0.022) + 5.0) * 0.6 + noise(q * vec2(0.09, 0.14) + 31.0) * 0.4 + (d.b - 0.5) * 0.3;
	float v = broad * 0.6 + fine * 0.4;
	// Wet land is darker.
	v = (v - 0.5) * 1.5 + 0.58 - here.r * 0.26 + (d.b - 0.5) * 0.12 + lean;
	w = (w - 0.5) * 1.6 + 0.58 - here.r * 0.26 + lean;
	// Blades of grass reach over the edge of a splat. They fade before they get too small to see.
	float detail = 1.0 - smoothstep(0.1, 0.3, metres);
	vec4 s = texture(splats, p / SPLATS);
	float depth;
	int around = land(s, spot, depth);
	depth -= (noise(vec2(p.x * 3.2 + p.y * 0.8, p.y * 0.9)) * 0.9 - 0.1) * detail;
	int kind = depth > 0.0 ? around : 0;
	vec3 c;
	if (kind == 0) {
		c = wash(grass[0], grass[1], grass[2], v > 0.85 ? grass[4] : grass[3], v, w, d.b);
		// Lush where it is wet, straw where it is dry and covered with needles and leaves under trees.
		c = mix(c, c * vec3(0.92, 0.98, 0.88), smoothstep(0.4, 0.8, here.r));
		c = mix(c, mix(c, grass[4], 0.45), smoothstep(0.35, 0.05, here.r));
		c = mix(c, mix(litter[0], litter[1], clamp(d.b > 0.7 ? w : v, 0.0, 1.0)), 0.65 * smoothstep(0.15, 0.9, here.g + (d.b - 0.5) * 0.4));
		// Dabs of dry grass and dust around a splat, fewer farther away.
		if (around > 0 && d.b * 2.6 > -depth) c = mix(c, around == 1 ? mix(grass[3], earth[2], 0.55) : mix(grass[3], stone[2], 0.5), 0.8);
		// Short dry strokes, close together in lush places.
		c *= 1.0 - 0.09 * detail * step(0.66, noise(vec2(p.x * 2.6 + p.y * 0.9, p.y * 0.8))) * step(0.45, fine);
		if (detail > 0.0) {
			// One flower in each small square at most, never across its border.
			vec2 cell = floor(p / 0.75), o = vec2(hash(cell + 1009.0), hash(cell + 2003.0));
			vec2 root = (cell + 0.28 + 0.44 * o) * 0.75, away = p - root, there = spot - away;
			float r = length(away), size = (0.08 + 0.11 * hash(cell + 3001.0)) * detail;
			if (r < size * 1.35 && hash(cell + 4001.0) < textureLod(flowers, on_sheet(there), 0.0).r * smoothstep(0.35, 0.65, noise(root * 0.4 + 90.0))) {
				vec3 petal = petals[hash(cell + 5003.0) > 0.9 ? 0 : bloom(there)];
				c = r < size * 0.3 && size > 0.15 ? petal * vec3(0.72, 0.56, 0.42) : r < size ? petal * (away.y > 0.0 ? 0.84 : 1.05) : c * 0.72;
			}
		}
	} else {
		if (kind == 1) {
			c = wash(earth[0], earth[1], earth[2], earth[3], v, w, d.b);
			// Pebbles.
			c = mix(c, earth[3] * 1.08, detail * step(0.86, noise(p * 2.2 + 50.0)) * 0.5);
		} else {
			float turn = s.a * TAU;
			vec2 g = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn))) * p / 3.6;
			g += (vec2(noise(p * 0.35), noise(p * 0.35 + 20.0)) - 0.5) * 0.22;
			vec2 slab = floor(g), side = abs(fract(g) - 0.5);
			float own = mix(0.5, hash(slab + 5.0), 0.25 + 0.75 * detail), crack = abs(noise(p * 0.27 + own * 40.0) - 0.5);
			c = wash(stone[0], stone[1], stone[2], stone[3], v * 0.6 + own * 0.45, w * 0.6 + own * 0.45, d.b);
			if (own < 0.16) c = wash(earth[0], earth[1], earth[2], earth[3], v, w, d.b);
			else if (detail > 0.0 && max(side.x, side.y) > 0.475) c = mix(c, noise(p * 0.8) > 0.5 ? grass[2] * 0.85 : stone[0] * 0.62, detail);
			else if (own < 0.6 && crack < 0.011) c = mix(c, stone[0] * 0.7, detail);
		}
		// A thin broken line of shade below the blades.
		if (depth < 0.22 && noise(p * 0.9 + 60.0) > 0.36) c = mix(c, c * tone_shade, detail);
	}
	if (kind < 2) c = dunes(c, much, p, d, v, w, metres);
	c = swampy(c, textureLod(shores, on_sheet(spot), 0.0).g, p, d, v, w, metres);
	// From high above, patches stay but their contrast goes.
	c = mix(c, mix(mix(grass[1], grass[2], 0.3), c, 0.62), calm);
	// Wide views lose the shadows between trees, so there the floor of a forest gets dark. It has the shape of the map of trees,
	// torn by dabs.
	vec3 floored = mix(c, mix(litter[0], tone_deep, 0.3), 0.85 * calm * smoothstep(0.25, 0.75, here.g + (d.b - 0.5) * 0.3));
	// Views above SceneryTiles.Widest have no trees. Forests are dark dabs there.
	float wood = smoothstep(0.3, 0.65, here.g + (d.b - 0.5) * 0.35 + (fine - 0.5) * 0.3);
	vec3 treeless = mix(c, mix(grass[0], litter[1], 0.25) * (0.72 + 0.4 * d.b), (d.b > 0.35 ? 0.62 : 0.3) * wood);
	return mix(floored, treeless, smoothstep(1600.0, 1700.0, high));
}

// Pen strokes down the shaded side of a hill, light ones towards the sun, and dust where rock begins.
vec3 sloped(vec3 c, vec2 p, vec3 n, float k, float own, float metres) {
	if (n.y < 0.985) {
		vec2 down = normalize(n.xz), t = vec2(dot(p, vec2(-down.y, down.x)), dot(p, down));
		float g = max(1.0, floor(metres * 2.2 + 0.5)), z = noise(vec2(t.x * 0.62 / g, t.y * 0.075 / g) + 9.0);
		if (k < 0.60 && z > 0.70 - (0.60 - k) * 0.45) c *= mix(tone_shade, vec3(1.0), 0.35);
		else if (k > 0.80 && z > 0.80 - (k - 0.80) * 0.6) c = mix(c, grass[4], 0.5);
	}
	float low = foot + (own - 0.5) * 0.22;
	if (low > 0.16) c = mix(c, earth[1], 0.55);
	if (low > 0.30) c = mix(c, earth[0] * 0.7, 0.45);
	return c;
}

// Bare earth around soot. The edges are made of dabs, so they fray like those of sand.
vec3 scorched(vec3 c, vec2 p, vec4 d, float tone, float metres) {
	float much = burnt + (d.b - 0.5) * 0.5 + (noise(p * 0.11 + 65.0) - 0.5) * 0.5, detail = 1.0 - smoothstep(0.2, 0.8, metres);
	if (much > 0.3) c = mix(earth[0], earth[1], step(0.5, tone + (d.b - 0.5) * 0.4));
	else if (much > 0.18 && d.b > 0.5) c = mix(c, earth[1], 0.55);
	if (much > 0.62) c = mix(c, tone_deep, 0.45);
	if (much > 0.9) c = mix(c, tone_deep, 0.35);
	// Stones that the impact threw out.
	return mix(c, earth[3], detail * step(0.9, noise(p * 1.7 + 27.0)) * step(0.25, much) * 0.7);
}

uniform int dents;
uint mixed(uint v) { v = (v ^ (v >> 16u)) * 0x7feb352du; v = (v ^ (v >> 15u)) * 0x846ca68bu; return v ^ (v >> 16u); }
float drawn(uint own, uint k) { return float(mixed(own + k) & 0xffffu) / 65536.0; }

// Small craters, painted flat. The same whole numbers as in Craters.cs say where they are, so that no tree stands in one. The wall
// towards the sun lies in the shade and the other one is lit. Old ones are only shade on grass.
vec3 dented(vec3 c, vec2 spot, vec2 p, vec4 d, float metres) {
	for (uint level = 0u; level < 3u; level++) {
		float square = float(14u << level);
		vec2 cell = floor(spot / square);
		uint own = mixed(mixed(mixed(uint(dents) + level) ^ uint(int(cell.x))) + uint(int(cell.y)));
		float radius = square * (0.15 + 0.17 * drawn(own, 1u)), room = square - 2.0 * radius, seen = 1.0 - smoothstep(0.12, 0.3, metres / radius);
		vec2 middle = cell * square + radius + room * vec2(drawn(own, 2u), drawn(own, 3u)), away = spot - middle;
		float far = length(away) / radius;
		if (far > 1.35 || seen <= 0.0 || drawn(own, 4u) >= textureLod(dryness, on_sheet(middle), 0.0).g) continue;
		// Bent and frayed, never a circle.
		far += (noise(p * 1.7 / radius + float(own & 63u)) - 0.5) * 0.38 + (noise(p * 5.0 / radius + float(own & 31u)) - 0.5) * 0.2 + (d.b - 0.5) * 0.14;
		if (far > 1.12) continue;
		float age = drawn(own, 5u), side = dot(away / max(length(away), 0.001), normalize(sun.xz)) + (d.b - 0.5) * 0.5;
		vec3 o = c;
		if (far > 0.88) { if (side < -0.1) o = mix(c, earth[2], 0.5 - 0.3 * age); else if (side > 0.45) o = mix(c, grass[4], 0.35); }
		else {
			// Fresh ones show earth.
			if (age < 0.3) o = far < 0.5 ? mix(earth[0], tone_deep, 0.35) : earth[1];
			else if (far < 0.45) o = mix(c, mix(grass[0], earth[0], 0.45), 0.6);
			if (far > 0.34 && side > 0.05) o = mix(o * tone_shade, tone_deep, 0.25);
			else if (far > 0.5 && side < -0.35) o = mix(o, age < 0.3 ? earth[3] : grass[4], 0.4);
		}
		c = mix(c, o, seen * (1.0 - 0.45 * age));
	}
	return c;
}

// The worn ground around actors, painted by hand in ActorGround.cs. A yard holds where an actor stands, how far it is turned and its
// kind. Its picture holds bare earth, dust, how close a road is and what is special: slag, paving or crops.
uniform sampler2DArray yard_maps : repeat_disable, filter_linear;
uniform vec4 yards[32];
uniform int yard_count = 0;
const float YARD = 112.0;
const int CITY = 0, COAL = 1, FARM = 2, SAWMILL = 3, QUARRY = 4, KILN = 5, IRON = 6, WORKS = 7;

// The ground of places from PlaceGround.cs, one layer for each. A freight yard trades with a place if it stands on its ground, so
// the paint ends where that ground does. It breaks up on the way there. The freight yard tool shows the exact border.
uniform sampler2DArray grounds : repeat_disable, filter_linear;
uniform vec3 places[16];
const float GROUND = 260.0, GROUND_CELL = 10.0, GROUND_USUAL = 200.0;

// Strips of fields, each with its own crop and furrows. Size is that of a field in metres.
// Last is how far out this field still lies.
vec3 strips(vec3 dark, vec3 light, vec2 p, vec2 q, vec2 size, float detail, out float last) {
	q += (vec2(noise(p * 0.05 + 9.0), noise(p * 0.05 + 47.0)) - 0.5) * 9.0;
	// Fields lie in groups that run in different directions.
	vec2 group = floor((q + (vec2(noise(p * 0.02 + 33.0), noise(p * 0.02 + 87.0)) - 0.5) * 70.0) / size.x / 1.6);
	float turn = (hash(group + 1500.0) - 0.5) * 2.6;
	q = mat2(vec2(cos(turn), sin(turn)), vec2(-sin(turn), cos(turn))) * q;
	float row = floor(q.y / size.y);
	vec2 g = vec2(q.x / size.x + hash(vec2(row, 77.0)), q.y / size.y), side = abs(fract(g) - 0.5) * size;
	float own = hash(floor(g) + 900.0);
	last = hash(floor(g) + group * 17.0 + 2300.0);
	vec3 c = own < 0.3 ? dark : own < 0.55 ? mix(dark, light, 0.45) : own < 0.8 ? light : mix(light, grass[2], 0.5);
	c = mix(c, c * tone_shade, 0.45 * detail * step(fract(q.y / 2.2 + noise(p * 0.2) * 0.3), 0.36));
	// Weeds between two fields.
	return side.x > size.x * 0.5 - 1.1 || side.y > size.y * 0.5 - 0.9 ? mix(grass[1], dark, 0.3) : c;
}

// Q is the place seen from the middle and turned with it. Inside is 1 in the middle and 0 at the border.
vec3 grounded(vec3 c, vec2 p, vec2 q, vec4 d, float inside, int kind, float v, float metres) {
	if (inside <= 0.0) return c;
	vec3 dark = places[kind * 2], light = places[kind * 2 + 1];
	float detail = 1.0 - smoothstep(0.25, 0.8, metres), wide = smoothstep(0.4, 1.5, metres), last = -1.0;
	float broad = noise(p * 0.045 + 81.0), fine = noise(p * 0.17 + 19.0), tone = clamp(broad * 0.5 + v * 0.3 + d.b * 0.2, 0.0, 1.0);
	vec3 g = mix(dark, light, smoothstep(0.3, 0.7, tone));
	// Streaks and drifts are a little uneven. They never bend, because bent ones look like hills.
	vec2 r = q + (vec2(noise(p * 0.03 + 5.0), noise(p * 0.03 + 95.0)) - 0.5) * 12.0;
	if (kind == COAL) {
		// Soot blown into drifts.
		float blown = noise(r * vec2(0.035, 0.12) + 13.0) + (d.b - 0.5) * 0.2;
		g = blown > 0.56 ? dark * 0.82 : blown < 0.36 ? light : mix(dark, light, 0.35);
	} else if (kind == IRON || kind == QUARRY) {
		// Mud that ran downwards in streaks, with puddles.
		float streak = noise(r * vec2(0.11, 0.05) + 27.0) + (d.b - 0.5) * 0.2, pool = noise(p * vec2(0.10, 0.15) + 64.0);
		g = streak > 0.55 ? light : streak < 0.4 ? dark : mix(dark, light, 0.5);
		if (pool > 0.72) g = mix(g, mix(dark, tone_deep, 0.35), 0.4 + 0.6 * detail);
	} else if (kind == WORKS) {
		if (noise(p * 0.11 + 35.0) > 0.66) g = mix(dark, tone_deep, 0.4);
		// Cinders.
		g = mix(g, dark * 0.6, detail * step(0.80, noise(p * 1.5 + 50.0)));
	} else if (kind == CITY) {
		// Trodden paths between gardens.
		float path = abs(noise(p * 0.028 + 3.0) - 0.5);
		if (noise(p * 0.075 + 58.0) > 0.68) g = mix(grass[1], dark, 0.25) * (0.94 + 0.12 * d.b);
		if (path < 0.022) g = light * 1.05;
	} else if (kind == FARM) g = strips(dark, light, p, q, vec2(58.0, 21.0), detail, last);
	else if (kind == SAWMILL) {
		// Sawdust blown into pale drifts.
		float blown = noise(r * vec2(0.05, 0.14) + 13.0) + (d.b - 0.5) * 0.2;
		g = blown > 0.60 ? light * 1.06 : blown < 0.40 ? dark : mix(dark, light, 0.6);
	} else if (kind == KILN) {
		// Broken bricks trodden into the ground, and ash.
		if (noise(p * 0.14 + 73.0) > 0.72) g = mix(dark, tone_deep, 0.45);
		g = mix(g, light * 1.08, detail * step(0.80, noise(p * 1.5 + 50.0)));
	}
	// Grass shows through everywhere. Towards the border the ground falls apart into blots and dabs, and fields end one by one.
	float torn = (d.b - 0.5) * 0.22 + (noise(p * 0.45 + 7.0) - 0.5) * 0.16, near = smoothstep(0.0, 0.40, inside), blot = (broad * 0.45 + fine * 0.55 - 0.5) * 1.5 + 0.5;
	float over = last < 0.0 ? mix(0.14, 1.0, near) - blot - torn : inside - 0.03 - 0.27 * last - torn * 0.35;
	float much = over > 0.12 ? 0.86 : over > 0.05 ? 0.70 : over > 0.0 ? 0.50 : over > -0.12 && d.b > 0.45 ? 0.32 : 0.30 * near;
	c = mix(c, g, mix(much, max(much, 0.84 * near), wide));
	return c;
}

// Slag that ran out over the land and cooled, 1 in the middle of a tongue. Slope is above 0 on the side of the sun.
vec3 slagged(vec3 c, vec2 p, vec4 d, float much, float slope, float hot, float metres) {
	float lump = noise(p * 0.42 + 5.0) * 0.6 + noise(p * 1.15 + 40.0) * 0.4 + (d.b - 0.5) * 0.12, detail = 1.0 - smoothstep(0.4, 1.4, metres);
	// Scorched earth around it.
	if (much < 0.5) return much > 0.24 ? mix(c, mix(earth[0], tone_deep, 0.45), much > 0.36 ? 0.75 : d.b > 0.45 ? 0.5 : 0.0) : c;
	vec3 crust = mix(earth[0], tone_deep, 0.62) * vec3(0.92, 0.80, 0.80);
	vec3 s = lump < 0.42 ? crust * 0.74 : lump < 0.60 ? crust : mix(crust, stone[1], 0.24);
	// The edge of a tongue is steep: light towards the sun and dark on the other side.
	if (much < 0.86) s = slope > 0.03 ? mix(s, stone[1], 0.42) : slope < -0.03 ? s * 0.62 : s;
	// Cracks. Close to the furnaces it is still hot below them.
	float crack = abs(noise(p * vec2(0.23, 0.17) + 71.0) - 0.5), glowing = hot * smoothstep(0.62, 1.0, much);
	if (crack < 0.030 * detail + 0.02 * glowing) s = glowing > 0.3 + 0.4 * noise(p * 0.2 + 13.0) ? mix(vec3(0.72, 0.36, 0.18), vec3(0.93, 0.62, 0.28), step(crack, 0.014)) : mix(s, tone_deep * 0.6, 0.7 * detail);
	return s;
}

vec3 worn(vec3 c, vec2 spot, vec2 p, vec4 d, float v, float metres) {
	for (int i = 0; i < yard_count; i++) {
		vec2 o = spot - yards[i].xy;
		if (max(abs(o.x), abs(o.y)) > GROUND) continue;
		float s = sin(yards[i].z), t = cos(yards[i].z), detail = 1.0 - smoothstep(0.25, 0.8, metres);
		int kind = int(yards[i].w + 0.5);
		vec2 q = vec2(o.x * t - o.y * s, o.x * s + o.y * t);
		vec2 cell = o / GROUND_CELL + GROUND / GROUND_CELL + 0.5;
		c = grounded(c, p, q, d, textureLod(grounds, vec3(cell / (2.0 * GROUND / GROUND_CELL + 1.0), float(i)), 0.0).r, kind, v, metres);
		if (dot(o, o) > YARD * YARD) return c;
		vec4 m = textureLod(yard_maps, vec3(q / (2.0 * YARD) + 0.5, float(kind)), 0.0);
		// Edges are torn by dabs, like those of every other ground.
		float torn = (d.b - 0.5) * 0.34 + (noise(p * 0.35 + 33.0) - 0.5) * 0.30 + (noise(p * 1.3 + 12.0) - 0.5) * 0.12;
		float trodden = m.r + torn, dust = m.g + torn;
		// Far from the coal mine soot lies in blots, or it would look like a shadow.
		if (kind == COAL) dust -= smoothstep(26.0, 60.0, length(q)) * 1.5 * abs(noise(p * 0.16 + 3.0) - 0.42);
		if (m.r > 0.05 && trodden > 0.5) {
			c = wash(earth[1], mix(earth[1], earth[2], 0.6), earth[2], earth[3], v + (d.b - 0.5) * 0.15, v, d.b);
			// Tufts that nobody has trodden down, and pebbles.
			if (trodden < 0.72 && noise(p * 0.5 + 91.0) > 0.60) c = mix(c, grass[1], 0.75);
			c = mix(c, earth[0], detail * 0.55 * step(0.84, noise(p * 1.9 + 50.0)));
		} else if (m.r > 0.05 && trodden > 0.36 && d.b > 0.45) c = mix(c, earth[2], 0.5);
		if (m.a > 0.1 && kind == WORKS) {
			vec2 e = normalize(sun.xz) * 2.0;
			float slope = m.a - textureLod(yard_maps, vec3((q + vec2(e.x * t - e.y * s, e.x * s + e.y * t)) / (2.0 * YARD) + 0.5, float(kind)), 0.0).a;
			c = slagged(c, p, d, m.a + torn * 0.55, slope, smoothstep(88.0, 26.0, length(q)), metres);
		} else if (m.a > 0.4) {
			if (kind == CITY) {
				vec2 g = q / 3.4 + (vec2(noise(p * 0.35), noise(p * 0.35 + 20.0)) - 0.5) * 0.2, side = abs(fract(g) - 0.5);
				float own = hash(floor(g) + 400.0);
				if (m.a + torn * 0.8 > 0.5 && own > 0.14) c = max(side.x, side.y) > 0.465 && detail > 0.0 ? mix(c, stone[0] * 0.7, detail) : wash(stone[0], stone[1], stone[2], stone[3], v * 0.5 + own * 0.5, v, d.b);
			} else if (m.a > 0.75) c = mix(earth[0], earth[1], step(0.5, fract(q.y / 2.0 + noise(p * 0.3) * 0.3)));
			else if (m.a + torn * 0.4 > 0.5) {
				// A fallow field: old furrows with straw and weeds between them.
				float row = fract(q.y / 2.6 + noise(p * 0.22) * 0.35), weeds = noise(p * 0.16 + 23.0) + (d.b - 0.5) * 0.3;
				vec3 fallow = weeds > 0.60 ? mix(c, grass[1], 0.4) : weeds > 0.44 ? mix(grass[3], earth[2], 0.45) : earth[2];
				c = mix(fallow, row < 0.38 ? mix(fallow * tone_shade, earth[0], 0.5) : fallow * 1.04, 0.35 + 0.65 * detail);
			}
		}
		if (m.g > 0.05 && dust > 0.42) {
			vec3 dirt = kind == IRON || kind == KILN ? mix(earth[1], vec3(0.50, 0.25, 0.19), 0.7) : mix(earth[0], tone_deep, 0.45);
			c = mix(c, dirt, dust > 0.62 ? 0.86 : d.b > 0.4 ? 0.55 : 0.25);
			if (dust > 0.62) c *= 1.0 - 0.18 * detail * step(0.66, noise(p * vec2(0.9, 1.4) + 17.0));
		}
		// A pale road with two dark ruts. The picture falls by one over 8 m to both sides of its middle.
		float away = (1.0 - m.b) * 8.0 + torn * 1.3;
		if (m.b > 0.05 && away < 2.6) {
			c = mix(mix(earth[2], earth[3], 0.35 + 0.65 * step(0.4, v + (d.b - 0.5) * 0.3)), kind == WORKS ? tone_deep : earth[3], kind == WORKS ? 0.22 : 0.3);
			if (abs((1.0 - m.b) * 8.0 - 1.15) < 0.34 && noise(p * 0.45 + 8.0) > 0.34) c = mix(c, earth[1] * 0.9, 0.7 * detail);
		} else if (m.b > 0.05 && away < 3.0 && noise(p * 0.8 + 61.0) > 0.42) c = mix(c, earth[0], 0.55 * detail);
		return c;
	}
	return c;
}

// Old roads around the view, see OldRoads.cs. Red falls by one over 8 m to both sides of the middle, green is the condition.
// Blue goes from 0 to 1 over 4 m to both sides and tells the distance exactly near the middle, where red has a blunt peak. Alpha
// is above a half on each dash of the line.
uniform sampler2D roads : repeat_disable, filter_linear;
uniform vec3 asphalt[3];
uniform vec3 marking;
const float ROAD = 3.0;

// Angular pieces that fill the plane. Gives the way to the middle of the piece here in xy and to that of its closest neighbour in
// zw, both from p, and how far away the crack between them is.
vec4 pieces(vec2 p, out float crack) {
	vec2 cell = floor(p), own = vec2(0.0), next = vec2(0.0);
	float nearest = 9.0;
	for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) {
		vec2 o = cell + vec2(float(i), float(j)), way = o + 0.12 + 0.76 * vec2(hash(o + 6007.0), hash(o + 7001.0)) - p;
		if (dot(way, way) < nearest) { nearest = dot(way, way); own = way; }
	}
	crack = 9.0;
	vec2 middle = floor(p + own);
	for (int j = -2; j <= 2; j++) for (int i = -2; i <= 2; i++) {
		if (i == 0 && j == 0) continue;
		vec2 o = middle + vec2(float(i), float(j)), way = o + 0.12 + 0.76 * vec2(hash(o + 6007.0), hash(o + 7001.0)) - p;
		float off = dot(0.5 * (own + way), normalize(way - own));
		if (off < crack) { crack = off; next = way; }
	}
	return vec4(own, next);
}

// Whether a plate of the surface with its middle at this place is left. Those at the edge break off first.
bool plate(vec2 spot, vec2 cell) {
	vec2 r = textureLod(roads, on_sheet(spot), 0.0).rg;
	float away = (1.0 - r.x) * 8.0, hole = noise((spot + shift) * 0.11 + 57.0) * 0.75 + hash(cell + 8009.0) * 0.25;
	return away < ROAD + 0.6 && hole + 0.28 * smoothstep(1.2, ROAD, away) * (1.25 - r.y) < 0.30 + 0.62 * r.y;
}

// Loose stones, lit on top and dark below, on the ground c.
vec3 stones(vec3 c, vec2 p, float much) {
	float gap;
	vec4 way = pieces(p * 1.5, gap);
	vec2 cell = floor(p * 1.5 + way.xy);
	float own = hash(cell + 9001.0), size = 0.06 + 0.16 * hash(cell + 9103.0);
	if (own > much) return c;
	if (gap > size) return way.y < -0.10 ? mix(stone[1], stone[2], 0.5) : own < much * 0.4 ? stone[3] * 1.06 : mix(stone[2], stone[3], 0.6);
	return gap > size - 0.09 || way.y > 0.12 ? mix(c * tone_shade, tone_deep, 0.35) : c;
}

// How much the city has trodden down the ground, see Town.cs. Green is the part with the dirt of factories.
uniform sampler2D town : repeat_disable, filter_linear;

vec3 trodden(vec3 c, vec2 spot, vec2 p) {
	vec2 much = textureLod(town, on_sheet(spot), 0.0).rg;
	if (much.r <= 0.02) return c;
	float broad = noise(p * 0.07 + 171.0), fine = noise(p * 0.6 + 181.0);
	vec3 yard = mix(mix(earth[2], stone[2], 0.55), mix(earth[3], stone[3], 0.5), broad), dirt = mix(earth[1], stone[1], 0.35 + 0.3 * broad);
	float cover = smoothstep(0.25, 0.75, much.r + (broad - 0.5) * 0.35 + (fine - 0.5) * 0.25);
	return mix(c, mix(yard, dirt, smoothstep(0.3, 0.8, much.g)) * (0.93 + 0.14 * fine), cover * 0.88);
}

// What is left of a road: broken plates of asphalt with a worn line, dust that drifted over them, and shoulders of dust and rubble.
// Everything is paint. The worse the condition, the fewer plates and the more the land shows through, until nothing is left. Wide
// views keep a faint line, so that track stands out.
vec3 old_road(vec3 c, vec2 spot, vec2 p, vec4 d, float v, float metres) {
	vec4 r = textureLod(roads, on_sheet(spot), 0.0);
	if (r.x < 0.3 || r.y <= 0.0) return c;
	float away = (1.0 - r.x) * 8.0, left = r.y, detail = 1.0 - smoothstep(0.25, 0.7, metres), wide = smoothstep(0.4, 1.5, metres);
	away = mix(abs(r.z * 2.0 - 1.0) * 4.0, away, smoothstep(1.4, 2.4, away));
	float broad = noise(p * 0.10 + 14.0), fine = noise(p * 0.55 + 14.0), seen = smoothstep(0.0, 0.15, left) * mix(1.0, 0.5, wide);
	vec3 dust = mix(earth[3], stone[3], 0.45), dirt = mix(earth[2], stone[2], 0.3);

	// The shoulder. It is wide in some places and gone in others, and falls apart into dabs.
	float shoulder = 3.1 + 2.0 * broad * (0.45 + 0.55 * left) - away + (fine - 0.5) * 1.5 + (d.b - 0.5) * 0.7;
	vec3 o = c;
	if (shoulder > 0.0) o = mix(c, v + (fine - 0.5) * 0.5 + (d.b - 0.5) * 0.3 > 0.52 ? dust : dirt, shoulder > 0.45 ? 0.45 + 0.45 * left : 0.4);
	else if (shoulder > -0.5 && d.b > 0.5) o = mix(c, dirt, 0.4 * detail);
	// Weeds took over the middle of what nobody drives on any more.
	if (shoulder > 0.0 && noise(p * 0.32 + 77.0) + (d.b - 0.5) * 0.25 > 0.52 + 0.4 * left) o = mix(o, c, 0.8);

	// How much dust covers the surface, above 0 where it does. It gathers at the edges.
	float blown = noise(p * vec2(0.09, 0.12) + 101.0) * 0.8 + fine * 0.2 + (d.b - 0.5) * 0.10 + 0.16 * smoothstep(1.0, ROAD, away) - 0.55 - 0.07 * left;
	float rubble = noise(p * 0.21 + 131.0) + 0.24 * smoothstep(1.4, ROAD, away) - 0.14 - 0.06 * left;
	// Stones and cracks get too small to see before plates do.
	float close = 1.0 - smoothstep(0.14, 0.32, metres);
	vec3 even = mix(asphalt[0], asphalt[1], 0.75);
	if (detail > 0.0) {
		// Bent a little, so that no crack is a ruled line.
		const float size = 1.9;
		vec2 q = (p + (vec2(noise(p * 0.9 + 3.0), noise(p * 0.9 + 43.0)) - 0.5) * 0.7) / size;
		float crack;
		vec4 way = pieces(q, crack);
		crack *= size;
		vec2 cell = floor(q + way.xy);
		bool here = away + (fine - 0.5) * 0.35 < ROAD && plate(spot + way.xy * size, cell);
		vec3 s = o;
		if (here) {
			bool open = !plate(spot + way.zw * size, floor(q + way.zw));
			float own = hash(cell + 8101.0), tone = noise(p * 0.07 + 23.0) * 0.6 + v * 0.4 + (own - 0.5) * 0.22 + (d.b - 0.5) * 0.10;
			s = tone < 0.42 ? asphalt[0] : tone < 0.62 ? asphalt[1] : mix(asphalt[1], asphalt[2], 0.6);
			// Grit.
			s *= 1.0 - 0.10 * step(0.74, noise(p * 3.1 + 9.0));
			// The line in the middle, chipped.
			if (away < 0.24 && r.a > 0.45 && noise(p * 2.1 + 19.0) * 0.6 + noise(p * 0.3 + 29.0) * 0.4 < 0.36 + 0.22 * left) s = mix(s, marking, d.b > 0.5 ? 0.85 : 0.65);
			// Cracks swell and end. Those of bad roads are wide and have grass in them.
			float pen = (0.03 + 0.10 * noise(p * 0.8 + 33.0)) * smoothstep(0.30, 0.62, noise(p * 0.16 + 88.0) + 0.45 * (1.0 - left)) * close;
			if (open && crack < 0.13) s = dot(way.zw - way.xy, sun.xz) > 0.0 ? asphalt[2] * 1.08 : asphalt[0] * 0.55;
			else if (crack < max(pen, 0.6 * metres * step(0.05, pen))) s = mix(s, noise(p * 0.5 + 5.0) > 0.35 + 0.5 * left ? grass[1] : asphalt[0] * 0.62, close);
		} else if (away < ROAD && plate(spot + way.zw * size, floor(q + way.zw)) && crack < 0.16 && dot(way.zw - way.xy, sun.xz) > 0.0) s = mix(o * tone_shade, tone_deep, 0.2);
		// Dust lies in drifts with a torn, spotted edge.
		if (here && blown > 0.0) s = mix(s, blown > 0.10 && v > 0.45 ? dust * 1.04 : dust, 0.94);
		else if (here && blown > -0.09 && close > 0.5 && noise(p * 2.3 + 61.0) > 0.70 + blown * -1.5) s = mix(s, dust, 0.75);
		if (shoulder > 0.2 && rubble > 0.60 && close > 0.0) s = mix(s, stones(s, p, clamp((rubble - 0.60) * 5.0, 0.0, 0.8)), close);
		even = mix(even, s, detail);
	}
	// From far away only the surface and the dust are left.
	if (detail < 1.0) {
		vec3 far = away < ROAD ? mix(o, mix(even, dust, 0.45 * smoothstep(-0.04, 0.06, blown)), smoothstep(0.0, 0.5, left)) : o;
		even = detail > 0.0 ? mix(away < ROAD ? far : o, even, detail) : far;
	}
	return mix(c, even, seen);
}

// Strength of the ink on models, see ink.gdshader. Lines in gullies follow it.
global uniform vec2 ink;

// Ink in the bottom of a gully, 1 where it is drawn. G is the gully, wide the width of the pen in metres. Lines swell and
// thin out on the way down and end where the gully gets shallow.
float gullied(vec2 g, float wide, float metres, float swell) {
	float off = abs(g.x) / max(length(vec2(dFdx(g.x), dFdy(g.x))), 1e-5), deep = smoothstep(0.25, 0.85, g.y);
	float pen = max(wide / metres, 0.9) * deep * swell;
	return deep > 0.0 ? clamp(pen * 0.5 - off + 0.5, 0.0, 1.0) * smoothstep(0.0, 0.5, pen) : 0.0;
}

// Strokes run down each face. The result is the paint in the sun, and in the shade in the last argument but one.
vec3 rocky(vec2 p, vec3 n, vec4 d, float calm, float metres, float wet, out vec3 dark, out float b) {
	// Seen from the side that a face turns to. Never from its exact direction, or the pattern would jump where it bends.
	vec2 s = n.y > 0.86 ? p * vec2(0.5, 0.8) : abs(n.x) > abs(n.z) ? vec2(p.y, at.y * 1.15) : vec2(p.x, at.y * 1.15);
	float own = noise(p * 0.03 + 12.0), line = 0.0;
	{
		float swell = 0.3 + 1.3 * noise(p * 0.07 + 80.0);
		line = max(gullied(gully.xy, 1.5 * rock_look.x, metres, swell), gullied(gully.zw, 0.75 * rock_look.x, metres, swell) * (1.0 - smoothstep(0.7, 1.4, metres))) * ink.y * rock_look.y;
	}
	float big = 1.0 + calm * 1.2;
	b = noise(s * vec2(0.42, 0.09) / big) * 0.6 + noise(s * vec2(1.1, 0.22) / big + 7.0) * 0.4;
	float tone = own * 0.55 + noise(s * 0.07) * 0.5;
	float dry = 1.0 - wet + (noise(p * 0.012 + 40.0) - 0.5) * 0.5 + (d.b - 0.5) * 0.16;
	vec3 c = dry > 0.55 ? mix(cliff[0], cliff[1], tone) : mix(slate[0], slate[1], tone);
	// Where two kinds meet, their colors lie beside each other in dabs.
	float pick = clamp(noise(p * 0.05 + 17.0) * 0.6 + d.b * 0.4, 0.0, 0.999);
	bool usual = false;
	if (pick < kinds.x) {
		// Level layers, a little uneven.
		float layer = noise(vec2(at.y * 0.13 + noise(p * 0.008 + 3.0) * 1.5, 7.0));
		c = layer > 0.60 ? mesa[2] : layer < 0.38 ? mesa[0] : mix(mesa[0], mesa[1], 0.5 + 0.5 * tone);
	} else if (pick < kinds.x + kinds.y) c = mix(pillar[0], pillar[1], tone);
	else if (pick < kinds.x + kinds.y + kinds.z) c = mix(basalt[0], basalt[1], tone);
	else usual = true;
	c *= 1.0 - 0.17 * step(0.64, b);
	// Ash gathers where it is not too steep, with an edge torn by dabs.
	if (usual && at.y + (d.b - 0.5) * 22.0 + (noise(p * 0.045) - 0.5) * 26.0 - (1.0 - n.y) * 26.0 - gully.y * 16.0 - gully.w * 7.0 > ash_from) c = b > 0.45 ? ash[1] : ash[0];
	float t = dot(n, sun) + (b - 0.5) * 0.42;
	dark = mix(c * tone_shade * 0.9, tone_deep, 0.42) * (t < -0.30 ? 0.68 : t < -0.02 ? 0.86 : 1.0);
	vec3 bright = t > 0.36 ? c * vec3(1.20, 1.08, 0.97) + vec3(0.04, 0.015, 0.0) : t > 0.06 ? c * vec3(0.86, 0.77, 0.82) : dark;
	if (t > 0.62 && noise(s * vec2(0.9, 0.16) + 61.0) > 0.74) bright = mix(bright, ash[1], 0.4);
	if (foot + (b - 0.5) * 0.3 > 0.45) { bright *= mix(tone_shade, vec3(1.0), 0.6); dark *= 0.84; }
	// Earth collects in the gullies and the ridges between them are bleached.
	bright *= 1.0 - 0.16 * smoothstep(0.1, 0.9, gully.y + (b - 0.5) * 0.5);
	bright = mix(bright, crease, line * 0.88);
	dark = mix(dark, crease * 0.8, line * 0.7);
	dark = max(mix(bright, dark, rock_look.z), vec3(0.0));
	return bright;
}

uniform bool contours = true;
// How bright the neutral gray is, how much of the land a line covers, and half of the width of bold and thin lines in pixels on a
// screen 1080 pixels high. Ink.cs holds the versions to choose from.
uniform vec4 contour_look = vec4(0.28, 0.75, 1.15, 0.8);

// Lines of equal height, from 0 to 1. A thin one every 2 m and a bold one every 10 m, always equally wide on the screen. They
// show numbers, so nothing here is brushed. Land in a triangle is flat, so the distance to a line is exact.
float contoured(float metres, float screen) {
	vec2 climb = vec2(dFdx(at.y), dFdy(at.y));
	float rise = length(climb);
	if (rise < 0.0005 * metres) return 0.0;
	float step_of = round(at.y / 2.0), height = step_of * 2.0;
	bool bold = mod(abs(step_of) + 0.5, 5.0) < 1.0;
	if (step_of == 0.0) {
		// The plain has no line. A hollow has one just below its edge, where it does not follow the corners of triangles.
		if (at.y >= 0.0) return 0.0;
		height = -0.1;
	}
	float sharp = max(1.0, screen / 1080.0), seen = bold ? 1.0 - smoothstep(3.0, 5.0, metres)
		: (1.0 - smoothstep(0.9, 1.4, metres)) * smoothstep(2.5, 4.0, 2.0 / rise / sharp);
	if (at.y < 0.0) {
		// Dashes count along the axis that the line follows most closely, so they run on from one triangle to the next.
		vec3 face = cross(dFdy(at), dFdx(at));
		float along = abs(face.x) > abs(face.z) ? at.z : at.x, dash = exp2(ceil(log2(metres * sharp * 10.0)));
		if (fract(along / dash) > 0.62) return 0.0;
	}
	return clamp((bold ? contour_look.z : contour_look.w) * sharp - abs(at.y - height) / rise + 0.5, 0.0, 1.0) * seen;
}

// Lines between regions, see RegionLines.cs. The frame holds the corner of the tiles and their pitch, and a pitch of 0 means no
// regions. A tile holds the numbers of up to four cells close to it, or -1. A cell holds its middle, and whether it lies outside
// the region of the places.
uniform bool regions = true;
uniform vec3 region_frame = vec3(0.0);
uniform sampler2D region_tiles : repeat_disable, filter_nearest;
uniform sampler2D region_cells : repeat_disable, filter_nearest;
const vec3 REGION_LINE = vec3(0.965, 0.925, 0.815);
// Half of the width in pixels on a screen 1080 pixels high, and how much of the land the line covers.
const float REGION_HALF = 2.6, REGION_COVER = 0.38;

// Pixels on the screen from here to the closest line. The line lies on the land and is equally wide everywhere, like a contour line.
float bordered() {
	vec2 spot = at.xz, right = dFdx(spot), down = dFdy(spot);
	const float far = 1000.0;
	if (region_frame.z <= 0.0) return far;
	ivec2 tile = ivec2(floor((spot - region_frame.xy) / region_frame.z));
	if (any(lessThan(tile, ivec2(0))) || any(greaterThanEqual(tile, textureSize(region_tiles, 0)))) return far;
	vec4 close = texelFetch(region_tiles, tile, 0);
	if (close.y < 0.0) return far;
	vec4 cells[4];
	int count = 0, own = 0;
	float least = 0.0;
	for (int i = 0; i < 4; i++) {
		if (close[i] < 0.0) break;
		cells[i] = texelFetch(region_cells, ivec2(int(close[i] + 0.5), 0), 0);
		float away = distance(cells[i].xy, spot);
		if (i == 0 || away < least) {
			least = away;
			own = i;
		}
		count++;
	}
	float pixels = far;
	for (int i = 0; i < count; i++) {
		if (i == own || cells[i].z * cells[own].z > 0.5) continue;
		vec2 way = normalize(cells[i].xy - cells[own].xy);
		float away = dot((cells[i].xy + cells[own].xy) * 0.5 - spot, way);
		pixels = min(pixels, away / max(length(vec2(dot(right, way), dot(down, way))), 0.00001));
	}
	return pixels;
}

// Lines around the fields of a city, see FieldLines.cs. They hide in close views. Tiles and cells are as for regions, but a cell
// holds what becomes of it: 0 for land that the city leaves alone, 1 for its own, 2 for what it takes before its next checkpoint,
// 3 for the district that grows now and 4 for a park.
uniform vec3 field_frame = vec3(0.0);
uniform sampler2D field_tiles : repeat_disable, filter_nearest;
uniform sampler2D field_cells : repeat_disable, filter_nearest;
const vec3 FIELD_GROWING = vec3(0.98, 0.82, 0.36), FIELD_PARK = vec3(0.56, 0.74, 0.46);
// Half of the width in pixels on a screen 1080 pixels high, how much of the land lines cover, and how much a tint covers.
const float FIELD_HALF = 0.8, FIELD_COVER = 0.34, FIELD_BOLD = 1.7, FIELD_STRONG = 0.75, FIELD_TINT = 0.16;

// The color of a line or tint here and how much of the land it covers.
vec4 fielded(float metres, float screen) {
	vec2 spot = at.xz, right = dFdx(spot), down = dFdy(spot);
	float sharp = max(1.0, screen / 1080.0), seen = smoothstep(0.35, 0.8, metres * sharp);
	if (field_frame.z <= 0.0 || seen <= 0.0) return vec4(0.0);
	ivec2 tile = ivec2(floor((spot - field_frame.xy) / field_frame.z));
	if (any(lessThan(tile, ivec2(0))) || any(greaterThanEqual(tile, textureSize(field_tiles, 0)))) return vec4(0.0);
	vec4 close = texelFetch(field_tiles, tile, 0);
	vec4 cells[4];
	int count = 0, own = 0;
	float least = 0.0;
	for (int i = 0; i < 4; i++) {
		if (close[i] < 0.0) break;
		cells[i] = texelFetch(field_cells, ivec2(int(close[i] + 0.5), 0), 0);
		float away = distance(cells[i].xy, spot);
		if (i == 0 || away < least) {
			least = away;
			own = i;
		}
		count++;
	}
	if (count == 0) return vec4(0.0);
	int use = int(cells[own].z + 0.5);
	vec4 found = use == 3 ? vec4(FIELD_GROWING, FIELD_TINT) : use == 4 ? vec4(FIELD_PARK, FIELD_TINT) : vec4(0.0);
	for (int i = 0; i < count; i++) {
		if (i == own) continue;
		int other = int(cells[i].z + 0.5);
		if (use == 0 && other == 0) continue;
		// The stronger of both fields decides how their line looks.
		bool bold = use == 3 || other == 3, park = !bold && (use == 4 || other == 4);
		vec2 way = normalize(cells[i].xy - cells[own].xy);
		float pixels = dot((cells[i].xy + cells[own].xy) * 0.5 - spot, way) / max(length(vec2(dot(right, way), dot(down, way))), 0.00001);
		float line = clamp((bold ? FIELD_BOLD : FIELD_HALF) * sharp - pixels + 0.5, 0.0, 1.0) * (bold ? FIELD_STRONG : FIELD_COVER);
		if (line > found.a) found = vec4(bold ? FIELD_GROWING : park ? FIELD_PARK : REGION_LINE, line);
	}
	return vec4(found.rgb, found.a * seen);
}

// The grid that new track can snap to, while the player lays track. Metres between its lines, and 0 hides it. Every tenth line is
// stronger. Lines lie on the land and are equally wide everywhere on the screen, like contour lines.
uniform float grid_step = 0.0;
const vec3 GRID_LINE = vec3(0.93, 0.95, 0.94);
// Half of the width in pixels on a screen 1080 pixels high and how much of the land a line covers, first for thin lines.
const vec2 GRID_HALF = vec2(0.6, 0.9), GRID_COVER = vec2(0.2, 0.4);

// How much of the land the grid covers here.
float gridded(float metres, float screen) {
	vec2 spot = at.xz, right = dFdx(spot), down = dFdy(spot);
	vec2 pixel = max(vec2(length(vec2(right.x, down.x)), length(vec2(right.y, down.y))), vec2(0.00001));
	float sharp = max(1.0, screen / 1080.0), wide = grid_step * 10.0;
	vec2 thin = abs(spot - round(spot / grid_step) * grid_step) / pixel, bold = abs(spot - round(spot / wide) * wide) / pixel;
	vec2 line = clamp(GRID_HALF * sharp - vec2(min(thin.x, thin.y), min(bold.x, bold.y)) + 0.5, 0.0, 1.0) * GRID_COVER;
	// Lines fade before they run into each other.
	line.x *= 1.0 - smoothstep(0.07, 0.13, metres * sharp / grid_step);
	line.y *= 1.0 - smoothstep(0.07, 0.13, metres * sharp / wide);
	return max(line.x, line.y);
}

#include "terrain.gdshaderinc"

void vertex() {
	at = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	up = NORMAL;
	bare = UV;
	// Only the plain is marked with -1.
	foot = max(UV2.x, 0.0);
	bool deep = PROJECTION_MATRIX[3][3] == 0.0;
	moved = UV2.x < 0.0 && !deep && lens == 0.0 ? behind : 0.0;
	times = UV2.x < 0.0 && deep ? apart : 1.0;
	VERTEX -= INV_VIEW_MATRIX[2].xyz * moved;
	VERTEX += (at - INV_VIEW_MATRIX[3].xyz) * (times - 1.0);
	// Mountains have 0. Craters have 1 and more, and 2 is burnt.
	burnt = max(UV2.y - 1.0, 0.0);
	crater = UV2.y;
	gully = CUSTOM0;
	kinds = CUSTOM1.xyz;
	abyss = CUSTOM1.w;
}

void fragment() {
	// Calm from high above, where only the network matters.
	bool deep = PROJECTION_MATRIX[3][3] == 0.0;
	vec3 real = VERTEX / times + vec3(0.0, 0.0, moved);
	float metres = 2.0 / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y) * (deep ? -real.z : 1.0), high = 2.0 / abs(PROJECTION_MATRIX[1][1]) * (deep ? lens : 1.0), calm = smoothstep(0.12, 0.7, metres);
	vec2 p = at.xz + shift;
	vec4 d = texture(dabs, p / span);
	// Textures have no dabs. Fine noise tears the edges of everything that is painted on them.
	bool tiled = textured;
	if (tiled) d = vec4(0.5, 0.5, 0.5 + ((noise(p * 0.9 + 211.0) - 0.5) * 0.9 + (noise(p * 2.6 + 231.0) - 0.5) * 0.7) * (1.0 - smoothstep(0.4, 1.6, metres)), 0.5);
	float plain = noise(p * vec2(0.017, 0.022) + 5.0) * 0.6 + noise(p * vec2(0.05, 0.065) + 31.0) * 0.4;
	// Faces of rock and of earthworks are flat. Grass is round.
	vec3 face = normalize(cross(dFdy(at), dFdx(at)));
	if (face.y < 0.0) face = -face;
	// A steep wall is earth down to its foot.
	bool dug = bare.y > (face.y < 0.8 ? 0.02 : 0.5), rock = bare.x + (d.b - 0.5) * 0.10 + (noise(at.xz * 0.55) - 0.5) * 0.10 > 1.0 && !dug;
	vec3 n = dug ? face : normalize(up);
	float k = dot(n, sun), lean = at.y != 0.0 ? (k - sun.y) * 3.6 + min(at.y, 60.0) * 0.003 : 0.0;
	// How many metres away the nearest shore is, see Water.Inside. Far from any lake every sample is the same.
	float level = textureLod(shores, on_sheet(at.xz), 0.0).r, inside = -1000.0;
	if (level > -0.24) {
		vec2 s = on_sheet(at.xz), e = vec2(8.0 / extent, 0.0);
		inside = level / max(length(vec2(textureLod(shores, s + e.xy, 0.0).r - textureLod(shores, s - e.xy, 0.0).r, textureLod(shores, s + e.yx, 0.0).r - textureLod(shores, s - e.yx, 0.0).r)) / 16.0, 0.0002);
	}
	float much = sandy(at.xz, inside);
	vec3 c;
	vec2 tilt = vec2(0.0);
	// Part of the rock at a border between rock and grass. It is a narrow one, because it shows where nobody can build.
	float cliffs = 0.0;
	if (tiled) {
		if (!dug) cliffs = smoothstep(0.93, 1.07, bare.x + (d.b - 0.5) * 0.12);
		float banks = face.y < 0.8 ? float(dug) : smoothstep(0.2, 0.8, bare.y);
		c = cliffs < 1.0 ? textured_ground(at.xz, p, metres, high, max(much, smoothstep(-14.0, -1.0, inside)), max(smoothstep(0.70, 1.0, bare.x), smoothstep(0.3, 0.8, foot)), banks, smoothstep(0.990, 0.999, normalize(up).y), tilt) : vec3(0.0);
	}
	else if (dug) c = wash(earth[0], earth[1], earth[2], earth[3], plain + lean * 0.4, plain, d.b);
	else c = patched(at.xz, p, p + (d.rg - 0.5) * 2.0 * reach, d, metres, calm, lean, high, much);
	if (!tiled && !dug && at.y != 0.0) c = mix(sloped(c, p, n, crater > 0.5 ? min(k, 0.8) : k, d.b, metres), c, calm * 0.4);
	if (dents != 0 && !rock && !dug) c = dented(c, at.xz, p, d, metres);
	if (!rock && !dug) c = old_road(worn(trodden(c, at.xz, p), at.xz, p, d, plain, metres), at.xz, p, d, plain, metres);
	if (burnt > 0.0 && !rock && !dug) c = scorched(c, p, d, plain, metres);
	if (!rock && !dug && level > -0.24) c = tiled ? clear_lake(c, p, inside, metres, TIME) : lake(c, p, d, inside, metres, much, TIME);
	if (show_map == 1) {
		// Ten steps from sand to deep blue. Red and green belong to signals.
		float share = floor(textureLod(shown, on_sheet(at.xz), 0.0).r * 9.99) / 9.0;
		c = share < 0.5 ? mix(vec3(0.86, 0.74, 0.50), vec3(0.62, 0.62, 0.60), share * 2.0) : mix(vec3(0.62, 0.62, 0.60), vec3(0.16, 0.28, 0.52), share * 2.0 - 1.0);
	}
	float b = noise(at.xz * vec2(0.8, 3.1)) - 0.5;
	vec3 bright = c * vec3(1.12, 1.05, 0.98), dark = mix(c * tone_shade, tone_deep, 0.4);
	if (tiled && show_map == 0) {
		// Bumps are too small to see from afar. Water is flat.
		float strong = 1.0 - smoothstep(0.5, 1.6, metres);
		bright = dark = vec3(0.0);
		if (cliffs < 1.0) {
			vec3 broad = inside > 0.0 ? vec3(0.0, 1.0, 0.0) : n;
			bright = lighted(c, inside > 0.0 ? broad : normalize(n + vec3(tilt.x, 0.0, -tilt.y) * 1.8 * strong), broad, dark);
		}
		if (cliffs > 0.0) {
			vec3 turn, night, face_of = normalize(up), stone_of = textured_rock(p, face_of, metres, textureLod(country, on_sheet(at.xz), 0.0).g, turn);
			bright = mix(bright, lighted(stone_of, normalize(face_of + turn * 2.4 * strong), face_of, night), cliffs);
			dark = mix(dark, night, cliffs);
		}
	} else if (rock && show_map == 0) {
		float rough;
		n = normalize(up);
		bright = rocky(p, n, d, calm, metres, textureLod(country, on_sheet(at.xz), 0.0).g, dark, rough);
	} else if (k < 0.05) bright = dark;
	else if (crater > 0.5 && at.y != 0.0) {
		// The walls of craters are not steep enough to lie in the shade of the sun, but without shade nobody sees the bowl.
		float turned = k + (noise(p * vec2(0.16, 0.34) + 48.0) - 0.5) * 0.18 + (d.b - 0.5) * 0.05;
		if (turned < 0.40) bright = dark;
		else if (turned < 0.54) bright *= mix(tone_shade, vec3(1.0), 0.45);
		else if (turned > 0.84) bright = mix(bright, grass[4] * 1.1, 0.35);
	}
	if (abyss > 0.0 && at.y != 0.0 && show_map == 0) {
		// Walls sink into the dark in steps with torn edges. A few pale strokes at the bottom are mist.
		float down = abyss + (d.b - 0.5) * 0.24 + (noise(at.xz * 0.11 + 19.0) - 0.5) * 0.3, sunk = down > 0.8 ? 1.0 : down > 0.5 ? 0.82 : down > 0.22 ? 0.5 : 0.0;
		vec3 night = tone_deep * 0.16;
		if (down > 0.8 && noise(p * vec2(0.018, 0.05) + 53.0) + (d.b - 0.5) * 0.2 > 0.70) night = tone_deep * 0.42;
		bright = mix(bright, night, sunk);
		dark = mix(dark, night, sunk);
	}
	vec3 day = daylight(open_sky(at.xz - sun.xz / sun.y * at.y));
	lit = linear(grained(day * bright, at.xz * 0.7));
	shade = linear(grained(day * dark, at.xz * 0.7));
	// Plain gray without light and shade, so that the same number looks the same everywhere.
	if (show_map == 2) lit = shade = linear(vec3(textureLod(shown, on_sheet(at.xz), 0.0).r));
	if (relief > 0.0) {
		// The light always comes from the upper left of the map, whatever the sun does.
		float facing = max(dot(normalize(up), normalize(vec3(-1.0, 1.25, -1.0))), 0.0);
		lit = shade = linear(vec3(0.44 * pow(facing / 0.662, 1.35) + 0.35 * pow(clamp(at.y / relief, 0.0, 1.0), 1.5) * facing));
	}
	if (planned && show_map == 0) lit = shade = linear(level > 0.0 ? plan[1] : bare.x > 1.0 && !dug ? plan[2] : plan[0]);
	if (relief == 0.0 && contours && !rock && !dug) {
		// The same color in light and shade.
		float line = contoured(metres, VIEWPORT_SIZE.y) * contour_look.y;
		vec3 pen = linear(vec3(contour_look.x));
		lit = mix(lit, pen, line);
		shade = mix(shade, pen, line);
	}
	if (relief == 0.0 && grid_step > 0.0) {
		float line = gridded(metres, VIEWPORT_SIZE.y);
		vec3 pale = linear(GRID_LINE);
		lit = mix(lit, pale, line);
		shade = mix(shade, pale, line);
	}
	if (regions && !planned) {
		vec4 field = fielded(metres, VIEWPORT_SIZE.y);
		vec3 tint = linear(field.rgb);
		lit = mix(lit, tint, field.a);
		shade = mix(shade, tint, field.a);
		// A wide pale line that the land shows through. It crosses rock and water as well.
		float line = clamp(REGION_HALF * max(1.0, VIEWPORT_SIZE.y / 1080.0) - bordered() + 0.5, 0.0, 1.0) * REGION_COVER;
		vec3 pale = linear(REGION_LINE);
		lit = mix(lit, pale, line);
		shade = mix(shade, pale, line);
	}
	ALBEDO = vec3(0.0);
	ROUGHNESS = 1.0;
	SPECULAR = 0.0;
	EMISSION = shade;
	LIGHT_VERTEX = real;
	{
		// Brushed borders of shadows, only in the comic book. On a slope the point moves along the surface and never into it, or it would shade itself.
		vec3 off = textured ? vec3(0.0) : vec3(b * 1.6, 0.0, (noise(at.xz * 2.1) - 0.5) * 1.6), flatly = normalize(up);
		if (at.y != 0.0) off += flatly * (0.25 + 1.2 * (1.0 - flatly.y) - dot(off, flatly));
		LIGHT_VERTEX = real + (VIEW_MATRIX * vec4(off, 0.0)).xyz;
	}
}

void light() { SPECULAR_LIGHT += max(lit - shade, vec3(0.0)) * step(0.5, ATTENUATION); }
