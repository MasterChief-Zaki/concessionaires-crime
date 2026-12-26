// A window of a room that is not built (yet), seen from the wet outside: glass with rain on it, curtains
// a hand's breadth behind, and past them the suggestion of a lamplit room that shifts as one walks by
// (ray-traced into a plain box; no furniture, no people). One opaque pane, so it costs one quad.
// The mesh gives UV in metres from the middle of the sill, UV2 the pane's width and height, COLOR.r a
// number of its own. Original implementation.
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

/// Lamplight in the room, 0 for a dark one.
uniform float glow = 1.6;
uniform vec3 lamp : source_color = vec3(1.0, 0.62, 0.3);
/// How far the curtains are drawn across: 0 open, 1 shut.
uniform float curtains : hint_range(0.0, 1.0) = 0.6;
uniform vec3 curtain_color : source_color = vec3(0.75, 0.55, 0.36);
/// How much light comes through the cloth.
uniform float sheer : hint_range(0.0, 1.0) = 0.45;
uniform vec3 wall_color : source_color = vec3(0.7, 0.5, 0.33);
/// Steam on the inside of the glass (the kitchen), and ribbed glass (the sidelights of the front door).
uniform float steam : hint_range(0.0, 1.0) = 0.0;
uniform float ribs : hint_range(0.0, 1.0) = 0.0;
/// How much rain reaches the glass: 0 under the porch.
uniform float rain : hint_range(0.0, 1.0) = 1.0;
uniform float depth = 3.2;
/// How clearly the glass shows the sky: more where no lamp behind it drowns the reflection.
uniform float mirror = 1.3;
/// How pale the curtains stand behind the glass in the light from outside.
uniform float cloth_pale = 0.012;
uniform float haze = 0.010;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;
varying vec3 world_n;
varying flat float seed;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	seed = COLOR.r;
}

void fragment() {
	vec3 n = normalize(world_n);
	vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), n));
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	vec3 v = normalize(world_pos - eye);
	vec2 p = UV;
	vec2 size = UV2;
	float t = TIME;

	// Rain on the glass: beads and a few runs, felt as a bent view and a glint.
	float run = mix(0.5, ex_noise(vec2(p.x * 38.0 + seed * 40.0, p.y * 2.2 + t * 0.35 + seed * 9.0)), rain);
	float bead = mix(0.5, ex_noise(p * 95.0 + seed * 17.0), rain);
	vec2 bent = (vec2(run, bead) - 0.5) * vec2(0.05, 0.03);
	float rib = ribs * sin(p.x * 180.0);
	bent.x += rib * 0.05;
	p += bent * 0.35;

	// Into the room: x along the wall, y up, z inwards.
	vec3 d = vec3(dot(v, side), v.y, max(-dot(v, n), 0.05));
	d.xy += bent;

	// The curtains hang 0.22 m behind the glass.
	vec2 c = p + d.xy / d.z * 0.22;
	float half_w = size.x * 0.5 + 0.12;
	float folds = sin(c.x * 58.0 + sin(c.x * 21.0 + seed * 20.0) * 1.7 + sin(c.y * 1.3 + seed * 5.0) * 0.5);
	// Tied back: wider at the top than at the waist.
	float waist = 1.0 - 0.35 * smoothstep(0.75, 0.25, c.y / size.y) * (1.0 - curtains);
	float edge = half_w * (1.0 - curtains) + 0.02 * folds;
	float cloth = smoothstep(0.0, 0.012, abs(c.x) / max(waist, 0.2) - edge) ;
	cloth = max(cloth, smoothstep(size.y - 0.16, size.y - 0.14, c.y + 0.015 * folds));

	// The room: a box wider than the window, one shaded lamp somewhere in it.
	vec3 o = vec3(p, 0.0);
	float lo = 0.9 + size.y * 0.1;
	vec3 mn = vec3(-2.1 - seed, -lo, 0.0);
	vec3 mx = vec3(2.1 + fract(seed * 7.0), 3.1 - lo + 0.4, depth);
	vec3 far = max((mn - o) / d, (mx - o) / d);
	float hit = min(far.x, min(far.y, far.z));
	vec3 h = o + d * hit;
	vec3 lamp_at = vec3((fract(seed * 13.7) - 0.5) * 2.2, 0.75 + 0.5 * fract(seed * 5.3), depth * 0.55);
	float fall = 1.0 / (0.35 + dot(h - lamp_at, h - lamp_at) * 0.55);
	vec3 room = wall_color;
	if (hit == far.y) {
		room = d.y > 0.0 ? vec3(0.72, 0.62, 0.48) : vec3(0.16, 0.08, 0.05);
	} else {
		room *= h.y < 0.1 ? vec3(0.42, 0.34, 0.3) : vec3(1.0);
		room *= 1.0 - 0.5 * smoothstep(0.03, 0.0, abs(h.y - 0.1));
	}
	vec3 inside = room * fall;
	// The lamp itself: a shade glowing in the haze of the glass.
	vec3 to = lamp_at - o;
	float miss = length(to - d * dot(to, d) / dot(d, d));
	inside += vec3(1.0, 0.82, 0.6) * (exp(-miss * miss * 60.0) * 1.6 + exp(-miss * 5.0) * 0.35);

	// Lamplight coming through the cloth: brightest near the lamp, folds darker where they double.
	// The lamp colours the cloth already: take half of the cloth's own colour, or it turns red.
	vec3 cloth_tone = mix(curtain_color, vec3(dot(curtain_color, vec3(0.35, 0.5, 0.15))), 0.45);
	vec3 lit_cloth = cloth_tone * sheer * (0.55 + 0.45 * folds) * (0.35 + 1.25 * exp(-pow(c.x - lamp_at.x * 0.35, 2.0) * 2.5)) * (0.75 + 0.35 * smoothstep(0.0, size.y, c.y));
	vec3 light = mix(inside, lit_cloth, cloth) * lamp * glow;
	// Steam: the room blurs to one soft light, streaked where drops have run down.
	float mist = steam * (0.8 + 0.2 * ex_noise(p * 5.0)) * (1.0 - 0.45 * smoothstep(0.62, 0.8, run));
	vec3 blur = wall_color * lamp * glow * (0.55 + 0.6 * exp(-dot(p - vec2(lamp_at.x * 0.3, size.y * 0.62), p - vec2(lamp_at.x * 0.3, size.y * 0.62)) * 2.0));
	light = mix(light, blur, mist);
	light *= 1.0 + rib * 0.16;
	light *= 0.93 + 0.14 * bead;

	// What the glass gives back of the sky and the lightning.
	vec3 dn = normalize(n + side * (run - 0.5) * 0.10 + vec3(0.0, (bead - 0.5) * 0.10, 0.0));
	vec3 r = reflect(v, dn);
	float fres = 0.05 + 0.95 * pow(1.0 - max(dot(-v, dn), 0.0), 5.0);
	vec3 sky = r.y > -0.05 ? ex_sky(r, t, flash, flash_dir) : EX_HAZE;
	vec3 cloth_dark = curtain_color * cloth_pale * (0.6 + 0.4 * folds) * cloth;

	ALBEDO = vec3(0.012) + cloth_dark;
	ROUGHNESS = 0.07 + 0.25 * mist;
	SPECULAR = 0.6;
	NORMAL = normalize((VIEW_MATRIX * vec4(dn, 0.0)).xyz);
	EMISSION = light + sky * fres * mirror + cloth_dark * min(0.6, 0.0072 / cloth_pale);
	float dist = length(world_pos - eye);
	FOG = vec4(EX_HAZE, ex_haze_amount(dist, haze) * (1.0 - clamp(glow * 0.3, 0.0, 0.5)));
}
