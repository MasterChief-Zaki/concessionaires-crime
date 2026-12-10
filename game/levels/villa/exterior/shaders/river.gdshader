// The Nile at night in the rain: dark water, roughened by the wind and pocked by drops, that
// mirrors the low cloud, the far bank's skyline and lights, and the lamps on this side as long
// broken streaks.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

#include "res://levels/villa/exterior/shaders/far_bank.gdshaderinc"

const int MAX_LIGHTS = 24;

uniform vec4 lights[MAX_LIGHTS];
uniform vec4 light_colors[MAX_LIGHTS];
uniform int light_count = 0;
uniform float bank_z = -520.0;
uniform float haze = 0.0028;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);
uniform vec3 water_color : source_color = vec3(0.010, 0.013, 0.016);
uniform vec2 current = vec2(0.35, 0.0);

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

vec2 wave_slope(vec2 p, float t, float detail) {
	vec2 e = vec2(0.05, 0.0);
	vec2 q = p * vec2(0.35, 1.1) + current * t;
	float h0 = ex_fbm(q, 4);
	float hx = ex_fbm(q + e.xy, 4);
	float hz = ex_fbm(q + e.yx, 4);
	vec2 s = vec2(hx - h0, hz - h0) / e.x * 0.05;
	// Fine chop from the rain, only where it can be seen.
	vec2 r = p * 3.0 + vec2(t * 0.4, -t * 0.3);
	float r0 = ex_noise(r);
	s += (vec2(ex_noise(r + vec2(0.13, 0.0)), ex_noise(r + vec2(0.0, 0.13))) - r0) * 0.6 * detail;
	return s;
}

void fragment() {
	vec3 cam = INV_VIEW_MATRIX[3].xyz;
	vec3 v = world_pos - cam;
	float d = length(v);
	v /= d;
	float detail = 1.0 - smoothstep(30.0, 140.0, d);
	vec2 s = wave_slope(world_pos.xz, TIME, detail);
	// Far off, the water only tilts towards and away from the eye: lights stretch into streaks.
	vec3 n = normalize(vec3(s.x * mix(0.25, 1.0, detail), 1.0, s.y * 1.6));
	vec3 r = reflect(v, n);
	r.y = abs(r.y);
	float fres = 0.02 + 0.98 * pow(1.0 - max(dot(-v, n), 0.0), 5.0);

	vec3 refl = ex_sky(r, TIME, flash, flash_dir);
	// The far bank, mirrored.
	if (r.z < -0.001) {
		float tb = (bank_z - world_pos.z) / r.z;
		vec3 hpt = world_pos + r * tb;
		vec2 q = vec2(hpt.x, hpt.y - world_pos.y);
		vec2 sk = bank_skyline(q.x);
		if (q.y < sk.x) {
			refl = mix(EX_HAZE * 0.5, refl * 0.6, 0.4);
		}
		refl += bank_lights(q, 2.5 + tb * 0.004) * 0.9;
	}
	// Lamps on this side.
	vec3 lamps = vec3(0.0);
	for (int i = 0; i < MAX_LIGHTS; i++) {
		if (i >= light_count) {
			break;
		}
		vec3 w = lights[i].xyz - world_pos;
		float along = dot(w, r);
		if (along > 0.0) {
			float off = length(w - r * along);
			float spread = 0.25 + along * 0.02;
			lamps += light_colors[i].rgb * lights[i].w * exp(-pow(off / spread, 2.0)) * 1.6;
		}
	}
	vec3 col = water_color + (refl + lamps) * fres * 1.15 + lamps * 0.05;
	float h = ex_haze_amount(d, haze);
	col = mix(col, ex_sky(normalize(vec3(v.x, 0.004, v.z)), TIME, flash, flash_dir), h * 0.7);
	ALBEDO = col;
}
