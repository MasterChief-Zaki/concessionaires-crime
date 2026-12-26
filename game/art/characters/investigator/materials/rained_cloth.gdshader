shader_type spatial;
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

// Woven cloth that can be wet. The mesh carries where the rain fell in UV2.x (0 dry, 1 soaked) and how open each point
// is to the light in COLOR.r; `wetness` brings the rain up or dries him off, per mesh:
//     mesh.set_instance_shader_parameter("wetness", 0.0)

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_texture : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float normal_scale = 0.6;
uniform float dry_roughness : hint_range(0.0, 1.0) = 0.92;
uniform float wet_roughness : hint_range(0.0, 1.0) = 0.6;
uniform vec3 wet_tint = vec3(0.34, 0.35, 0.37);
uniform vec3 dye = vec3(1.0);
uniform float nap : hint_range(0.0, 1.0) = 0.1;
uniform float beads : hint_range(0.0, 1.0) = 1.0;
instance uniform float wetness : hint_range(0.0, 1.0) = 1.0;

vec2 hash2(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.1030, 0.0973));
	q += dot(q, q.yzx + 33.33);
	return fract((q.xx + q.yz) * q.zy);
}

float value_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash2(i).x, hash2(i + vec2(1.0, 0.0)).x, f.x), mix(hash2(i + vec2(0.0, 1.0)).x, hash2(i + vec2(1.0, 1.0)).x, f.x), f.y);
}

void fragment() {
	vec3 cloth = texture(albedo_texture, UV).rgb * dye;
	vec3 bump = texture(normal_texture, UV).rgb;
	float fall = clamp(UV2.x, 0.0, 1.0) * wetness;
	// It soaks in unevenly.
	float blot = value_noise(UV * 3.5) * 0.65 + value_noise(UV * 13.0) * 0.35 - 0.5;
	fall = clamp(fall + blot * 2.4 * fall * (1.0 - fall), 0.0, 1.0);
	// The dark threads take the water first, so the edge of the wet follows the weave.
	float thread = dot(cloth, vec3(0.33));
	float wet = clamp(fall + (0.35 - thread) * 1.1 * fall * (1.0 - fall), 0.0, 1.0);
	vec3 colour = cloth * mix(vec3(1.0), wet_tint, wet);
	float rough = mix(dry_roughness, wet_roughness, wet);

	// Drops standing on the soaked wool: only near enough to be seen as drops.
	vec2 cell = UV * 34.0;
	float near = smoothstep(0.55, 0.18, max(fwidth(cell.x), fwidth(cell.y)));
	vec2 id = floor(cell);
	vec2 r = hash2(id);
	vec2 off = fract(cell) - 0.5 - (r - 0.5) * 0.45;
	float size = 0.10 + 0.13 * r.y;
	float drop = smoothstep(size, size * 0.7, length(off)) * step(0.80, hash2(id + 17.0).x) * smoothstep(0.55, 0.85, wet) * near * beads;
	bump.xy = mix(bump.xy, clamp(off / size * vec2(0.42, -0.42) + 0.5, 0.0, 1.0), drop);
	rough = mix(rough, 0.08, drop);

	ALBEDO = colour * mix(0.45, 1.0, COLOR.r);
	AO = COLOR.r;
	AO_LIGHT_AFFECT = 0.25;
	ROUGHNESS = rough;
	SPECULAR = mix(0.2, 0.32, wet);
	NORMAL_MAP = bump;
	NORMAL_MAP_DEPTH = mix(normal_scale * mix(1.0, 0.7, wet), 1.0, drop);
	RIM = nap * (1.0 - wet);
	RIM_TINT = 0.6;
}
