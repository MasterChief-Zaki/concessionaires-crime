shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

// Velvet. Looking straight into the pile the eye goes down between the hairs and finds the deep colour; where the cloth turns
// away it meets their tips, and the dye shows. Nearly no gloss: the light goes into it.
uniform sampler2D pile_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_texture : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec4 dye : source_color = vec4(0.05, 0.35, 0.22, 1.0);
uniform vec4 deep : source_color = vec4(0.02, 0.19, 0.12, 1.0);
uniform float normal_scale : hint_range(0.0, 2.0) = 0.5;
uniform float sheen : hint_range(0.0, 1.0) = 0.35;

const vec3 LUMA = vec3(0.2126, 0.7152, 0.0722);

void fragment() {
	float turned = 1.0 - clamp(dot(normalize(NORMAL), VIEW), 0.0, 1.0);
	float nap = dot(texture(pile_texture, UV).rgb, LUMA) / max(dot(dye.rgb, LUMA) * 0.52, 0.0001);
	vec3 colour = mix(deep.rgb, dye.rgb, 0.45 + 0.50 * pow(turned, 1.6));
	colour = mix(colour, vec3(dot(colour, LUMA)), 0.18) * (1.0 + sheen * pow(turned, 4.0));
	ALBEDO = colour * mix(1.0, nap, 0.9) * COLOR.rgb;
	NORMAL_MAP = texture(normal_texture, UV).rgb;
	NORMAL_MAP_DEPTH = normal_scale;
	ROUGHNESS = 0.95;
	SPECULAR = 0.08;
}
