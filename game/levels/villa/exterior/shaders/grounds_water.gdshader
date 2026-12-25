// Still black water ringed by rain (the forecourt's basin), and a thin film running down a slab where the
// surface is steep (the water slab under the stair window). Opaque, so it mirrors the lamps through
// screen-space reflections. World-space. Original implementation.
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#define WET_LAMPS
#include "res://levels/villa/exterior/shaders/grounds_common.gdshaderinc"

uniform vec3 deep : source_color = vec3(0.035, 0.045, 0.040);
/// The stone seen through the film on a slab.
uniform vec3 slab : source_color = vec3(0.62, 0.58, 0.50);
uniform float rain = 1.0;
uniform float flow_speed = 0.9;
uniform float haze = 0.010;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

float run(vec2 q, float t) {
	return ex_noise(vec2(q.x * 26.0, q.y * 2.6 + t * 2.4)) * 0.55 + ex_noise(vec2(q.x * 61.0 + 3.0, q.y * 7.0 + t * 5.1)) * 0.45;
}

void fragment() {
	vec3 n = normalize(world_n);
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	float dist = length(world_pos - eye);
	vec3 nw = n;
	vec3 base = deep;
	float rough = 0.02;
	float white = 0.0;
	if (n.y > 0.6) {
		vec2 p = world_pos.xz;
		vec2 rings = dist < 30.0 ? (gr_ripples(p, TIME, 1.3) + gr_ripples(p * 0.71 + 3.7, TIME, 1.0)) * smoothstep(30.0, 14.0, dist) : vec2(0.0);
		// A slow heave under the wind, so reflections waver.
		vec2 heave = (vec2(ex_noise(p * 1.7 + TIME * 0.21), ex_noise(p * 1.7 - TIME * 0.17 + 5.0)) - 0.5) * 0.035;
		nw = normalize(n + vec3(rings.x, 0.0, rings.y) * 0.22 * rain + vec3(heave.x, 0.0, heave.y));
	} else {
		vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), n));
		vec2 q = vec2(dot(world_pos, side), world_pos.y);
		float t = TIME * flow_speed;
		float f = run(q, t);
		float e = 0.006;
		vec2 g = vec2(run(q + vec2(e, 0.0), t) - f, run(q + vec2(0.0, e), t) - f) / e;
		nw = normalize(n - side * g.x * 0.010 - vec3(0.0, 1.0, 0.0) * g.y * 0.010);
		base = slab * 0.5 * (0.8 + 0.4 * f);
		white = smoothstep(0.74, 0.95, f) * 0.5;
		rough = 0.07;
	}
	ALBEDO = base + white * 0.25;
	ROUGHNESS = rough;
	SPECULAR = 0.5;
	NORMAL = normalize((VIEW_MATRIX * vec4(nw, 0.0)).xyz);
	vec3 view_w = normalize(world_pos - eye);
	vec3 r = reflect(view_w, nw);
	EMISSION = ex_sky(r, TIME, flash, flash_dir) * (gr_fresnel(view_w, nw) + 0.05) * 1.6 + ex_sky_fill(nw, 2.4) * base * 2.0;
	if (n.y > 0.6) {
		EMISSION += ex_lamp_mirror(world_pos, view_w, nw, 0.09);
	}
	FOG = vec4(EX_HAZE, ex_haze_amount(dist, haze));
}
