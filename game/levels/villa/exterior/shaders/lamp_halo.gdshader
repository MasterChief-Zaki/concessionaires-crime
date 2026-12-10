// The soft glow round a lamp seen through rain: a camera-facing card, brightest at the
// centre, that swells a little with distance so far lamps still read.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec3 color : source_color = vec3(1.0, 0.72, 0.4);
uniform float intensity = 1.0;
uniform float size = 1.6;

varying float dist;

void vertex() {
	vec3 centre = MODEL_MATRIX[3].xyz;
	vec3 cam = INV_VIEW_MATRIX[3].xyz;
	dist = length(cam - centre);
	float s = size * (1.0 + dist * 0.01);
	vec3 right = INV_VIEW_MATRIX[0].xyz;
	vec3 up = INV_VIEW_MATRIX[1].xyz;
	vec3 w = centre + (right * VERTEX.x + up * VERTEX.y) * s;
	// Pull the card towards the eye so it is not cut by the lantern it surrounds.
	w += normalize(cam - centre) * min(0.6, dist * 0.5);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(w, 1.0);
}

void fragment() {
	float r = length(UV - 0.5) * 2.0;
	float g = exp(-r * r * 9.0) * 0.8 + exp(-r * 3.2) * 0.25;
	g *= 1.0 - smoothstep(0.85, 1.0, r);
	ALBEDO = color * g * intensity * (1.0 - smoothstep(60.0, 300.0, dist) * 0.5);
}
