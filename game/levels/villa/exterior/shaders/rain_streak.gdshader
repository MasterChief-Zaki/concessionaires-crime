// Falling rain: each particle is a thin streak turned to face the eye about its direction of
// fall. Lit by the lamps and lit windows near it (brightest when the light is behind the drop),
// by the sky and by lightning. Streaks are never thinner than a pixel; their light is spread
// instead, so distant rain thins out rather than shimmering.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, world_vertex_coords, fog_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

const int MAX_LIGHTS = 40;
const int MAX_BOXES = 12;

/// xyz position, w intensity.
uniform vec4 lights[MAX_LIGHTS];
/// rgb colour, a reach in metres.
uniform vec4 light_colors[MAX_LIGHTS];
uniform int light_count = 0;
/// Boxes rain never falls in (the house): xyz min / xyz max.
uniform vec4 box_min[MAX_BOXES];
uniform vec4 box_max[MAX_BOXES];
uniform int box_count = 0;
uniform float flash = 0.0;
uniform float width = 0.0016;
uniform float length_m = 0.55;
uniform float brightness = 1.0;
uniform float fade_far = 24.0;

varying vec3 light_col;
varying float fade;

bool in_house(vec3 p) {
	for (int i = 0; i < MAX_BOXES; i++) {
		if (i >= box_count) {
			break;
		}
		if (all(greaterThan(p, box_min[i].xyz)) && all(lessThan(p, box_max[i].xyz))) {
			return true;
		}
	}
	return false;
}

void vertex() {
	vec3 centre = MODEL_MATRIX[3].xyz;
	vec3 up = normalize(MODEL_MATRIX[1].xyz);
	vec3 cam = INV_VIEW_MATRIX[3].xyz;
	vec3 to_cam = cam - centre;
	float d = length(to_cam);
	to_cam /= max(d, 1e-4);
	vec3 right = normalize(cross(up, to_cam));
	// Never thinner than about a pixel and a half at this distance.
	float pixel = d * 2.0 / VIEWPORT_SIZE.y;
	float w = max(width, pixel * 1.5);
	float thin = width / w;
	VERTEX = centre + right * UV.x * 0.0 + right * (UV.x - 0.5) * w + up * (0.5 - UV.y) * length_m;
	NORMAL = to_cam;

	vec3 col = vec3(0.05, 0.058, 0.075) + vec3(0.5, 0.56, 0.75) * flash * 0.5;
	for (int i = 0; i < MAX_LIGHTS; i++) {
		if (i >= light_count) {
			break;
		}
		vec3 lp = lights[i].xyz - centre;
		float ld = length(lp);
		float reach = light_colors[i].a;
		float fall = clamp(1.0 - ld / reach, 0.0, 1.0);
		fall *= fall;
		// Forward scattering: a drop between the eye and a light shines.
		float behind = max(dot(-lp / max(ld, 1e-3), -to_cam), 0.0);
		float phase = 0.35 + 2.2 * pow(behind, 6.0);
		col += light_colors[i].rgb * lights[i].w * fall * phase / (1.0 + ld * ld * 0.15);
	}
	light_col = col;
	float near_fade = smoothstep(0.4, 1.6, d);
	float far_fade = 1.0 - smoothstep(fade_far * 0.55, fade_far, d);
	fade = thin * near_fade * far_fade * (in_house(centre) ? 0.0 : 1.0);
	if (fade <= 0.0) {
		VERTEX = cam - to_cam * 0.0 + vec3(0.0, -10000.0, 0.0);
	}
}

void fragment() {
	float across = abs(UV.x - 0.5) * 2.0;
	float along = UV.y;
	float a = exp(-across * across * 4.0) * smoothstep(0.0, 0.25, along) * smoothstep(1.0, 0.6, along);
	ALBEDO = light_col * brightness * a * fade;
	ALPHA = 1.0;
}
