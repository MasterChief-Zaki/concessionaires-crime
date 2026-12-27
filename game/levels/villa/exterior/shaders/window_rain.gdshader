// Rain on a window, seen from inside: beads that gather and dry, drops that run down in
// fits and starts leaving a wet trail, and a faint mist where the warm room meets the cold
// glass. Each drop is a little lens that bends the view behind it. Works in world space, so
// panes, glazed doors and the lantern share one scale with no UVs. Original implementation.
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform sampler2D screen_tex : hint_screen_texture, filter_linear_mipmap;
/// 0 dry .. 1 a downpour.
uniform float rain = 0.85;
/// Glass tint and how much of it shows in the clear areas.
uniform vec3 tint : source_color = vec3(0.80, 0.86, 0.90);
uniform float clear_alpha = 0.05;
/// Warm room light caught in the drops.
uniform vec3 room_glint : source_color = vec3(1.0, 0.72, 0.42);
uniform float glint = 0.9;
uniform float mist = 0.15;
/// The glass faces this way (outward); 0 uses the mesh normal.
uniform float refraction = 1.0;
// The room's own haze, lit by the light through the window, hangs in front of the glass too:
// borrow it from around the pane so a backlit window glows instead of reading as a black hole.
uniform float room_haze = 0.55;
/// The glow of the wet night held in the pane itself, for a window that lights a room.
instance uniform float night = 0.0;

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

// One layer of beads sitting on the glass. Returns the bead's surface slope (xy) and its
// coverage (z). cell is the grid size in metres; rmin/rmax are radii in metres.
vec3 beads(vec2 p, float cell, float rmin, float rmax, float t, float seed, float density) {
	vec2 g = p / cell;
	vec2 id = floor(g);
	vec3 acc = vec3(0.0);
	for (int j = -1; j <= 1; j++) {
		for (int i = -1; i <= 1; i++) {
			vec2 cid = id + vec2(float(i), float(j));
			vec3 n = ex_hash32(cid + seed);
			if (n.z > density) {
				continue;
			}
			vec2 c = (cid + 0.2 + 0.6 * n.xy) * cell;
			float r = mix(rmin, rmax, ex_hash11(n.x * 91.7 + seed));
			// A slow life: a bead lands, sits, and dries away, out of step with its neighbours.
			float life = fract(t * (0.018 + 0.02 * n.y) + n.x * 13.0);
			r *= smoothstep(0.0, 0.04, life) * (1.0 - smoothstep(0.75, 1.0, life) * 0.7);
			vec2 d = (p - c) * vec2(1.0, 0.86);
			float l = length(d) / max(r, 1e-5);
			if (l < 1.0) {
				float h = sqrt(1.0 - l * l);
				acc = vec3(d / max(r, 1e-5) * (1.0 - h * 0.4), 1.0);
			}
		}
	}
	return acc;
}

// Drops running down in columns, each sticking and slipping, with a thin trail above.
vec3 runners(vec2 p, float col_w, float t, float seed, float density) {
	// Columns, each split into 1.5 m tall bands so every pane gets its own runners.
	float band = floor(p.y / 1.5);
	float x = p.x / col_w;
	float col = floor(x) + band * 131.0;
	float h = ex_hash11(col * 17.31 + seed);
	if (h > density) {
		return vec3(0.0);
	}
	float period = 5.0 + 9.0 * ex_hash11(col * 5.1 + seed);
	float phase = ex_hash11(col * 9.3 + seed) * period;
	// Stick and slip down the band, with pauses.
	float k = (t + phase) / period;
	float cyc = floor(k);
	float u = fract(k);
	float slip = clamp(u + 0.05 * sin(u * 37.0 + cyc) - 0.05 * sin(cyc), 0.0, 1.0);
	float head_y = (band + 1.0) * 1.5 - slip * 1.7;
	float r = 0.0022 + 0.0016 * ex_hash11(cyc * 2.1 + col);
	float wob = sin(p.y * 31.0 + col * 2.0) * 0.12 + sin(p.y * 73.0 + col) * 0.05;
	float cx = (floor(x) + 0.5 + (h / max(density, 1e-3) - 0.5) * 0.5 + wob * 0.3) * col_w;
	vec2 d = vec2(p.x - cx, (p.y - head_y) * 0.7);
	float l = length(d) / r;
	vec3 res = vec3(0.0);
	if (l < 1.0) {
		res = vec3(d / r * 0.8, 1.0);
	}
	// The trail: a narrow wet line above the head that breaks into a few tiny beads.
	float above = p.y - head_y;
	if (above > 0.0 && above < 0.5 && res.z == 0.0) {
		float w = r * 0.32 * (1.0 - above / 0.5);
		float dx = abs(p.x - cx);
		float beadline = step(0.55, ex_hash11(floor(above / 0.012) + col * 5.0 + cyc));
		float m = smoothstep(w, w * 0.4, dx) * mix(0.55, 1.0, beadline) * (1.0 - above / 0.5);
		res = vec3((p.x - cx) / max(w, 1e-5) * 0.25, 0.0, m);
	}
	return res;
}

void fragment() {
	vec3 n = normalize(world_n);
	vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), n) + vec3(1e-4, 0.0, 0.0));
	vec2 p = vec2(dot(world_pos, side), world_pos.y);
	float t = TIME;

	// Gusts: the rain on the glass comes and goes.
	float gust = 0.75 + 0.25 * sin(t * 0.11 + 1.3) * sin(t * 0.047);
	float wet = rain * gust;

	// Pixels per metre on the glass: drops too small to resolve fade into a soft wet sheen.
	float ppm = 1.0 / max(length(fwidth(p)), 1e-6);
	float resolve = smoothstep(120.0, 420.0, ppm);

	vec3 b1 = beads(p, 0.011, 0.0007, 0.0019, t, 1.0, 0.55 * wet);
	vec3 b2 = beads(p + 0.37, 0.028, 0.0018, 0.0042, t * 0.7, 7.0, 0.38 * wet);
	vec3 r1 = runners(p, 0.045, t, 3.0, 0.5 * wet);
	vec3 r2 = runners(p + vec2(0.021, 0.0), 0.071, t * 0.83, 11.0, 0.42 * wet);

	vec3 drop = b2.z > 0.0 ? b2 : b1;
	drop = r1.z > 0.0 ? r1 : (r2.z > 0.0 ? r2 : drop);
	float mask = clamp(drop.z, 0.0, 1.0) * resolve;
	vec2 slope = drop.xy * resolve;

	// Each drop shows a small, shifted, inverted view of the outside.
	vec2 px = slope * refraction * (0.004 * ppm) * 3.0;
	vec2 uv = SCREEN_UV - px / VIEWPORT_SIZE;

	// Mist: patchy, heavier low on the pane.
	float m = ex_fbm(p * 3.0 + vec2(0.0, t * 0.01), 3);
	float misty = clamp(mist * (smoothstep(0.35, 0.8, m) * 0.6 + 0.15) + (1.0 - resolve) * 0.25 * wet, 0.0, 1.0);
	float lod = mix(0.0, 3.0, misty) + mask * 1.2;
	vec3 behind = textureLod(screen_tex, uv, lod).rgb;

	// A warm glint from the room in each drop, and a cool one from the sky.
	vec3 dn = normalize(vec3(slope, 1.0));
	float g = pow(max(dot(dn, normalize(vec3(-0.45, 0.6, 0.65))), 0.0), 10.0) * 0.04 + pow(max(dot(dn, normalize(vec3(-0.45, 0.6, 0.65))), 0.0), 40.0);
	float s = pow(max(dot(dn, normalize(vec3(0.3, -0.7, 0.6))), 0.0), 10.0);
	// Drops gather the light round them: a blurred, brighter view, never darker than the clear glass.
	vec3 gathered = textureLod(screen_tex, uv, 4.0).rgb;
	vec3 col = mix(behind, max(behind, gathered * 1.6), mask * 0.7) * mix(vec3(1.0), tint, 0.4);
	// A drop is a little lens full of the night's light: never a dark speck on the glass.
	col += (gathered * 0.6 + vec3(0.012, 0.014, 0.018)) * mask;
	col += (room_glint * g * glint + vec3(0.35, 0.42, 0.55) * s * 0.08) * mask;
	// Mist lifts the dark of the night a little towards the room's own warmth.
	col = mix(col, col + room_glint * 0.012, misty);
	vec3 veil = textureLod(screen_tex, SCREEN_UV, 6.5).rgb;
	col += veil * room_haze;
	col += vec3(0.32, 0.52, 1.0) * night * (0.7 + 0.6 * m);

	ALBEDO = col;
	ALPHA = clamp(max(max(mask, misty * 0.85), max(clear_alpha, min(night * 8.0, 0.9))), 0.0, 1.0);
}
