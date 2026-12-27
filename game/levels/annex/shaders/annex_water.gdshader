shader_type spatial;
// Clear water: two layers of ripples drifting over each other. The bounce light is a constant, as there is no ambient.
render_mode cull_disabled, depth_draw_opaque, shadows_disabled, ambient_light_disabled;

uniform vec3 tint : source_color = vec3(0.52, 0.71, 0.67);
uniform float depth_alpha : hint_range(0.0, 1.0) = 0.45;
uniform sampler2D ripples : hint_normal, filter_linear_mipmap, repeat_enable;
uniform float sky = 1.0; // how much open sky it mirrors
uniform float metres = 1.2;
uniform float strength = 0.25;
uniform vec2 drift = vec2(0.02, 0.03);

varying vec3 place;

void vertex() {
	place = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 at = place.xz / metres;
	vec2 a = texture(ripples, at + TIME * drift).xy * 2.0 - 1.0;
	vec2 b = texture(ripples, at * 1.7 - TIME * drift.yx * 1.3).xy * 2.0 - 1.0;
	vec2 slope = (a + b) * 0.5 * strength;
	NORMAL = normalize(NORMAL + (VIEW_MATRIX * vec4(slope.x, 0.0, slope.y, 0.0)).xyz);
	ALBEDO = tint * 0.12;
	ROUGHNESS = 0.03;
	float grazing = 0.03 + 0.97 * pow(1.0 - clamp(abs(dot(NORMAL, VIEW)), 0.0, 1.0), 4.0);
	vec3 mirrored = (INV_VIEW_MATRIX * vec4(reflect(-VIEW, NORMAL), 0.0)).xyz;
	EMISSION = tint * 0.04 + sky * mix(vec3(0.62, 0.72, 0.80), vec3(0.06, 0.24, 0.62), clamp(mirrored.y, 0.0, 1.0)) * grazing;
	ALPHA = mix(depth_alpha, 0.95, grazing);
}
