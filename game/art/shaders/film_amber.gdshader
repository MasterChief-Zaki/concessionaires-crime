// The whole picture inside the last drops of champagne: amber, lighter where the lamp comes through, with slow folds
// of light in it and soft bubbles going up. The opening film goes into one glass and comes out of another through it.
shader_type canvas_item;
render_mode blend_mix, unshaded;

uniform vec3 pale : source_color = vec3(0.93, 0.62, 0.22);
uniform vec3 mid : source_color = vec3(0.62, 0.31, 0.055);
uniform vec3 deep : source_color = vec3(0.2, 0.075, 0.012);
uniform float amount : hint_range(0.0, 1.0) = 0.0;
// From the amber of a last drop to the pale gold of a full glass.
uniform float turned : hint_range(0.0, 1.0) = 0.0;
// Seconds of the film, so a moment always looks the same.
uniform float at = 0.0;

float hash(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

float noise(vec2 p) {
	vec2 cell = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(cell), hash(cell + vec2(1.0, 0.0)), f.x), mix(hash(cell + vec2(0.0, 1.0)), hash(cell + vec2(1.0, 1.0)), f.x), f.y);
}

float bubbles(vec2 p, float scale, float speed) {
	vec2 q = vec2(p.x * scale, p.y * scale + at * speed);
	vec2 cell = floor(q);
	vec2 f = fract(q) - 0.5;
	float pick = hash(cell);
	vec2 off = (vec2(hash(cell + 7.0), hash(cell + 13.0)) - 0.5) * 0.5;
	float size = 0.07 + 0.13 * hash(cell + 3.0);
	float d = length(f - off);
	float ring = smoothstep(size, size * 0.45, d) * (0.55 + 0.45 * smoothstep(size * 0.2, size * 0.8, d));
	return ring * step(0.62, pick);
}

void fragment() {
	vec2 p = SCREEN_UV - vec2(0.5);
	p.x *= SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;

	// Light comes through from above and to the left, and falls off into the depth of the wine.
	float light = 1.0 - smoothstep(0.0, 1.05, length((p - vec2(-0.16, -0.12)) * vec2(0.72, 1.0)));
	vec2 warp = vec2(noise(p * 2.1 + at * 0.21), noise(p * 2.1 + 9.0 - at * 0.17));
	float folds = noise(p * 3.2 + warp * 2.6 + vec2(0.0, at * 0.3));
	float veil = pow(1.0 - abs(folds * 2.0 - 1.0), 5.0);
	float tone = clamp(light * 0.95 + (folds - 0.5) * 0.28 + veil * 0.16 * light, 0.0, 1.0);

	vec3 wine = mix(deep, mid, smoothstep(0.0, 0.5, tone));
	wine = mix(wine, pale, smoothstep(0.42, 1.0, tone));
	float rising = bubbles(p, 3.1, 0.55) * 0.5 + bubbles(p + 4.0, 5.7, 0.95) * 0.35 + bubbles(p + 9.0, 11.0, 1.5) * 0.25;
	wine += vec3(1.0, 0.78, 0.4) * rising * (0.12 + 0.3 * light);

	vec3 full = mix(vec3(0.5, 0.33, 0.1), vec3(0.93, 0.8, 0.42), smoothstep(-0.2, 0.9, tone));
	wine = mix(wine, full, turned * 0.75);

	COLOR = vec4(min(wine, vec3(1.0)), amount);
}
