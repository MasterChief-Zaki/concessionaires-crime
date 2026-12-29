// What polished wood, leather and brass see over a desk at first light: a dim room, one tall pale window, and the warm
// ceiling over a lamp. It is only ever seen in reflections.
shader_type sky;

uniform vec3 window_towards = vec3(-0.62, 0.62, -0.48);
uniform vec3 daylight : source_color = vec3(0.66, 0.77, 0.95);
uniform float window_energy = 3.2;

void sky() {
	vec3 d = EYEDIR;
	vec3 room = mix(vec3(0.010, 0.009, 0.009), vec3(0.040, 0.041, 0.047), smoothstep(-0.2, 0.9, d.y));
	room += vec3(0.055, 0.034, 0.016) * smoothstep(0.72, 1.0, dot(d, normalize(vec3(0.42, 0.85, -0.3))));
	vec3 to = normalize(window_towards);
	vec3 across = normalize(cross(vec3(0.0, 1.0, 0.0), to));
	vec3 up = cross(to, across);
	float ahead = dot(d, to);
	vec2 at = vec2(dot(d, across), dot(d, up)) / max(ahead, 0.001);
	float pane = smoothstep(0.30, 0.22, abs(at.x)) * smoothstep(0.62, 0.5, abs(at.y)) * step(0.0, ahead);
	pane *= 1.0 - 0.8 * smoothstep(0.035, 0.012, abs(at.x));
	COLOR = room + daylight * window_energy * pane + daylight * (0.05 * max(ahead, 0.0) + 0.42 * pow(max(ahead, 0.0), 5.0));
}
