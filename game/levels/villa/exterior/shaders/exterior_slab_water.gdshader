shader_type spatial;

// The carved marble slab under the stair window, with rain running down it in a thin film. The chevrons are
// modelled (build_villa_house.py, salsabil); here their hollows darken and the film breaks white on their
// lips. UV: across (0..2) and up (0..2.2), as the builder lays it. Original implementation.

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform vec3 tint : source_color = vec3(0.72, 0.70, 0.64);
uniform float flow = 0.55; // metres per second
uniform float sky_fill = 2.0;

float film(vec2 uv, float t) {
	// Two sheets of ripples sliding down at different speeds, drawn out along the fall.
	return ex_noise(vec2(uv.x * 34.0, uv.y * 9.0 + t * flow * 9.0)) * 0.6 + ex_noise(vec2(uv.x * 19.0 + 7.0, uv.y * 5.0 + t * flow * 6.5)) * 0.4;
}

void fragment() {
	float zig = abs(fract((UV.x - 1.0) * 2.0 + 10.0) - 0.5) * 2.0;
	float phase = fract(UV.y / 2.2 * 11.0 + zig * 1.1);
	float ridge = pow(1.0 - abs(phase * 2.0 - 1.0), 0.8);
	float h = film(UV, TIME);
	float dx = film(UV + vec2(0.012, 0.0), TIME) - h;
	float dy = film(UV + vec2(0.0, 0.03), TIME) - h;
	float vein = smoothstep(0.42, 0.5, ex_noise(UV * vec2(2.2, 1.4) + ex_noise(UV * 5.0) * 0.8)) * 0.18;
	float lime = smoothstep(0.55, 0.85, ex_noise(vec2(UV.x * 5.0, UV.y * 0.8)));
	float foam = smoothstep(0.62, 0.95, h) * smoothstep(0.55, 0.95, ridge);
	vec3 stone = tint * (1.0 - vein) * mix(vec3(1.0), vec3(0.78, 0.88, 0.74), lime * 0.5);
	stone *= mix(0.30, 0.95, ridge * ridge);
	ALBEDO = mix(stone, vec3(0.8), foam * 0.6) * mix(0.55, 1.0, COLOR.r);
	ROUGHNESS = mix(0.06, 0.22, h);
	SPECULAR = 0.6;
	NORMAL = normalize(NORMAL + (TANGENT * dx + BINORMAL * dy) * 0.5);
	vec3 nw = (INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz;
	EMISSION = ex_sky_fill(nw, sky_fill) * ALBEDO * 2.0;
}
