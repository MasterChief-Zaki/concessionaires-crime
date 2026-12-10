// Trees and palms in the garden and along the street, swaying a little in the wet wind.
// kind: 0 palm frond, 1 leaf card, 2 palm trunk, 3 bark. Fronds and leaf cards are cut out
// procedurally (alpha scissor). Each tree sways by the height of a vertex above the tree's
// own origin, so trunk and crown move together. Original implementation.
shader_type spatial;
render_mode cull_disabled, ambient_light_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform int kind = 0;
uniform vec3 color : source_color = vec3(0.16, 0.2, 0.12);
uniform float sway = 0.25;
uniform float flutter = 0.06;
uniform float tree_height = 14.0;
uniform float haze = 0.010;
uniform float sky_fill = 1.0;
uniform vec2 wind = vec2(0.8, 0.45);

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	vec3 origin = MODEL_MATRIX[3].xyz;
	float phase = dot(origin, vec3(0.37, 0.0, 0.61));
	float t = TIME;
	float h = clamp(VERTEX.y / tree_height, 0.0, 1.5);
	float gust = 0.6 + 0.4 * sin(t * 0.23 + phase * 0.3) * sin(t * 0.071 + phase);
	float bend = (sin(t * 0.9 + phase) * 0.6 + sin(t * 1.7 + phase * 1.3) * 0.25 + 0.5) * gust;
	vec3 offset = vec3(wind.x, 0.0, wind.y) * bend * sway * h * h;
	// Leaf tips and frond ends flutter faster, each on its own beat.
	float w = COLOR.r;
	float f = sin(t * 4.7 + dot(VERTEX, vec3(1.3, 0.7, 1.1)) * 2.0 + phase) * flutter * w * gust;
	offset += vec3(f * 0.6, f, f * 0.4);
	// Move in world space, so the model's own rotation does not turn the wind.
	vec3 local_offset = (inverse(MODEL_MATRIX) * vec4(offset, 0.0)).xyz;
	VERTEX += local_offset;
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec2 uv = UV;
	vec3 base = color;
	float alpha = 1.0;
	float rough = 0.55;
	float var = ex_hash11(floor(COLOR.g * 255.0) + 0.5);
	if (kind == 0) {
		// A pinnate frond: rachis down the middle, leaflets swept towards the tip.
		float s = (uv.x - 0.5) * 2.0;
		float v = uv.y;
		float k = v * 46.0 + abs(s) * 5.5;
		float blade = abs(fract(k) - 0.5);
		float taper = 1.0 - abs(s);
		float leaflet = step(blade, 0.11 + 0.14 * taper);
		float profile = sin(clamp(v, 0.0, 1.0) * 3.1416) * 0.85 + 0.15 * (1.0 - v);
		float reach = step(abs(s), profile * (0.85 + 0.15 * ex_hash11(floor(k) * 1.7 + var * 13.0)));
		float torn = step(0.1, ex_hash11(floor(k) + var * 31.0 + sign(s)));
		float rachis = step(abs(s), 0.035 * (1.0 - v * 0.7));
		alpha = max(leaflet * reach * torn, rachis);
		base *= 0.75 + 0.4 * ex_hash11(floor(k) * 3.3 + var) + rachis * 0.3;
		rough = 0.45;
	} else if (kind == 1) {
		// A card of leaves: overlapping ovals at random angles, the edge of the card ragged.
		vec2 g = uv * 5.0;
		vec2 id = floor(g);
		float a = 0.0;
		float shade = 0.0;
		for (int j = -1; j <= 1; j++) {
			for (int i = -1; i <= 1; i++) {
				vec2 cid = id + vec2(float(i), float(j));
				vec3 h = ex_hash32(cid + var * 17.0);
				vec2 c = cid + 0.5 + (h.xy - 0.5) * 0.8;
				vec2 d = g - c;
				float ang = h.z * 6.2831;
				d = mat2(vec2(cos(ang), sin(ang)), vec2(-sin(ang), cos(ang))) * d;
				float leaf = step(length(d * vec2(1.0, 2.2)), 0.62);
				if (leaf > 0.5) {
					a = 1.0;
					shade = h.x;
				}
			}
		}
		float edge = length(uv - 0.5) * 2.0;
		float ragged = step(edge, 0.82 + 0.25 * ex_noise(uv * 9.0 + var));
		alpha = a * ragged;
		base *= 0.65 + 0.6 * shade;
		rough = 0.5;
	} else if (kind == 2) {
		// Palm trunk: the stubs of old fronds in a criss-cross lattice.
		float u = uv.x * 14.0;
		float v = uv.y * 3.2;
		float d1 = abs(fract(u + v) - 0.5);
		float d2 = abs(fract(u - v) - 0.5);
		float lattice = smoothstep(0.0, 0.18, min(d1, d2));
		base *= 0.45 + 0.55 * lattice;
		rough = 0.7;
	} else {
		float fur = ex_noise(vec2(uv.x * 30.0, uv.y * 2.0));
		base *= 0.55 + 0.5 * fur;
		rough = 0.6;
	}
	if (alpha < 0.5) {
		discard;
	}
	ALBEDO = base * 0.6;
	ROUGHNESS = rough;
	BACKLIGHT = kind < 2 ? base * 0.6 : vec3(0.0);
	vec3 nw = normalize(world_n);
	EMISSION = ex_sky_fill(nw, sky_fill) * base * 2.5;
	float d = length(world_pos - INV_VIEW_MATRIX[3].xyz);
	FOG = vec4(EX_HAZE, ex_haze_amount(d, haze));
}
