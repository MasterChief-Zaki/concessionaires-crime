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
/// The middle of the lit room behind it.
uniform vec3 room_at = vec3(0.0, 7.0, 6.2);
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

	// The room: two hanging lamps some way behind the screen, their light dying away to the corners and the foot.
	vec3 c = world_pos + (side * d.x + vec3(0.0, d.y, 0.0)) / d.z * 0.8 - room_at;
	float along = dot(c, vec3(1.0, 0.0, 1.0) * vec3(abs(side.x), 0.0, abs(side.z)));
	vec2 a = (vec2(along, c.y) - vec2(-0.85, 0.35)) / vec2(0.95, 1.05);
	vec2 b2 = (vec2(along, c.y) - vec2(0.95, 0.0)) / vec2(0.85, 0.95);
	float pool = 0.16 + 1.15 * exp(-dot(a, a)) + 0.95 * exp(-dot(b2, b2));
	pool *= 0.8 + 0.4 * ex_noise(vec2(along, c.y) * 1.6 + 3.0);
	vec3 room = lamp * glow * pool;
	vec3 seen = mix(room, room * 0.10, back);

	vec3 timber = wood * (0.7 + 0.6 * dot(front.rgb, vec3(3.0)));
	// Light wraps round the turned balls; the lantern of the porch and the wet court light them from below.
	vec3 lit_wood = timber * 0.35 * (0.4 + 0.6 * min(pool, 1.5)) + lamp * glow * 0.035 * pool;
	vec3 below = vec3(1.0, 0.64, 0.36) * timber * 0.16 * step(0.1, glow) * (1.1 - 0.5 * smoothstep(5.0, 8.7, world_pos.y));
	ALBEDO = mix(vec3(0.01), timber, front.a);
	ROUGHNESS = 0.55;
	SPECULAR = 0.4 * front.a;
	EMISSION = mix(seen, lit_wood * glow * 0.4 + ex_sky_fill(n, sky_fill) * timber * 2.0 + below, front.a)
		+ vec3(0.5, 0.58, 0.8) * flash * 0.02 * front.a;
	float dist = length(world_pos - eye);
	FOG = vec4(EX_HAZE, ex_haze_amount(dist, haze) * (1.0 - clamp(glow * 0.25, 0.0, 0.45)));
}
