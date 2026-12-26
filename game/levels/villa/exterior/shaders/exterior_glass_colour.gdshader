// Coloured glass set in plaster or lead (qamariyyat), lit from behind: the crown, the clerestories, the
// fanlights and every lantern. The atlas gives the panes; their leads are black. UV is the place in the
// atlas; UV2 runs 0..1 across the light, which is brightest a little below its middle, where the lamp is.
// Original implementation.
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform sampler2D atlas : source_color, hint_default_white, filter_linear_mipmap_anisotropic;
uniform float glow = 2.6;
/// Share of the light that reaches the rim of the pane.
uniform float rim : hint_range(0.0, 1.0) = 0.35;
uniform float haze = 0.010;
uniform float flash = 0.0;

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	vec3 glass = texture(atlas, UV).rgb;
	float pane = smoothstep(0.004, 0.05, max(glass.r, max(glass.g, glass.b)));
	vec2 c = (UV2 - vec2(0.5, 0.45)) * 2.0;
	float body = mix(rim, 1.0, exp(-dot(c, c) * 1.3));
	// Old glass: uneven, and the flame behind it never quite still.
	vec2 wp = vec2(world_pos.x + world_pos.z, world_pos.y);
	float uneven = 0.75 + 0.5 * ex_noise(wp * 23.0);
	float breath = 0.97 + 0.03 * sin(TIME * 2.1 + world_pos.x) * sin(TIME * 0.83 + world_pos.z);
	vec3 n = normalize(world_n + (vec3(ex_noise(wp * 17.0), ex_noise(wp * 17.0 + 9.0), ex_noise(wp * 17.0 + 4.0)) - 0.5) * 0.22 * pane);
	ALBEDO = mix(vec3(0.03, 0.025, 0.02), glass * 0.08, pane);
	ROUGHNESS = mix(0.6, 0.12, pane);
	SPECULAR = 0.5;
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	EMISSION = glass * glow * body * uneven * breath + vec3(0.5, 0.58, 0.8) * flash * 0.01;
	FOG = vec4(EX_HAZE, ex_haze_amount(length(world_pos - eye), haze) * (1.0 - clamp(glow * 0.2, 0.0, 0.6)));
}
