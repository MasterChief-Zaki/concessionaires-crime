// Full-screen grade over the 3D hall: keeps the menu corner dark enough to read,
// adds a soft vignette and a whisper of film grain. `rtl` mirrors the corner.
shader_type canvas_item;

uniform bool rtl = false;
uniform float corner_strength : hint_range(0.0, 1.0) = 0.82;
uniform float vignette_strength : hint_range(0.0, 1.0) = 0.7;
uniform float dim : hint_range(0.0, 1.0) = 0.0;
uniform float grain : hint_range(0.0, 0.2) = 0.035;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

void fragment() {
	vec2 uv = UV;
	if (rtl) {
		uv.x = 1.0 - uv.x;
	}
	float aspect = 16.0 / 9.0;
	// Pool of shadow behind the menu (bottom, start side).
	vec2 c = (uv - vec2(0.0, 1.0)) * vec2(aspect * 0.62, 1.0);
	float corner = 1.0 - smoothstep(0.1, 0.95, length(c));
	// Soft band down the start edge, and a little at the top for the title.
	float band = 1.0 - smoothstep(0.0, 0.38, uv.x);
	float top = (1.0 - smoothstep(0.0, 0.3, uv.y)) * (1.0 - smoothstep(0.0, 0.55, uv.x));
	vec2 v = (UV - 0.5) * vec2(aspect, 1.0);
	float vig = smoothstep(0.55, 1.25, length(v));
	float a = corner * corner_strength + band * 0.35 + top * 0.35 + vig * vignette_strength;
	a = clamp(a, 0.0, 0.94);
	a = mix(a, 0.94, dim * 0.7);
	float g = hash(floor(FRAGCOORD.xy) + vec2(fract(TIME * 7.13) * 911.0, fract(TIME * 3.7) * 577.0));
	vec3 tint = vec3(0.012, 0.009, 0.007);
	COLOR = vec4(tint + (g - 0.5) * grain, clamp(a + (g - 0.5) * grain * 0.6, 0.0, 1.0));
}
