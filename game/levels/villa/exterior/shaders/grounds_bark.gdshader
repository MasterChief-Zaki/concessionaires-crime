// Trunks, limbs, stems and palm fronds of the villa's grounds: solid parts that sway with their leaves
// (grounds_leaf.gdshader). Bark comes from the texture set over the mesh's UVs, in metres.
// Vertex colour: r how freely it flutters, g 0 bark .. 1 the second colour (a palm's green shaft, dead
// fronds), b open (1) .. tucked away (0), a this part's shade. Original implementation.
shader_type spatial;
render_mode cull_disabled, ambient_light_disabled;

#include "res://levels/villa/exterior/shaders/grounds_common.gdshaderinc"

uniform sampler2D bark_tex : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D bark_nh : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
/// Leave the textures out (fronds): plain colour with a rib down the middle of the UVs.
uniform bool frond = false;
uniform vec2 scale = vec2(1.0, 1.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform vec3 second : source_color = vec3(0.16, 0.24, 0.10);
uniform float relief = 1.0;
uniform float moss = 0.4;
uniform float sway = 0.0;
uniform float tree_height = 12.0;
uniform float flutter = 0.0;
uniform vec2 wind = vec2(0.8, 0.45);
uniform float sky_fill = 3.0;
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
	vec3 n = FRONT_FACING ? NORMAL : -NORMAL;
	vec3 base;
	float rough;
	float open = COLOR.b;
	if (frond) {
		base = mix(tint, second, COLOR.g) * (0.55 + 0.9 * COLOR.a);
		base *= 0.85 + 0.3 * smoothstep(0.10, 0.0, abs(UV.x - 0.5));
		rough = 0.36;
		BACKLIGHT = base * 0.5 * open;
	} else {
		vec3 t = texture(bark_nh, UV / scale).rgb;
		vec2 s = (t.xy * 2.0 - 1.0) * relief * (1.0 - COLOR.g * 0.85);
		n = normalize(TANGENT * s.x + BINORMAL * s.y + n);
		base = texture(bark_tex, UV / scale).rgb * tint * (0.6 + 0.8 * COLOR.a);
		base = mix(base, second * (0.8 + 0.4 * t.b), COLOR.g);
		vec3 nw0 = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
		// Moss on the side the rain comes from, and water running down the grain.
		float wind_side = clamp(dot(nw0, normalize(vec3(-0.6, 0.35, -0.7))) * 0.8 + 0.2, 0.0, 1.0);
		base = mix(base, vec3(0.085, 0.105, 0.045), moss * wind_side * smoothstep(0.4, 0.75, ex_fbm(world_pos.xz * 3.0 + world_pos.y * 2.0, 3)) * (1.0 - COLOR.g));
		base *= 0.45 + 0.65 * t.b;
		base *= mix(0.85, 0.95, COLOR.g);
		rough = mix(0.52, 0.30, COLOR.g);
	}
	NORMAL = n;
	ALBEDO = base * mix(0.3, 1.0, open);
	ROUGHNESS = rough;
	SPECULAR = 0.5 * open;
	vec3 nw = normalize((INV_VIEW_MATRIX * vec4(n, 0.0)).xyz);
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	vec3 view_w = normalize(world_pos - eye);
	EMISSION = (ex_sky_fill(nw, sky_fill) * base * 2.0
		+ gr_clouds(reflect(view_w, nw), flash, flash_dir) * gr_fresnel(view_w, nw) * 0.35) * open * open;
	FOG = vec4(EX_HAZE, ex_haze_amount(length(world_pos - eye), haze));
}
