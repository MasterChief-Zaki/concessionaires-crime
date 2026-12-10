// Reveals the ivory brush stroke from its loaded end to its dry tail.
// `progress` runs 0 -> 1 when the selection moves; a TextureRect with flip_h
// set sweeps right-to-left for RTL layouts because UV.x follows the texture.
shader_type canvas_item;

uniform float progress : hint_range(0.0, 1.0) = 1.0;
uniform float softness : hint_range(0.01, 0.5) = 0.16;

void fragment() {
	vec4 tex = texture(TEXTURE, UV);
	// A ragged leading edge, so the paint looks dragged rather than wiped.
	float along = UV.x + sin(UV.y * 31.0) * 0.012 + sin(UV.y * 73.0 + 1.7) * 0.008;
	float edge = progress * (1.0 + softness);
	float reveal = 1.0 - smoothstep(edge - softness, edge, along);
	COLOR = vec4(tex.rgb, tex.a * reveal) * COLOR;
}
