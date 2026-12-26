// A figure of the shadow theatre: a flat sheet of dyed hide, cut away where its picture is white.
shader_type spatial;
render_mode cull_disabled;

uniform sampler2D figures : source_color, filter_linear_mipmap, repeat_disable;

void fragment() {
	vec3 hide = texture(figures, UV).rgb;
	if (min(hide.r, min(hide.g, hide.b)) > 0.80) {
		discard;
	}
	ALBEDO = hide * 0.5 + 0.01;
	ROUGHNESS = 0.6;
	BACKLIGHT = hide * 0.4;
}
