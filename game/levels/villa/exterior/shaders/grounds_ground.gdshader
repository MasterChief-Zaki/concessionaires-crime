// The ground of the villa's gardens and yard: earth, gravel and winter lawn that mix by height, or one
// texture set alone (the yard's setts). Rain fills the low spots between stones first. World-space.
// Vertex colour: r gravel, g lawn, b open (1) .. under a hedge or against a wall (0), a hollow: 1 drains
// well, 0 water always stands there. Original implementation.
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#define WET_LAMPS
#include "res://levels/villa/exterior/shaders/grounds_common.gdshaderinc"

uniform sampler2D earth_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D earth_nh : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D gravel_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D gravel_nh : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D lawn_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D lawn_nh : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
/// Only the first set, all over.
uniform bool single = false;
/// Metres per repeat of earth, gravel, lawn.
uniform vec3 scale = vec3(1.7, 1.5, 2.0);
uniform vec3 earth_tint : source_color = vec3(1.0);
uniform vec3 gravel_tint : source_color = vec3(1.0);
uniform vec3 lawn_tint : source_color = vec3(1.0);
uniform float relief = 1.0;
/// How wet: 0 none, 1 flooded.
uniform float puddles = 0.5;
uniform float sky_fill = 3.4;
uniform float haze = 0.010;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

// A texture set at p, with a second, turned copy mixed in by broad noise so no repeat shows.
void layer(sampler2D tex, sampler2D nh, vec2 p, float mixer, out vec3 c, out vec3 n) {
	vec2 q = mat2(vec2(0.79, 0.61), vec2(-0.61, 0.79)) * p * 0.83 + 0.37;
	vec3 na = texture(nh, p).rgb;
	vec3 nb = texture(nh, q).rgb;
	float k = smoothstep(0.42, 0.58, mixer + (nb.b - na.b) * 0.35);
	c = mix(texture(tex, p).rgb, texture(tex, q).rgb, k);
	vec2 b = nb.xy * 2.0 - 1.0;
	b = mat2(vec2(0.79, -0.61), vec2(0.61, 0.79)) * b;
	n = vec3(mix(na.xy * 2.0 - 1.0, b, k), mix(na.b, nb.b, k));
}

void fragment() {
	vec2 p = world_pos.xz;
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	float dist = length(world_pos - eye);
	float broad = ex_fbm(p * 0.45 + 9.0, 3);
	float grit = ex_noise(p * 3.1);

	vec3 base;
	vec3 nh;
	float gravel = 0.0;
	float lawn = 0.0;
	if (single) {
		base = texture(earth_tex, p / scale.x).rgb * earth_tint;
		nh = texture(earth_nh, p / scale.x).rgb;
		nh.xy = nh.xy * 2.0 - 1.0;
	} else {
		vec3 cg, ng;
		layer(earth_tex, earth_nh, p / scale.x, broad, base, nh);
		base *= earth_tint;
		if (COLOR.r > 0.01) {
			layer(gravel_tex, gravel_nh, p / scale.y, broad, cg, ng);
			// The edge breaks up where stones have been kicked out of the path.
			gravel = smoothstep(0.42, 0.62, COLOR.r + (ng.z - nh.z) * 0.30 + (grit - 0.5) * 0.35 + (broad - 0.5) * 0.4);
			base = mix(base, cg * gravel_tint * (0.8 + 0.4 * broad), gravel);
			nh = mix(nh, ng, gravel);
		}
		if (COLOR.g > 0.01) {
			layer(lawn_tex, lawn_nh, p / scale.z, broad, cg, ng);
			lawn = smoothstep(0.38, 0.60, COLOR.g + (ng.z - nh.z) * 0.25 + (grit - 0.5) * 0.5 + (broad - 0.5) * 0.5) * (1.0 - gravel);
			base = mix(base, cg * lawn_tint, lawn);
			nh = mix(nh, ng, lawn);
		}
		// Rain has washed the soil darker in the hollows and pressed the paths.
		base *= 0.78 + 0.4 * broad;
	}
	vec2 slope = nh.xy * relief;

	// Water: a level that rises with the hollow, against the height of each stone.
	float hollow = gr_hollow(p) + (1.0 - COLOR.a) * 0.45 - lawn * 0.12;
	float level = (hollow - (0.62 - puddles * 0.3)) * 5.5;
	float pud = smoothstep(0.0, 0.16, level - nh.z * 0.9) * step(0.5, world_n.y);
	float damp = smoothstep(-0.7, 0.1, level - nh.z * 0.5);
	vec2 rings = dist < 24.0 && pud > 0.01 ? gr_ripples(p, TIME, 1.0) * smoothstep(24.0, 12.0, dist) : vec2(0.0);

	float open = COLOR.b;
	vec3 wet = base * mix(0.70, 0.46, damp) * mix(1.0, 0.45, pud);
	float rough = mix(mix(0.62, 0.40, damp), 0.04, pud);
	rough = mix(rough, max(rough, 0.6), lawn * (1.0 - pud));
	vec3 nw = normalize(world_n + vec3(slope.x, 0.0, -slope.y) * (1.0 - pud) + vec3(rings.x, 0.0, rings.y) * 0.9 * pud);
	ALBEDO = wet * mix(0.45, 1.0, open);
	ROUGHNESS = rough;
	SPECULAR = 0.5 * mix(0.4, 1.0, open);
	NORMAL = normalize((VIEW_MATRIX * vec4(nw, 0.0)).xyz);

	vec3 view_w = normalize(world_pos - eye);
	vec3 r = reflect(view_w, nw);
	float fres = gr_fresnel(view_w, nw);
	vec3 sky = pud > 0.05 ? mix(gr_clouds(r, flash, flash_dir), ex_sky(r, TIME, flash, flash_dir), pud) : gr_clouds(r, flash, flash_dir);
	EMISSION = (sky * fres * mix(0.18, 0.95, pud) + ex_sky_fill(nw, sky_fill) * wet * 2.0) * open;
	float shine = max(pud, single ? 0.8 : damp * gravel * 0.5) * open * open;
	if (shine > 0.02) {
		EMISSION += ex_lamp_mirror(world_pos, view_w, nw, rough) * shine;
	}
	FOG = vec4(EX_HAZE, ex_haze_amount(dist, haze));
}
