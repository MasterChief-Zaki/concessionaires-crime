// Distant rain: a veil of streaks on a cylinder around the eye, beyond the particle rain.
// Brightens where it passes the lamps, thins with gusts, and never shows inside the house.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

const int MAX_LIGHTS = 40;
const int MAX_BOXES = 12;

uniform vec4 lights[MAX_LIGHTS];
uniform vec4 light_colors[MAX_LIGHTS];
uniform int light_count = 0;
uniform vec4 box_min[MAX_BOXES];
uniform vec4 box_max[MAX_BOXES];
uniform int box_count = 0;
uniform float flash = 0.0;
uniform float radius = 25.0;
uniform float intensity = 0.5;
uniform float speed = 9.0;
uniform float columns = 9.0;
uniform float seed = 1.0;

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	for (int i = 0; i < MAX_BOXES; i++) {
		if (i >= box_count) {
			break;
		}
		if (all(greaterThan(world_pos, box_min[i].xyz)) && all(lessThan(world_pos, box_max[i].xyz))) {
			discard;
		}
	}
	float t = TIME;
	// Metres around the circumference and up, slanted a touch by the wind.
	float u = UV.x * 6.2831853 * radius + world_pos.y * 0.12;
	float v = world_pos.y;
	float s = 0.0;
	for (int k = 0; k < 3; k++) {
		float cols = columns * (1.0 + float(k) * 0.7);
		float x = u * cols;
		float c = floor(x);
		float h = ex_hash11(c * 1.37 + seed * 17.0 + float(k) * 3.1);
		float fx = abs(fract(x) - 0.5 - (h - 0.5) * 0.6);
		float line = smoothstep(0.12, 0.0, fx);
		float y = fract((v + t * speed * (0.85 + 0.3 * h)) * (0.18 + 0.12 * h) + h * 7.0);
		float seg = smoothstep(0.0, 0.08, y) * smoothstep(0.55, 0.2, y);
		s += line * seg * step(0.35, h);
	}
	float gust = 0.55 + 0.45 * ex_fbm(vec2(u * 0.02 + t * 0.15, v * 0.05 + t * 0.05), 3);
	vec3 col = vec3(0.045, 0.05, 0.065) * 0.6 + vec3(0.5, 0.56, 0.75) * flash * 0.4;
	for (int i = 0; i < MAX_LIGHTS; i++) {
		if (i >= light_count) {
			break;
		}
		float ld = length(lights[i].xyz - world_pos);
		float reach = light_colors[i].a * 1.4;
		float fall = clamp(1.0 - ld / reach, 0.0, 1.0);
		col += light_colors[i].rgb * lights[i].w * fall * fall * 0.6;
	}
	float edge = smoothstep(-6.0, 0.0, world_pos.y) * (1.0 - smoothstep(14.0, 26.0, world_pos.y));
	ALBEDO = col * s * gust * intensity * edge;
}
