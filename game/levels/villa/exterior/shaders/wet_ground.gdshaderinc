// The body of wet_ground.gdshader and wet_street.gdshader. With WET_LAMPS defined, the wet also carries the
// long broken streaks of lamps too far off to light it.
#ifdef WET_LAMPS
#include "res://levels/villa/exterior/shaders/exterior_lamps.gdshaderinc"
#else
#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"
#endif

/// 0 stone paving, 1 asphalt, 2 garden earth and grass, 3 gravel path, 4 stone (kerbs, copings).
uniform int kind = 0;
uniform vec3 color : source_color = vec3(0.42, 0.38, 0.33);
uniform float puddles = 0.5;
uniform float paving_size = 0.6;
uniform float sky_fill = 1.0;
uniform float haze = 0.010;
#ifdef WET_LAMPS
/// How strongly asphalt shines under the lamps near by.
uniform float lamp_sheen = 0.0;
#endif
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

// Expanding rings from drops landing in a puddle; returns a slope in xz.
vec2 ripples(vec2 p, float t) {
	vec2 acc = vec2(0.0);
	for (int layer = 0; layer < 2; layer++) {
		float cell = layer == 0 ? 0.33 : 0.21;
		vec2 g = p / cell + float(layer) * 7.3;
		vec2 id = floor(g);
		for (int j = -1; j <= 1; j++) {
			for (int i = -1; i <= 1; i++) {
				vec2 cid = id + vec2(float(i), float(j));
				vec3 h = ex_hash32(cid);
				vec2 c = cid + 0.15 + 0.7 * h.xy;
				vec2 d = g - c;
				float l = length(d);
				float age = fract(t * (0.9 + h.z * 0.8) + h.z * 11.0);
				float r = age * 0.9;
				float ring = sin(clamp((l - r) * 28.0, -3.1416, 3.1416)) * smoothstep(0.12, 0.0, abs(l - r));
				acc += d / max(l, 1e-3) * ring * (1.0 - age) * (1.0 - age);
			}
		}
	}
	return acc * 0.25;
}

void fragment() {
	vec2 p = world_pos.xz;
	float t = TIME;
	vec3 base = color;
	float rough = 0.35;
	float joint = 0.0;
	vec2 bump = vec2(0.0);
	float n1 = ex_fbm(p * 0.35, 4);
	float n2 = ex_noise(p * 5.0);

	if (kind == 0) {
		// Stone flags in staggered courses.
		vec2 q = p / paving_size;
		q.x += 0.5 * mod(floor(q.y), 2.0);
		vec2 f = fract(q);
		vec2 id = floor(q);
		float e = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
		joint = 1.0 - smoothstep(0.0, 0.035, e);
		base *= 0.82 + 0.3 * ex_hash21(id) + 0.12 * (n2 - 0.5);
		rough = 0.26;
	} else if (kind == 1) {
		// Asphalt: aggregate, patching, oil sheen.
		base *= 0.75 + 0.35 * n1 + 0.25 * (ex_noise(p * 18.0) - 0.5);
		base *= 1.0 - 0.18 * smoothstep(0.55, 0.7, ex_fbm(p * 0.08 + 3.0, 3));
		rough = 0.24;
	} else if (kind == 2) {
		// Garden: dark wet earth and winter grass in clumps.
		float grass = smoothstep(0.35, 0.65, ex_fbm(p * 0.6, 4));
		base = mix(vec3(0.07, 0.055, 0.04), color, grass) * (0.8 + 0.4 * n2);
		rough = mix(0.45, 0.75, grass);
	} else if (kind == 3) {
		base *= 0.75 + 0.5 * ex_noise(p * 30.0) * ex_noise(p * 9.0 + 2.0);
		rough = 0.42;
	} else {
		base *= 0.85 + 0.3 * n1;
		rough = 0.3;
	}

	// Puddles in the low spots (none on grass), joints hold water first.
	float pud = kind == 2 ? 0.0 : smoothstep(0.62 - puddles * 0.3, 0.7 - puddles * 0.3, ex_fbm(p * 0.22 + 1.7, 4) + joint * 0.15);
	pud *= step(0.5, world_n.y);
	vec2 rip = ripples(p, t) * pud;
	bump += rip * 0.9;
	bump += (vec2(ex_noise(p * 9.0), ex_noise(p * 9.0 + 5.0)) - 0.5) * 0.18 * (1.0 - pud) * (kind == 2 ? 1.6 : 1.0);

	vec3 wet_base = base * mix(0.55, 0.3, pud) * (1.0 - joint * 0.35);
	ALBEDO = wet_base;
	ROUGHNESS = mix(rough, 0.03, pud) + joint * 0.15;
	SPECULAR = 0.5;
	vec3 nw = normalize(world_n + vec3(bump.x, 0.0, bump.y));
	NORMAL = normalize((VIEW_MATRIX * vec4(nw, 0.0)).xyz);

	// Mirror of the sky in the wet: there is no sky radiance, so add it here.
	vec3 view_w = normalize(world_pos - INV_VIEW_MATRIX[3].xyz);
	vec3 r = reflect(view_w, nw);
	float fres = 0.04 + 0.96 * pow(1.0 - max(dot(-view_w, nw), 0.0), 5.0);
	float gloss = mix(0.25, 1.0, pud) * (kind == 2 ? 0.25 : 1.0);
#ifdef WET_LAMPS
	// Seen from the street itself, the whole road is a dull mirror, puddles or not.
	gloss = mix(gloss, 1.6, kind == 2 ? 0.0 : 0.6);
#endif
	EMISSION = ex_sky(r, t, flash, flash_dir) * fres * gloss * 0.9 + ex_sky_fill(nw, sky_fill) * wet_base * 2.0;
#ifdef WET_LAMPS
	EMISSION += ex_lamp_mirror(world_pos, view_w, normalize(mix(nw, world_n, 0.55)), mix(rough + 0.06, 0.16, pud) + joint * 0.15) * (kind == 2 ? 0.3 : 1.0);
	if (kind == 1 && lamp_sheen > 0.0) {
		EMISSION += ex_lamp_sheen(world_pos, view_w, 0.28) * lamp_sheen * (0.45 + 0.9 * ex_noise(p * vec2(7.0, 7.0))) * (1.0 - 0.5 * pud) * step(0.5, world_n.y);
	}
#endif

	float d = length(world_pos - INV_VIEW_MATRIX[3].xyz);
	FOG = vec4(EX_HAZE, ex_haze_amount(d, haze));
}
