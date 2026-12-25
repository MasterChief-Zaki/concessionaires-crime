// The ghost spectacles' rolled gold: pale and polished where a thumb finds it, brassy on worn edges, with a
// little verdigris in the crevices. Always solid, so the wire skeleton shows through a spectral frame.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

#include "ghost_glasses.gdshaderinc"

uniform sampler2D wear : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 gold : source_color = vec3(0.94, 0.81, 0.66);
uniform vec3 brass : source_color = vec3(0.72, 0.50, 0.27);
uniform vec3 verdigris : source_color = vec3(0.16, 0.24, 0.17);
uniform float polish : hint_range(0.0, 1.0) = 0.2;

varying vec3 at;

void vertex() {
	at = VERTEX;
}

void fragment() {
	vec3 grain = texture(mottle, in_block(at) * 2.0).rgb;
	float along = COLOR.b > 0.0 ? COLOR.b : clamp(abs(at.x) / 0.074, 0.0, 1.0);
	// The wire arrives ahead of the plastic.
	float here = arrived(along, grain.b, 1.5);
	float trail = trailing(COLOR.b, grain.b);
	// A solid wire cannot fade, so where the temples run out it is stippled away.
	float stipple = fract(52.9829189 * fract(dot(floor(FRAGCOORD.xy), vec2(0.06711056, 0.00583715))));
	if (here <= 0.0 || trail <= stipple * 0.98) {
		discard;
	}

	vec3 marks = texture(wear, UV).rgb;
	float worn = clamp(COLOR.g * smoothstep(0.35, 0.75, grain.b) + marks.b * 0.25, 0.0, 1.0);
	float dirt = smoothstep(0.35, 0.95, 1.0 - COLOR.r);
	float green = dirt * smoothstep(0.55, 0.85, grain.b);
	NORMAL_MAP = vec3(marks.rg, 1.0);
	NORMAL_MAP_DEPTH = 0.2;
	ALBEDO = mix(mix(gold, brass, worn * 0.6), verdigris, green * 0.7) * mix(1.0, 0.45, dirt);
	METALLIC = 1.0 - green * 0.6;
	ROUGHNESS = clamp(polish + marks.b * 0.3 + worn * 0.12 + dirt * 0.35, 0.05, 1.0);
	SPECULAR = 0.5;
	AO = mix(1.0, COLOR.r, 0.8);
	AO_LIGHT_AFFECT = 0.4;

	float facing = dot(NORMAL, VIEW);
	float rim = edge_light(facing, fwidth(facing));
	float seam = (1.0 - smoothstep(0.0, 0.12, here)) * (1.0 - step(1.0, presence));
	vec3 glow = mix(lamp_color, breath_color, 0.55) * gold;
	EMISSION = glow * ((0.02 + rim * 0.22) * ghost + (0.03 + 0.8 * rim) * ghost * ghost + warmth * 0.08)
			+ mix(lamp_color, vec3(1.0), 0.35) * ALBEDO * eyeshine(at) * 0.5
			+ lamp_color * seam * 3.0;
}
