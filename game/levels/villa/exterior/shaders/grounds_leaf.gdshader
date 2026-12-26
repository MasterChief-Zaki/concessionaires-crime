// Leaves of the villa's grounds: cards of real leaves (hedges, crowns, creepers, borders, fallen leaves).
// Wet, so they catch the lamps; thin, so light comes through. Vertex normals follow the plant's shape.
// Vertex colour: r how freely it flutters, g this spray's shade, b open (1) .. deep inside (0), a 1.
// Original implementation.
shader_type spatial;
render_mode cull_disabled, ambient_light_disabled, alpha_to_coverage;

#include "res://levels/villa/exterior/shaders/grounds_common.gdshaderinc"

uniform sampler2D leaf_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D leaf_nor : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 tint : source_color = vec3(1.0);
uniform float relief = 1.0;
uniform float roughness = 0.34;
uniform float through = 0.45;
/// Trees only: how far the crown leans in the wind, over tree_height.
uniform float sway = 0.0;
uniform float tree_height = 12.0;
uniform float flutter = 0.02;
uniform vec2 wind = vec2(0.8, 0.45);
/// How green the leaves stay in the dark: at night the eye loses their colour first.
uniform float vivid : hint_range(0.0, 1.0) = 0.72;
uniform float sky_fill = 2.5;
uniform float haze = 0.010;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;

void vertex() {
	vec3 offset = gr_sway(VERTEX, MODEL_MATRIX[3].xyz, tree_height, sway, wind, flutter, COLOR.r, TIME);
	VERTEX += (inverse(MODEL_MATRIX) * vec4(offset, 0.0)).xyz;
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec4 leaf = texture(leaf_tex, UV);
	ALPHA = leaf.a;
	ALPHA_SCISSOR_THRESHOLD = 0.42;
	ALPHA_ANTIALIASING_EDGE = 0.3;
	ALPHA_TEXTURE_COORDINATE = UV * vec2(textureSize(leaf_tex, 0));
	vec3 t = texture(leaf_nor, UV).xyz * 2.0 - 1.0;
	vec3 n = FRONT_FACING ? NORMAL : -NORMAL;
	n = normalize(TANGENT * t.x * relief + BINORMAL * t.y * relief + n * max(t.z, 0.25));
	NORMAL = n;
	float shade = 0.62 + 0.76 * COLOR.g;
	vec3 warm = mix(vec3(0.88, 1.0, 0.94), vec3(1.16, 1.0, 0.72), fract(COLOR.g * 3.7));
	vec3 base = leaf.rgb * tint * shade * warm;
	base = mix(vec3(dot(base, vec3(0.3, 0.6, 0.1))), base, vivid);
	float open = COLOR.b;
	ALBEDO = base * mix(0.25, 1.0, open);
	ROUGHNESS = roughness;
	SPECULAR = 0.5 * open;
	BACKLIGHT = base * through * open;
	vec3 nw = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	vec3 view_w = normalize(world_pos - eye);
	EMISSION = (ex_sky_fill(nw, sky_fill) * base * 2.0 + gr_clouds(reflect(view_w, nw), flash, flash_dir) * 0.14) * open * open;
	FOG = vec4(EX_HAZE, ex_haze_amount(length(world_pos - eye), haze));
}
