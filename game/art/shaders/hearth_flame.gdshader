shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled, skip_vertex_transform;

// One tongue of a low fire, on a card that turns to the viewer about its upright axis. HearthFire.cs moves "phase",
// so the flames stand still when it does.
uniform float phase = 0.0;
uniform float strength : hint_range(0.0, 4.0) = 1.4;

varying float seed;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

void vertex() {
	vec3 at = MODEL_MATRIX[3].xyz;
	seed = fract(at.x * 7.31 + at.z * 13.7) * 40.0;
	vec3 to = INV_VIEW_MATRIX[3].xyz - at;
	vec3 side = normalize(cross(vec3(0.0, 1.0, 0.0), to));
	float wide = length(MODEL_MATRIX[0].xyz);
	float tall = length(MODEL_MATRIX[1].xyz);
	vec3 world = at + side * VERTEX.x * wide + vec3(0.0, VERTEX.y * tall, 0.0);
	VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
	NORMAL = vec3(0.0, 0.0, 1.0);
}

void fragment() {
	float up = 1.0 - UV.y;
	float x = (UV.x - 0.5) * 2.0;
	float t = phase + seed;
	x += (noise(vec2(up * 1.7 - t * 0.8, seed)) - 0.5) * 1.1 * up;
	x += (noise(vec2(up * 4.0 - t * 1.5, seed + 9.0)) - 0.5) * 0.35 * up;
	float h = up / (0.66 + 0.34 * noise(vec2(t * 0.5, seed + 3.0)));
	float rest = clamp(1.0 - h, 0.0, 1.0);
	float body = 1.0 - smoothstep(0.0, 1.0, abs(x) / max(1.7 * sqrt(h + 0.04) * rest, 0.001));
	body *= smoothstep(0.0, 0.2, up);
	float core = pow(body, 1.6) * (0.4 + 0.6 * rest);
	vec3 colour = mix(vec3(0.80, 0.15, 0.015), vec3(1.0, 0.50, 0.13), core);
	ALBEDO = colour * body * (0.45 + 0.75 * core) * strength;
}
