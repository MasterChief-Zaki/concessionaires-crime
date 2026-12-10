// Screen finish for the villa, drawn over the 3D view and under the HUD: a soft lens vignette
// and fine, moving film grain, so the rooms sit in the same photographic frame as the menu.
shader_type canvas_item;
render_mode blend_mul, unshaded;

uniform float vignette_strength : hint_range(0.0, 1.0) = 0.42;
uniform float vignette_softness : hint_range(0.1, 2.0) = 0.85;
uniform float grain_amount : hint_range(0.0, 0.2) = 0.045;
uniform float grain_fps : hint_range(1.0, 60.0) = 24.0;

float hash(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

void fragment() {
	vec2 uv = SCREEN_UV - 0.5;
	uv.x *= SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x * 0.62;
	float d = length(uv);
	float vignette = 1.0 - vignette_strength * smoothstep(0.18, 0.18 + vignette_softness, d);
	float frame = floor(TIME * grain_fps);
	float n = hash(FRAGCOORD.xy + frame * vec2(37.0, 91.0)) + hash(FRAGCOORD.xy * 1.7 + frame * 13.0) - 1.0;
	COLOR = vec4(vec3(vignette * (1.0 + n * grain_amount)), 1.0);
}
