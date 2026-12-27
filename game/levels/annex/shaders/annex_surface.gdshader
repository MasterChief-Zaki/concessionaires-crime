shader_type spatial;
// Every plain surface of the annex: a tinted picture laid on from three sides, an optional painted dado with
// its dark line, and the baked bounce light (from the light map, or from the vertices of the small things).
// Only the sun and the few lamps are live, so the environment's own ambient light stays off.
render_mode cull_disabled;

uniform vec3 tint : source_color = vec3(0.8);
uniform sampler2D picture : source_color, filter_linear_mipmap_anisotropic, repeat_enable, hint_default_white;
uniform float metres = 2.0;
uniform float strength : hint_range(0.0, 1.0) = 0.0;
uniform float gloss_roughness : hint_range(0.0, 1.0) = 0.6;
uniform float metal : hint_range(0.0, 1.0) = 0.0;
uniform float through : hint_range(0.0, 1.0) = 0.0;
uniform bool dado = false;
uniform vec3 dado_paint : source_color = vec3(0.65, 0.72, 0.65);
uniform vec3 dado_line : source_color = vec3(0.17, 0.23, 0.21);
uniform bool mapped = false;
uniform sampler2D light_map : filter_linear, hint_default_black;
instance uniform float light_scale = 1.0;

varying vec3 place;
varying vec3 facing;
varying float height;
varying vec3 baked;

void vertex() {
	place = VERTEX;
	facing = NORMAL;
	height = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
	baked = COLOR.rgb * COLOR.rgb * 3.0;
}

vec3 laid(vec3 p, vec3 weight) {
	return texture(picture, p.zy).rgb * weight.x + texture(picture, p.xz).rgb * weight.y + texture(picture, p.xy).rgb * weight.z;
}

void fragment() {
	vec3 weight = pow(abs(normalize(facing)), vec3(6.0));
	weight /= weight.x + weight.y + weight.z;
	vec3 grain = laid(place / metres, weight) / max(textureLod(picture, vec2(0.5), 14.0).rgb, vec3(0.05));
	vec3 colour = tint;
	float amount = strength;
	ROUGHNESS = gloss_roughness;
	if (dado) {
		float edge = fwidth(height);
		float below = 1.0 - smoothstep(2.0 - edge, 2.0 + edge, height);
		float line = (1.0 - below) * (1.0 - smoothstep(2.035 - edge, 2.035 + edge, height));
		colour = mix(mix(tint, dado_line, line), dado_paint, below);
		float painted = max(below, line);
		amount = mix(strength, strength * 0.45, painted);
		ROUGHNESS = mix(gloss_roughness, 0.42, painted);
	}

	ALBEDO = clamp(colour * mix(vec3(1.0), grain, amount), 0.0, 1.0);
	METALLIC = metal;
	BACKLIGHT = ALBEDO * through;
	vec3 bounce = mapped ? texture(light_map, UV).rgb : baked;
	bounce = mix(bounce, vec3(dot(bounce, vec3(0.33))), 0.35); // the open sky's blue, held back as the eye does
	EMISSION = ALBEDO * bounce * light_scale * mix(1.0, 0.6, metal);
}
