// Champagne in a glass: pale gold, deeper where the eye looks through more of it, lit from behind as well as in
// front, with threads of fine bubbles rising along the wall and a thin ring of foam on top. COLOR.r is 1 on the
// surface of the wine, where UV.y runs from its middle (0) to the glass (1); on the side UV is x round the glass and y
// its height in metres. Drops lying on a floor use it with no bubbles.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, specular_schlick_ggx, shadows_disabled;

uniform vec3 pale : source_color = vec3(0.97, 0.81, 0.48);
uniform vec3 deep : source_color = vec3(0.72, 0.47, 0.16);
uniform float threads = 11.0;
uniform float rise = 0.028;
uniform float ceiling = 0.9;
// For close-ups: how much light the wine holds by itself, and how far its surface tips (rise over run along x).
uniform float glow = 0.0;
uniform float slosh = 0.0;
uniform float level = 0.158;

float hash(float n) {
	return fract(sin(n * 127.1) * 43758.5453);
}

void vertex() {
	VERTEX.y += slosh * VERTEX.x * pow(clamp(VERTEX.y / level, 0.0, 1.0), 9.0);
}

void fragment() {
	float turned = 1.0 - clamp(dot(normalize(NORMAL), VIEW), 0.0, 1.0);
	float bubbles = 0.0;
	float foam = 0.0;
	if (COLOR.r > 0.5) {
		foam = smoothstep(0.8, 0.97, UV.y) * 0.75;
	} else if (threads > 0.5) {
		float thread = UV.x * threads;
		float id = floor(thread);
		float off = fract(thread) - 0.35 - 0.3 * hash(id + 3.0);
		// Bubbles leave the bottom close together and draw apart as they gain speed.
		float spacing = 0.006 + 0.004 * hash(id + 9.0);
		float along = UV.y / spacing - TIME * rise * (0.7 + 0.6 * hash(id)) / spacing;
		float size = 0.055 + 0.045 * hash(id + floor(along));
		vec2 at = vec2(off * 0.125 / (threads * spacing), fract(along) - 0.5);
		float seen = clamp(0.35 / max(fwidth(along), 0.001), 0.0, 1.0);
		bubbles = (1.0 - smoothstep(size * 0.55, size, length(at))) * seen * step(0.3, hash(id + 5.0));
	}

	float thick = pow(turned, 1.4);
	ALBEDO = mix(mix(pale, deep, thick * 0.8), vec3(1.0, 0.93, 0.76), max(foam * 0.85, bubbles * 0.7));
	ALPHA = clamp(0.5 + 0.38 * thick + foam * 0.2 + bubbles * 0.2, 0.0, 0.94);
	ROUGHNESS = 0.1;
	SPECULAR = 0.35;
	EMISSION = ALBEDO * ALBEDO * glow;
}

void light() {
	vec3 lamp = LIGHT_COLOR / PI * ATTENUATION;
	float side = dot(NORMAL, LIGHT);
	DIFFUSE_LIGHT += min(lamp * (max(side, 0.0) * 0.7 + max(-side, 0.0) * 0.5 + 0.2), vec3(1.1));
	float facing = max(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0);
	SPECULAR_LIGHT += min(lamp * pow(facing, 300.0) * 2.0, vec3(ceiling));
}
