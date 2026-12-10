// The sign-painter's ground: laid from the reading start (reveal 0 -> 1), faded off
// (fade 1 -> 0) and never un-painted. `flare` lifts the paint to milk-glass on press.
// Set rect_size from the node's size; rtl reveals from the right.
shader_type canvas_item;

uniform float reveal : hint_range(0.0, 1.0) = 1.0;
uniform float fade : hint_range(0.0, 1.0) = 1.0;
uniform float flare : hint_range(0.0, 1.0) = 0.0;
uniform vec4 flare_color : source_color = vec4(0.980, 0.965, 0.925, 1.0);
uniform vec2 rect_size = vec2(1.0, 1.0);
uniform bool rtl = false;
uniform sampler2D edge_noise : repeat_enable, filter_linear;

varying vec2 local;

void vertex() {
	local = VERTEX;
}

void fragment() {
	// COLOR arrives as texture colour times modulate.
	vec4 c = COLOR;
	float x = local.x / rect_size.x;
	if (rtl) {
		x = 1.0 - x;
	}
	// A ragged, bristly leading edge rather than a straight wipe.
	float n = texture(edge_noise, vec2(local.y / 48.0, 0.0)).r * 0.06;
	float r = reveal * 1.12 - 0.04;
	float m = 1.0 - smoothstep(r - 0.05, r, x + n - 0.03);
	c.rgb = mix(c.rgb, flare_color.rgb, flare);
	COLOR = vec4(c.rgb, c.a * m * fade);
}
