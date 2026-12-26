// What a strong ghost leaves behind when it moves quickly: its own outline a moment ago, exposed a second time
// on the same film. Additive, and faded by GhostGlasses with how far the frame has moved since.
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_back, unshaded, fog_disabled;

#include "ghost_glasses.gdshaderinc"

uniform float exposure : hint_range(0.0, 1.0) = 0.0;

varying vec3 at;

void vertex() {
	at = VERTEX;
}

void fragment() {
	float grain = texture(mottle, in_block(at)).b;
	float facing = dot(NORMAL, VIEW);
	float rim = edge_light(facing, fwidth(facing));
	// Seen from in front a temple is all edge, squeezed into a small bright star: it leaves a fainter trace.
	rim *= COLOR.b > 0.0 ? 0.25 : 1.0;
	vec3 tone = mix(lamp_color * 0.35, breath_color, clamp(rim * 1.3, 0.0, 1.0));
	ALBEDO = tone * (0.06 + 0.5 * rim) * exposure * mix(0.7, 1.0, grain) * trailing(COLOR.b, grain);
}
