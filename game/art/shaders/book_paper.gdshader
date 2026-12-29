// The paper of the open book, for its pages, the leaf that turns and the cut edges of the leaves below them. What is
// written comes as a picture of the whole double page with nothing behind it (premultiplied, as a viewport draws it), and
// is laid into the paper: it soaks into the fibres at its edges and takes the same light. Pencil, the only grey that is
// neither dark nor coloured, stays on the tooth of the paper and catches the light.
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D ink : filter_linear, repeat_disable;
uniform bool written = false;
// Which half of the picture: +1 the right one, -1 the left. It runs outwards from the binding.
uniform float side = 1.0;
uniform bool edges = false;
uniform sampler2D stock : source_color, filter_linear_mipmap, repeat_enable;
uniform vec3 paper : source_color = vec3(0.89, 0.83, 0.70);
uniform vec3 aged : source_color = vec3(0.72, 0.58, 0.39);
// The page in metres.
uniform vec2 page = vec2(0.246, 0.282);
uniform float leaves = 90.0;
// How much light comes through the sheet, for the leaf in the air.
uniform vec3 through : source_color = vec3(0.0);

float hash(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * 0.1031);
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = p - i;
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

float cloud(vec2 p) {
	return noise(p) * 0.55 + noise(p * 2.13 + 17.0) * 0.3 + noise(p * 4.7 + 5.0) * 0.15;
}

vec3 to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

// Four samples spread over the pixel, for the picture has no smaller copies of itself.
vec4 lettering(vec2 uv) {
	vec2 dx = dFdx(uv);
	vec2 dy = dFdy(uv);
	return (texture(ink, uv + dx * 0.125 + dy * 0.375) + texture(ink, uv - dx * 0.125 - dy * 0.375)
			+ texture(ink, uv + dx * 0.375 - dy * 0.125) + texture(ink, uv - dx * 0.375 + dy * 0.125)) * 0.25;
}

void fragment() {
	if (edges) {
		// UV.x runs along the book, in metres, UV.y down through the leaves.
		float wander = noise(vec2(UV.x * 38.0, UV.y * 5.0)) * 1.6 + noise(vec2(UV.x * 7.0, 3.0)) * 1.5;
		float sheet = UV.y * leaves + wander;
		float fine = clamp(fwidth(sheet), 0.0, 1.0);
		float line = mix(0.72 + 0.28 * hash(vec2(floor(sheet), 1.0)) - 0.34 * smoothstep(0.55, 1.0, fract(sheet)), 0.74, fine);
		float signature = smoothstep(0.86, 1.0, fract(UV.y * 9.0 + wander * 0.05)) * 0.2;
		vec3 cut = mix(paper, aged, 0.5 + 0.35 * noise(vec2(UV.x * 24.0, UV.y * 3.0)));
		ALBEDO = cut * (line - signature);
		ROUGHNESS = 0.95;
		SPECULAR = 0.12;
	} else {
		vec2 at = UV * page;
		vec2 seat = vec2(0.5 + side * UV.x * 0.5, UV.y);
		vec2 spread = vec2(side * at.x, at.y);
		vec3 sheet = paper * mix(vec3(1.0), texture(stock, spread * 9.0).rgb / vec3(0.93, 0.89, 0.79), 0.75);

		// Handled for years: darker towards the edges, a little uneven all over, a few brown specks.
		float rim = min(min(at.y, page.y - at.y), page.x - at.x);
		float old = exp(-rim / 0.009) * 0.5 + exp(-rim / 0.035) * 0.22 + (cloud(spread * 21.0 + 3.0) - 0.45) * 0.26;
		vec2 speck = spread * 95.0;
		float spot = hash(floor(speck) + 7.0);
		float size = fract(spot * 91.7) * 0.3;
		old += step(0.982, spot) * smoothstep(size, size * 0.3, length(fract(speck) - 0.5)) * 0.32;
		sheet = mix(sheet, aged, clamp(old, 0.0, 0.75));

		float rough = 0.88;
		if (written) {
			vec4 raw = lettering(seat);
			float cover = clamp(raw.a, 0.0, 1.0);
			vec3 tint = raw.rgb / max(cover, 0.002);
			float grey = 1.0 - smoothstep(0.03, 0.09, max(max(tint.r, tint.g), tint.b) - min(min(tint.r, tint.g), tint.b));
			float pencil = grey * smoothstep(0.13, 0.19, tint.g) * (1.0 - smoothstep(0.5, 0.56, tint.g));
			float fibre = noise(spread * 5200.0) * 0.6 + noise(spread * 2300.0) * 0.4;
			float soaked = clamp(cover + (fibre - 0.5) * 1.5 * cover * (1.0 - cover), 0.0, 1.0);
			soaked *= 0.93 + 0.07 * noise(spread * 420.0);
			float grained = cover * mix(0.66, 1.0, smoothstep(0.25, 0.6, fibre));
			cover = mix(soaked, grained, pencil);
			sheet = mix(sheet, to_linear(tint) * mix(vec3(1.0), sheet, 0.25), cover);
			rough = mix(rough, mix(0.72, 0.62, pencil), cover);
		}

		ALBEDO = sheet;
		ROUGHNESS = rough;
		SPECULAR = 0.22;
		BACKLIGHT = through * sheet;

		// Damp nights have left the sheet a little wavy.
		vec2 wave = spread * vec2(15.0, 23.0);
		float here = cloud(wave);
		vec2 slope = vec2(cloud(wave + vec2(0.05, 0.0)) - here, cloud(wave + vec2(0.0, 0.05)) - here) * 20.0;
		NORMAL_MAP = vec3(0.5 - slope.x * 0.022, 0.5 + slope.y * 0.03, 1.0);
	}
}
