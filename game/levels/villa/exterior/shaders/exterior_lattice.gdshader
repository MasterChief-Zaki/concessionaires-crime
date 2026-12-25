// Turned-wood lattice (mashrabiya) with a room or the dark behind it: two layers a hand apart, so it
// moves as one walks past, over a soft lamplight. Opaque, so it neither shimmers far off nor sorts badly.
// The mesh gives UV in metres. Original implementation.
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform sampler2D lattice_tex : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
/// Metres per repeat of the texture (four balls across), for the front layer.
uniform float lattice_scale = 0.44;
uniform float gap = 0.10;
uniform float glow = 1.8;
uniform vec3 lamp : source_color = vec3(1.0, 0.6, 0.28);
uniform vec3 wood : source_color = vec3(0.16, 0.085, 0.05);
uniform float sky_fill = 1.2;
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
	vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), n));
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	vec3 v = normalize(world_pos - eye);
	vec3 d = vec3(dot(v, side), v.y, max(-dot(v, n), 0.12));
	vec2 dx = dFdx(UV);
	vec2 dy = dFdy(UV);
	float s = lattice_scale;
	vec4 front = textureGrad(lattice_tex, UV / s, dx / s, dy / s);
	vec2 b = UV + d.xy / d.z * gap;
	float s2 = s * 1.35;
	float back = textureGrad(lattice_tex, b / s2 + 0.31, dx / s2, dy / s2).a;

	// The room: a warm pool of light that falls off towards the corners.
	vec2 c = UV + d.xy / d.z * 0.8;
	float pool = 0.55 + 0.45 * ex_noise(c * 0.9 + 3.0);
	float up = 0.8 + 0.25 * sin(world_pos.y * 0.9);
	vec3 room = lamp * glow * pool * up;
	vec3 seen = mix(room, room * 0.10, back);

	vec3 timber = wood * (0.7 + 0.6 * dot(front.rgb, vec3(3.0)));
	// Light wraps round the turned balls.
	vec3 lit_wood = timber * 0.35 + lamp * glow * 0.035;
	ALBEDO = mix(vec3(0.01), timber, front.a);
	ROUGHNESS = 0.55;
	SPECULAR = 0.4 * front.a;
	EMISSION = mix(seen, lit_wood * glow * 0.4 + ex_sky_fill(n, sky_fill) * timber * 2.0, front.a)
		+ vec3(0.5, 0.58, 0.8) * flash * 0.02 * front.a;
	float dist = length(world_pos - eye);
	FOG = vec4(EX_HAZE, ex_haze_amount(dist, haze) * (1.0 - clamp(glow * 0.25, 0.0, 0.45)));
}
