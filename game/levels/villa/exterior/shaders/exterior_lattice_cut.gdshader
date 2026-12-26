// The same turned-wood lattice, open to whatever is behind it (screens, the garden kiosk): cut out by
// alpha. The mesh gives UV in metres. Original implementation.
shader_type spatial;
render_mode cull_disabled, ambient_light_disabled, depth_prepass_alpha;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform sampler2D lattice_tex : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float lattice_scale = 0.44;
uniform vec3 wood : source_color = vec3(0.16, 0.085, 0.05);
uniform float sky_fill = 1.2;
uniform float haze = 0.010;
uniform float flash = 0.0;

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec4 t = texture(lattice_tex, UV / lattice_scale);
	vec3 timber = wood * (0.7 + 0.6 * dot(t.rgb, vec3(3.0)));
	ALBEDO = timber;
	ROUGHNESS = 0.5;
	SPECULAR = 0.4;
	EMISSION = ex_sky_fill(normalize(world_n), sky_fill) * timber * 2.0 + timber * vec3(0.5, 0.58, 0.8) * flash * 0.1;
	ALPHA = t.a;
	ALPHA_SCISSOR_THRESHOLD = 0.45;
	FOG = vec4(EX_HAZE, ex_haze_amount(length(world_pos - INV_VIEW_MATRIX[3].xyz), haze));
}
