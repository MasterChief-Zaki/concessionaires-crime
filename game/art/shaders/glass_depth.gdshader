// Laid over clear glass for a close-up with a short depth of field. Glass writes no depth, so the lens would blur it
// with whatever stands behind it; this draws nothing, and puts the glass's own distance where the lens looks.
shader_type spatial;
render_mode unshaded, depth_draw_always, cull_back, shadows_disabled;

void fragment() {
	ALBEDO = vec3(0.0);
	ALPHA = 0.0;
}
