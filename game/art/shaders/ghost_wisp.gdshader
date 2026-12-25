// Cold breath coming off a strong ghost where its temples run out: soft, slowly curling puffs that always face the
// eye. Additive and very faint, and thinner where they touch something, so no puff is seen to be flat. They are drawn
// before the spectacles (render_priority in ghost_wisps.tscn): the temples write depth even where they have all but
// gone, and would cut their shape out of any breath that came after.
shader_type spatial;
render_mode blend_add, depth_draw_never, cull_disabled, unshaded, fog_disabled;

uniform sampler3D mottle : filter_linear_mipmap, repeat_enable;
uniform vec3 breath_color : source_color = vec3(0.74, 0.86, 1.0);
uniform sampler2D depth_buffer : hint_depth_texture, repeat_disable, filter_nearest;

varying float seed;

void vertex() {
	seed = float(INSTANCE_ID) * 0.173;
	float size = length(MODEL_MATRIX[0].xyz);
	mat4 facing = mat4(INV_VIEW_MATRIX[0] * size, INV_VIEW_MATRIX[1] * size, INV_VIEW_MATRIX[2] * size, MODEL_MATRIX[3]);
	MODELVIEW_MATRIX = VIEW_MATRIX * facing;
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float curl = texture(mottle, vec3(UV * 0.5 + seed, seed + TIME * 0.05)).b;
	float puff = smoothstep(1.0, 0.0, length(p) + (curl - 0.5) * 0.7) * smoothstep(1.0, 0.7, length(p));
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth_buffer, SCREEN_UV).r, 1.0);
	float room = VERTEX.z - behind.z / behind.w;
	puff *= smoothstep(0.0, 0.02, room) * smoothstep(0.06, 0.25, -VERTEX.z);
	ALBEDO = breath_color * COLOR.rgb;
	ALPHA = puff * puff * mix(0.35, 1.0, curl) * COLOR.a;
}
