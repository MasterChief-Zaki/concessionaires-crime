// Cut stone laid on the ground: the forecourt's flags, its star, kerbs and edging. Each stone is a piece
// of the mesh with its own tone; water stands across stones and joints alike. World-space.
// Vertex colour: r this stone's tone, g 0 pale limestone .. 1 dark basalt, b open (1) .. tucked away (0),
// a face (1) .. chipped edge and joint (0). Original implementation.
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#define WET_LAMPS
#include "res://levels/villa/exterior/shaders/grounds_common.gdshaderinc"

uniform sampler2D stone_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D stone_nh : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float scale = 1.3;
uniform vec3 pale : source_color = vec3(0.68, 0.62, 0.52);
uniform vec3 dark : source_color = vec3(0.40, 0.38, 0.36);
uniform float relief = 0.5;
uniform float puddles = 0.5;
uniform float moss = 0.5;
uniform float sky_fill = 2.4;
uniform float haze = 0.010;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 n = normalize(world_n);
	vec3 a = abs(n);
	vec2 p = world_pos.xz;
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	float dist = length(world_pos - eye);
	// Each stone was cut from another part of the bed: shift the texture by its tone.
	vec2 off = vec2(COLOR.r * 7.3, COLOR.r * 3.1);
	vec2 q = (a.y > 0.5 ? p : (a.x > a.z ? world_pos.zy : world_pos.xy)) / scale + off;
	vec3 tex = texture(stone_tex, q).rgb;
	vec3 nh = texture(stone_nh, q).rgb;
	vec2 s = (nh.xy * 2.0 - 1.0) * relief;

	vec3 stone = mix(pale, dark, COLOR.g) * (0.72 + 0.5 * COLOR.r);
	// Limestone varies from grey to honey, basalt hardly at all.
	stone *= mix(vec3(1.0), mix(vec3(0.92, 0.98, 1.06), vec3(1.10, 1.0, 0.86), fract(COLOR.r * 5.7)), 1.0 - COLOR.g * 0.7);
	vec3 base = stone * tex * 1.55;
	float broad = ex_fbm(p * 0.6 + 4.0, 3);
	base *= 0.80 + 0.35 * broad;
	// Walked pale down the middle, green and black where nobody treads.
	float seam = 1.0 - COLOR.a;
	float green = clamp(seam * 0.9 + (1.0 - COLOR.b) * 0.9 + smoothstep(0.55, 0.75, broad) * 0.35, 0.0, 1.0) * moss;
	base = mix(base, vec3(0.075, 0.095, 0.045) * (0.5 + tex.r), green * smoothstep(0.25, 0.7, nh.b * 0.4 + ex_noise(p * 11.0) * 0.7 + seam * 0.3));
	base *= 1.0 - 0.5 * seam;

	float flat_top = step(0.5, n.y);
	float hollow = gr_hollow(p);
	float level = (hollow - (0.62 - puddles * 0.3)) * 9.0;
	float pud = smoothstep(0.0, 0.25, level - nh.b * 0.25 + seam * 0.6) * flat_top;
	float film = smoothstep(-1.6, 0.0, level);
	vec2 rings = dist < 24.0 && pud > 0.01 ? gr_ripples(p, TIME, 1.0) * smoothstep(24.0, 12.0, dist) : vec2(0.0);

	vec3 bend = a.y > 0.5 ? vec3(s.x, 0.0, -s.y) : (a.x > a.z ? vec3(0.0, s.y, s.x) : vec3(s.x, s.y, 0.0));
	vec3 nw = normalize(mix(n + bend * (1.0 - 0.6 * film), vec3(0.0, 1.0, 0.0), pud * 0.92) + vec3(rings.x, 0.0, rings.y) * 0.9 * pud);
	float open = COLOR.b;
	vec3 wet = base * mix(0.62, 0.46, film) * mix(1.0, 0.7, pud);
	ALBEDO = wet * mix(0.4, 1.0, open);
	ROUGHNESS = mix(mix(0.40, 0.24, film) + seam * 0.2 + nh.b * 0.06, 0.03, pud);
	SPECULAR = 0.5 * mix(0.35, 1.0, open);
	NORMAL = normalize((VIEW_MATRIX * vec4(nw, 0.0)).xyz);

	vec3 view_w = normalize(world_pos - eye);
	vec3 r = reflect(view_w, nw);
	float fres = gr_fresnel(view_w, nw);
	vec3 sky = pud > 0.05 ? mix(gr_clouds(r, flash, flash_dir), ex_sky(r, TIME, flash, flash_dir), pud) : gr_clouds(r, flash, flash_dir);
	EMISSION = (sky * fres * mix(0.4, 0.95, max(film * 0.6, pud)) + ex_sky_fill(nw, sky_fill) * wet * 2.0) * open;
	if (flat_top > 0.5) {
		EMISSION += ex_lamp_mirror(world_pos, view_w, nw, ROUGHNESS) * open * open;
	}
	FOG = vec4(EX_HAZE, ex_haze_amount(dist, haze));
}
