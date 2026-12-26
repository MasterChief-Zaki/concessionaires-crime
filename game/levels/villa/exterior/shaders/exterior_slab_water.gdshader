shader_type spatial;

// The carved marble slab under the stair window, with rain running down it in a thin film. The chevrons are
// modelled (build_villa_house.py, salsabil) and lit facet by facet, so their edges stay sharp; the film stands
// up on every lip and catches the light there. UV: across (0..2) and up (0..2.2) as the builder lays it, which
// the glTF file turns over (1 - v).
// Original implementation.

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform vec3 tint : source_color = vec3(0.72, 0.70, 0.64);
/// The lit window over the slab, as the water shows it.
uniform vec3 window : source_color = vec3(1.0, 0.66, 0.34);
uniform float flow = 0.55; // metres per second
uniform float sky_fill = 2.0;

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

// Sheets of ripples sliding down at different speeds, drawn out along the fall.
float film(vec2 q, float t) {
	return ex_noise(vec2(q.x * 46.0, q.y * 8.0 + t * flow * 8.0)) * 0.5
		+ ex_noise(vec2(q.x * 21.0 + 7.0, q.y * 4.0 + t * flow * 5.0)) * 0.3
		+ ex_noise(vec2(q.x * 97.0 + 3.0, q.y * 19.0 + t * flow * 24.0)) * 0.2;
}

// Grey veins in the marble: the zero lines of a warped noise, so they are thin and sharp.
float veins(vec2 p, float width) {
	vec2 q = p + 0.35 * vec2(ex_fbm(p * 1.7 + 4.0, 4), ex_fbm(p * 1.7 + 11.0, 4));
	return 1.0 - smoothstep(0.0, width, abs(ex_noise(q * vec2(1.6, 2.6)) - 0.5));
}

void fragment() {
	vec2 q = vec2(UV.x, 1.0 - UV.y);
	float zig = abs(fract((UV.x - 1.0) * 2.0 + 10.0) - 0.5) * 2.0;
	float phase = fract(q.y / 2.2 * 11.0 + zig * 1.1);
	// The lip stands at 0.32 of each row (salsabil): how near this point is to it, and to the groove.
	float to_lip = abs(phase - 0.32);
	float height = phase < 0.32 ? phase / 0.32 : (1.0 - phase) / 0.68;

	vec3 face = normalize(cross(dFdx(VERTEX), dFdy(VERTEX)));
	face *= sign(dot(face, NORMAL));

	float t = TIME;
	float h = film(q, t);
	float dx = film(q + vec2(0.008, 0.0), t) - h;
	float dy = film(q + vec2(0.0, 0.02), t) - h;

	float vein = veins(q * 1.1, 0.030) * 0.55 + veins(q * 2.7 + 5.0, 0.020) * 0.25;
	vec3 stone = mix(tint, tint * vec3(0.46, 0.47, 0.50), vein);
	stone *= 0.90 + 0.16 * ex_fbm(q * 9.0, 3);
	float lime = smoothstep(0.55, 0.85, ex_noise(vec2(q.x * 5.0, q.y * 0.8)));
	stone *= mix(vec3(1.0), vec3(0.80, 0.88, 0.76), lime * 0.45);
	// A hundred winters of dirt in the grooves, and the stone rubbed pale along the lips.
	stone *= mix(0.42, 1.0, smoothstep(0.0, 0.45, height));
	stone = mix(stone, tint * 1.12, (1.0 - smoothstep(0.0, 0.035, to_lip)) * 0.6);

	// The water breaks white where it trips over a lip, in threads that come and go.
	float thread = smoothstep(0.50, 0.78, ex_noise(vec2(q.x * 30.0, t * 1.3 + floor(q.y * 5.0) * 7.0)));
	float foam = smoothstep(0.075, 0.0, phase - 0.32 + 0.02) * step(0.24, phase) * thread;
	ALBEDO = mix(stone * 0.72, vec3(0.78), foam * 0.55) * mix(0.6, 1.0, COLOR.r);
	ROUGHNESS = mix(0.07, 0.20, h);
	SPECULAR = 0.6;
	NORMAL = normalize(face + (TANGENT * dx + BINORMAL * dy) * 0.9);

	// Glints of the lit window above, over the whole height of the slab: on the crests of the film, where a facet
	// tips up towards it.
	vec3 nw = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec3 view_w = normalize(world_pos - INV_VIEW_MATRIX[3].xyz);
	vec3 r = reflect(view_w, nw);
	float above = smoothstep(0.05, 0.75, r.y);
	float crest = smoothstep(0.58, 0.82, h);
	// The film is never flat: wherever it trips over a lip some of it faces the light, however one stands.
	float trip = smoothstep(0.16, 0.0, to_lip) * smoothstep(0.52, 0.72, h);
	vec3 glint = window * (above * (crest * 0.55 + foam * 0.35) + trip * 0.75) * (0.45 + 0.55 * smoothstep(0.0, 2.2, q.y));
	EMISSION = ex_sky_fill(nw, sky_fill) * ALBEDO * 2.0 + glint * 0.55;
}
