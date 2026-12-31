shader_type spatial;
// Both sides, because the flaps below the edges of tiles are seen from either. World coordinates, because neighbours then compute exactly the
// same place for a vertex that they share. With a matrix for each tile, single pixels between them stayed empty.
render_mode world_vertex_coords, cull_disabled, specular_disabled;

// Land of the detail lab. Every vertex slides from the surface of the coarser level to its own as the camera comes closer. DetailTiles.cs
// sets everything here.

uniform vec3 eye;
// Squares along a side of a tile.
uniform float side = 16.0;
// Vertices slide between these two shares of the distance at which their level begins.
uniform float whole = 0.7;
uniform float gone = 0.95;
uniform bool slides = true;
uniform bool lined = false;
uniform bool tinted = false;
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

void vertex() {
	float own = slides ? (1.0 - smoothstep(whole * reach, gone * reach, distance(VERTEX, eye))) * grown : 1.0;
	// CUSTOM0 is the old height, the old slope in x and z, and 1 for the outer end of a flap below an edge.
	height = mix(CUSTOM0.x, VERTEX.y, own);
	up = normalize(mix(normalize(vec3(-CUSTOM0.y, 1.0, -CUSTOM0.z)), NORMAL, own));
	square = (VERTEX.xz - MODEL_MATRIX[3].xz) / step_size;
	VERTEX.y = height - CUSTOM0.w * step_size * 1.5;
	// Flaps reach below the neighbour, or one could look down between two of them.
	VERTEX.xz += (step(vec2(side - 0.01), square) - step(square, vec2(0.01))) * CUSTOM0.w * step_size * 0.25;
}

void fragment() {
	vec3 n = normalize(up);
	vec3 c = mix(low_grass, high_grass, smoothstep(-60.0, 90.0, height));
	c = mix(c, stone, smoothstep(0.88, 0.83, n.y));
	if (tinted) c = mix(c, tint.rgb, 0.65);
	if (lined) {
		// Both directions and the cut of every square.
		vec3 w = vec3(square, square.x - square.y);
		vec3 away = abs(fract(w - 0.5) - 0.5) / max(fwidth(w), vec3(1e-5));
		c = mix(c, line_color, 0.8 * (1.0 - smoothstep(0.4, 1.3, min(away.x, min(away.y, away.z)))));
	}
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	ALBEDO = c;
	ROUGHNESS = 1.0;
}
