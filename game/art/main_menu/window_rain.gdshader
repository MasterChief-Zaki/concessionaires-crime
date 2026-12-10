// Night sky seen through rain-streaked glass. Unshaded: the glass is a light
// source in its own right (bloom picks it up). Original implementation:
// static beads plus running drops in random columns refract the sky behind.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;

uniform vec3 sky_top : source_color = vec3(0.16, 0.22, 0.34);
uniform vec3 sky_low : source_color = vec3(0.035, 0.045, 0.075);
uniform vec3 moon_color : source_color = vec3(0.82, 0.88, 1.0);
uniform vec2 moon_pos = vec2(0.66, 0.28);
uniform float brightness = 1.6;
uniform float flash = 0.0;
uniform float rain_speed = 1.0;

float hash11(float p) {
	p = fract(p * 0.1031);
	p *= p + 33.33;
	p *= p + p;
	return fract(p);
}

vec3 hash32(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	p3 += dot(p3, p3.yxz + 33.33);
	return fract((p3.xxy + p3.yzz) * p3.zyx);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash32(i).x;
	float b = hash32(i + vec2(1.0, 0.0)).x;
	float c = hash32(i + vec2(0.0, 1.0)).x;
	float d = hash32(i + vec2(1.0, 1.0)).x;
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
	float s = 0.0;
	float a = 0.5;
	for (int i = 0; i < 5; i++) {
		s += a * vnoise(p);
		p *= 2.03;
		a *= 0.5;
	}
	return s;
}

// Beads that sit on the glass, fading in and out. Returns offset (xy) and mask (z).
vec3 beads(vec2 uv, float t) {
	vec2 g = uv * vec2(26.0, 40.0);
	vec2 id = floor(g);
	vec2 f = fract(g) - 0.5;
	vec3 n = hash32(id);
	vec2 p = (n.xy - 0.5) * 0.6;
	vec2 d = f - p;
	float r = 0.12 + 0.18 * n.z;
	float life = fract(t * 0.05 + n.z * 7.0);
	float fade = smoothstep(0.0, 0.1, life) * smoothstep(1.0, 0.6, life);
	float m = smoothstep(r, r * 0.6, length(d)) * fade * step(0.45, n.x);
	return vec3(d * m * 2.0, m);
}

// Drops that run down in columns, leaving a thin wet trail above them.
vec3 runners(vec2 uv, float t, float cols, float seed) {
	float x = uv.x * cols;
	float col = floor(x);
	float fx = fract(x) - 0.5;
	float h = hash11(col * 13.7 + seed);
	if (h < 0.35) {
		return vec3(0.0);
	}
	float speed = 0.08 + 0.12 * hash11(col * 7.1 + seed * 3.0);
	float head = fract(-t * speed * rain_speed + hash11(col * 3.3 + seed));
	float y = uv.y;
	float wobble = sin(y * 40.0 + col) * 0.08;
	float dx = fx - wobble - (h - 0.5) * 0.4;
	float dy = (y - head) * cols * 0.55;
	float drop = smoothstep(0.32, 0.12, length(vec2(dx, dy * 1.4)));
	float trail = smoothstep(0.1, 0.03, abs(dx)) * step(y, head) * smoothstep(head - 0.35, head, y) * 0.5;
	float m = max(drop, trail);
	return vec3(vec2(dx, dy * 0.2) * drop * 0.6, m);
}

void fragment() {
	vec2 uv = UV;
	float t = TIME;
	vec3 b = beads(uv, t);
	vec3 r1 = runners(uv, t, 22.0, 1.0);
	vec3 r2 = runners(uv + vec2(0.013, 0.0), t * 1.3, 37.0, 9.0);
	vec2 offs = b.xy * 0.05 + (r1.xy + r2.xy) * 0.05;
	float wet = clamp(b.z + r1.z + r2.z, 0.0, 1.0);

	vec2 s = uv + offs;
	// Sky: gradient, slow clouds, a moon softened by cloud, falling rain beyond.
	vec3 sky = mix(sky_top, sky_low, smoothstep(0.0, 1.0, s.y));
	float clouds = fbm(s * vec2(2.5, 4.0) + vec2(t * 0.012, 0.0));
	float md = length((s - moon_pos) * vec2(1.0, 1.6));
	float halo = exp(-md * 5.5) * 0.9 + exp(-md * 22.0) * 0.8;
	float disc = smoothstep(0.075, 0.065, md);
	sky += moon_color * (halo * (1.1 - clouds * 0.6) + disc * (1.2 - clouds * 0.9));
	sky *= 0.65 + 0.55 * clouds;
	float streak = step(0.92, hash11(floor(s.x * 180.0) + floor(s.y * 6.0 - t * 9.0) * 17.0));
	sky += vec3(0.06, 0.07, 0.09) * streak * fract(s.y * 6.0 - t * 9.0);
	// Water catches the light at its edges.
	sky += moon_color * wet * 0.08;
	sky += vec3(0.75, 0.82, 1.0) * flash * (0.6 + 0.4 * clouds);
	ALBEDO = sky * brightness;
}
