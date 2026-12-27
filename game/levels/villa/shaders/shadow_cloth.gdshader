// The music room's shadow cloth. A shadow map would lose the colours of the dyed hide, so each point
// of the cloth follows the line to the lamp behind it and looks up every figure's picture where that
// line crosses it: white is clear, black stops the light, colours tint it. The lamp's globe shows
// through the cotton as a small moon. Places come from art/source/rooms/salon_theatre.py.
shader_type spatial;
render_mode cull_disabled, diffuse_burley;

const int MAX_FIGURES = 8;

uniform vec3 lamp_pos;
uniform float lamp_radius = 0.085;
uniform vec3 lamp_color : source_color = vec3(1.0, 0.86, 0.60);
// 0 when the lamp is out.
uniform float lamp_energy = 1.0;
uniform int figure_count = 0;
// Plane x, height, z, turn.
uniform vec4 figure_place[MAX_FIGURES];
// Half width, half height, mirrored (-1 or 1).
uniform vec4 figure_size[MAX_FIGURES];
// Place in the atlas: offset, size.
uniform vec4 figure_rect[MAX_FIGURES];
uniform sampler2D figures : source_color, filter_linear_mipmap, repeat_disable;
// Low, or the room's own lamps wash the picture out.
uniform float cloth_albedo = 0.18;
uniform vec3 cloth_tint : source_color = vec3(0.95, 0.89, 0.74);

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

vec3 through(vec3 p) {
	vec3 light = vec3(1.0);
	vec3 to_lamp = lamp_pos - p;
	for (int i = 0; i < figure_count; i++) {
		float t = (figure_place[i].x - p.x) / to_lamp.x;
		vec2 q = p.zy + to_lamp.zy * t - figure_place[i].zy;
		float s = sin(figure_place[i].w);
		float c = cos(figure_place[i].w);
		q = mat2(vec2(c, -s), vec2(s, c)) * q / figure_size[i].xy;
		q.x *= figure_size[i].z;
		if (abs(q.x) < 1.0 && abs(q.y) < 1.0) {
			vec2 uv = figure_rect[i].xy + (vec2(q.x, -q.y) * 0.5 + 0.5) * figure_rect[i].zw;
			// The further the figure stands from the cloth, the softer its edge.
			light *= textureLod(figures, uv, 6.0 * t).rgb;
		}
	}
	return light;
}

void fragment() {
	vec3 l = lamp_pos - world_pos;
	float r = length(l);
	vec3 view = normalize(world_pos - CAMERA_POSITION_WORLD);
	float globe = atan(lamp_radius / r);
	float angle = acos(clamp(dot(view, l / r), -1.0, 1.0));
	float moon = 1.0 - smoothstep(globe * 0.86, globe * 1.10, angle);
	ALBEDO = cloth_tint * cloth_albedo;
	ROUGHNESS = 0.95;
	EMISSION = cloth_tint * lamp_color * lamp_energy * through(world_pos) * (0.9 * abs(l.x) / (r * r * r) + 2.0 * moon);
}
