// The sky dome: drawn at the far plane around the camera, so it reads as infinitely far and
// is never clipped, whatever the camera's far distance.
shader_type spatial;
render_mode unshaded, cull_front, depth_draw_never, shadows_disabled, fog_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);
uniform float exposure = 1.0;

varying vec3 dir;

void vertex() {
	dir = VERTEX;
	vec4 p = PROJECTION_MATRIX * vec4(mat3(VIEW_MATRIX) * VERTEX, 1.0);
	// Reverse Z: just in front of the far plane.
	p.z = p.w * 0.000001;
	POSITION = p;
}

void fragment() {
	vec3 col = ex_sky(dir, TIME, flash, flash_dir);
	ALBEDO = col * exposure;
}
