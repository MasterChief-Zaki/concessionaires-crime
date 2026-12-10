// Shared helpers for the villa's exterior: hashes, value noise, the night sky over Zamalek
// (also used for reflections in the river and on wet stone) and the rain haze that gives
// the outside its depth. Original implementation.

float ex_hash11(float p) {
	p = fract(p * 0.1031);
	p *= p + 33.33;
	p *= p + p;
	return fract(p);
}

float ex_hash21(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

vec3 ex_hash32(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	p3 += dot(p3, p3.yxz + 33.33);
	return fract((p3.xxy + p3.yzz) * p3.zyx);
}

float ex_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = ex_hash21(i);
	float b = ex_hash21(i + vec2(1.0, 0.0));
	float c = ex_hash21(i + vec2(0.0, 1.0));
	float d = ex_hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float ex_fbm(vec2 p, int octaves) {
	float s = 0.0;
	float a = 0.5;
	for (int i = 0; i < octaves; i++) {
		s += a * ex_noise(p);
		p = mat2(vec2(1.6, 1.2), vec2(-1.2, 1.6)) * p;
		a *= 0.5;
	}
	return s;
}

// The colour the rain haze tends to with distance: a cool blue-grey, warmed a little low
// down by the city's lamps.
const vec3 EX_HAZE = vec3(0.034, 0.038, 0.048);
const vec3 EX_CITY_GLOW = vec3(0.32, 0.18, 0.085);

// Night sky over Zamalek in the rain: low, heavy cloud lit from below by the city, brightest
// towards downtown (east and south-east), darkest overhead and over the river. flash lights
// the cloud from inside around flash_dir. Directions below the horizon return the haze.
vec3 ex_sky(vec3 dir, float t, float flash, vec3 flash_dir) {
	dir = normalize(dir);
	float el = dir.y;
	vec2 az = normalize(dir.xz + vec2(1e-5));
	// City glow: strongest low over the town, east and south-east; weaker over the Nile (north).
	float town = 0.55 + 0.45 * dot(az, normalize(vec2(0.75, 0.66)));
	town *= 1.0 - 0.35 * smoothstep(0.2, 1.0, -az.y);
	float low = exp(-max(el, 0.0) * 5.5);
	vec3 base = mix(vec3(0.012, 0.015, 0.022), EX_HAZE * 1.25, low);
	base += EX_CITY_GLOW * town * low * 0.32;

	// A low cloud deck, drifting from the north-west, compressed towards the horizon.
	vec2 uv = dir.xz / (max(el, 0.0) + 0.07) * 0.85;
	vec2 drift = vec2(0.010, 0.006) * t;
	float c1 = ex_fbm(uv * 0.9 + drift, 6);
	float c2 = ex_fbm(uv * 2.7 - drift * 1.6 + 3.1, 4);
	float density = smoothstep(0.32, 0.72, c1 * 0.85 + c2 * 0.3);
	// Undersides lit by the town: warm low down, a cold grey overhead; rag-edged gaps between.
	float under = town * (0.3 + 0.7 * low);
	vec3 lit = mix(vec3(0.045, 0.05, 0.062), EX_CITY_GLOW * 0.75 + vec3(0.035, 0.03, 0.03), under);
	float shade = 0.5 + 0.6 * ex_fbm(uv * 4.5 + drift * 2.3, 3);
	vec3 col = mix(base * 0.7, lit * shade, density);
	// Lightning inside the cloud: soft, broad, never a bolt.
	float fa = max(dot(dir, normalize(flash_dir)), 0.0);
	float f = flash * (pow(fa, 6.0) * 0.45 + pow(fa, 1.5) * 0.07) * (0.12 + density * shade);
	col += vec3(0.5, 0.58, 0.8) * f;

	// Below the horizon: the haze, never a black void.
	float below = smoothstep(0.0, -0.06, el);
	col = mix(col, EX_HAZE * (1.0 + 0.5 * town) + EX_CITY_GLOW * town * 0.06, below);
	return col;
}

// How much rain haze lies between the eye and a point d metres away.
float ex_haze_amount(float d, float density) {
	return 1.0 - exp(-max(d - 4.0, 0.0) * density);
}

// Cool skylight on the tops of things, so nothing outside is flat black.
vec3 ex_sky_fill(vec3 world_normal, float amount) {
	float up = clamp(world_normal.y * 0.5 + 0.5, 0.0, 1.0);
	return vec3(0.075, 0.085, 0.11) * amount * (0.3 + 0.7 * up);
}
