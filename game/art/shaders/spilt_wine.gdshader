// Champagne spilt on a floor: it wets what it lies on, so it darkens the floor a little, shines, and stands up in a
// thin meniscus along an uneven edge. Drawn on a flat quad; "spread" grows it from nothing to its full pool. The
// colour is added over the floor (premultiplied), so the wet shine keeps its strength on a thin film.
shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_back, specular_schlick_ggx, shadows_disabled;

uniform float spread : hint_range(0.0, 1.0) = 1.0;
uniform float seed = 0.0;
uniform vec3 wine : source_color = vec3(0.62, 0.4, 0.14);
uniform float darken : hint_range(0.0, 1.0) = 0.34;
uniform float ceiling = 0.8;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

// Above 0 inside the pool: how far from its edge, against the quad's half width.
float pool(vec2 uv) {
	vec2 p = (uv - 0.5) * 2.0;
	float ragged = noise(p * 2.1 + seed) * 0.62 + noise(p * 5.3 + seed * 1.7) * 0.24 + noise(p * 13.0 + seed) * 0.06;
	return spread * 0.98 - length(p) - ragged * (0.35 + 0.45 * spread) + 0.06 * spread;
}

void fragment() {
	float inside = pool(UV);
	float soft = max(fwidth(inside), 0.004);
	float wet = smoothstep(0.0, soft * 1.5, inside);
	if (wet < 0.004) {
		discard;
	}

	vec2 step_uv = vec2(0.006, 0.0);
	vec2 slope = vec2(pool(UV + step_uv.xy) - pool(UV - step_uv.xy), pool(UV + step_uv.yx) - pool(UV - step_uv.yx)) / 0.012;
	float lip = 1.0 - smoothstep(0.0, 0.07, inside);
	vec3 up = normalize(NORMAL);
	vec3 along = normalize(TANGENT);
	vec3 across = normalize(BINORMAL);
	NORMAL = normalize(up - (along * slope.x - across * slope.y) * lip * 0.16);

	ALBEDO = wine * wet * (0.1 + 0.16 * lip);
	ALPHA = wet * (darken + 0.12 * lip);
	ROUGHNESS = 0.12;
	SPECULAR = 0.12 * wet;
}

void light() {
	vec3 lamp = LIGHT_COLOR / PI * ATTENUATION;
	DIFFUSE_LIGHT += min(lamp * max(dot(NORMAL, LIGHT), 0.0), vec3(1.5));
	float facing = max(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0);
	// A small glint in a faint sheen. It nears the ceiling softly: cut off there, a lamp would lie on it as a flat white patch.
	vec3 shine = lamp * (pow(facing, 2600.0) * 5.0 + pow(facing, 160.0) * 0.045) * ALPHA;
	SPECULAR_LIGHT += shine * ceiling / (shine + ceiling);
}
