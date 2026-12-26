// The small warm glint of a jewel on the floor: a point and a thin four-pointed star, turned to the camera, added over
// what is behind it. It flashes for a moment every few seconds. With "steady" it only glows faintly, without a beat.
shader_type spatial;
render_mode blend_add, unshaded, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform vec3 color : source_color = vec3(1.0, 0.82, 0.55);
uniform float energy = 1.5;
uniform float every = 3.4;
uniform bool steady = false;
// It keeps this share of the picture's height far off, or it would be lost across the hall.
uniform float least = 0.022;

varying float beat;

void vertex() {
	vec3 centre = (MODELVIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
	float size = max(1.0, least * -centre.z / abs(PROJECTION_MATRIX[1][1]) * 2.0 / 0.05);
	size = min(size, 5.0);
	float at = fract(TIME / every) * every;
	beat = steady ? 0.45 : smoothstep(0.0, 0.14, at) * (1.0 - smoothstep(0.14, 0.75, at));
	POSITION = PROJECTION_MATRIX * vec4(centre + vec3(VERTEX.xy * size * (0.75 + 0.25 * beat), 0.02), 1.0);
}

void fragment() {
	vec2 p = (UV - 0.5) * 2.0;
	float r = length(p);
	float point = exp(-r * r * 70.0);
	float star = (exp(-abs(p.x) * 34.0) * exp(-abs(p.y) * 5.0) + exp(-abs(p.y) * 34.0) * exp(-abs(p.x) * 5.0)) * (1.0 - smoothstep(0.5, 1.0, r));
	ALBEDO = color * energy * beat;
	ALPHA = clamp(point + star * 0.7, 0.0, 1.0);
}
