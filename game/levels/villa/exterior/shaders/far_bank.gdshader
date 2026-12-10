// The far bank, drawn on one long strip across the river: skyline cut out of the strip,
// lamps and windows glowing through the rain haze.
shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled, fog_disabled;

#include "res://levels/villa/exterior/shaders/far_bank.gdshaderinc"

uniform float water_y = -5.0;
uniform float haze = 0.0028;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 q = vec2(world_pos.x, world_pos.y - water_y);
	vec2 sk = bank_skyline(q.x);
	if (q.y > sk.x) {
		discard;
	}
	float d = length(world_pos - INV_VIEW_MATRIX[3].xyz);
	vec3 sky = ex_sky(normalize(world_pos - INV_VIEW_MATRIX[3].xyz), TIME, flash, flash_dir);
	// Silhouettes a shade darker than the haze behind them; the quay wall darker still.
	vec3 body = mix(EX_HAZE * 0.55, sky * 0.7, 0.4) * (q.y < BANK_TOP ? 0.6 : 1.0);
	body += vec3(0.5, 0.56, 0.75) * flash * 0.03;
	float h = ex_haze_amount(d, haze);
	vec3 col = mix(body, sky, h * 0.55);
	col += bank_lights(q, 0.0) * mix(1.0, 0.45, h);
	ALBEDO = col;
}
