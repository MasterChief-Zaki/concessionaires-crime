// Shared surface for the villa's architecture and upholstery (materials written by
// art/source/rooms/make_room_materials.py). A plain PBR texture set, plus age laid over it in
// world space so no two metres of wall or floor look alike: soft blotches, a sheen that wears
// unevenly, dirt banked along the skirting and old water runs down the walls.
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec4 tint : source_color = vec4(1.0);
uniform sampler2D albedo_tex : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float normal_strength = 1.0;
uniform sampler2D rough_tex : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float roughness : hint_range(0.0, 1.0) = 0.8;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;
uniform float specular : hint_range(0.0, 1.0) = 0.5;
uniform vec2 uv_scale = vec2(1.0);

// World-space age: R blotches, G mid variation, B vertical runs.
uniform sampler2D grime_tex : hint_default_black, filter_linear_mipmap, repeat_enable;
uniform float grime_scale = 0.22;
uniform float blotch = 0.18;
uniform vec4 blotch_color : source_color = vec4(0.62, 0.55, 0.44, 1.0);
uniform float rough_variation = 0.18;
uniform float skirting_dirt = 0.0;
uniform float skirting_height = 0.45;
uniform float water_runs = 0.0;
uniform float sheen = 0.0;
// Tessellated floors (the mosaic): tesserae per texture repeat, the share chipped out, dirt
// packed into the grout lines, and polish worn into paths and dulled at the edges.
uniform float tesserae = 0.0;
uniform float chips = 0.0;
uniform float grout_dirt = 0.0;
uniform float polish_wear = 0.0;
// Floor levels of the villa (ground and upper floor), for dirt along the skirting.
uniform vec2 floor_levels = vec2(0.0, 5.4);

varying vec3 world_pos;
varying vec3 world_normal;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec2 uv = UV * uv_scale;
	vec3 albedo = texture(albedo_tex, uv).rgb * tint.rgb;

	// A soft blend, so fluted and curved faces do not flip between projections in stripes.
	vec3 w = pow(abs(world_normal), vec3(2.0));
	w /= (w.x + w.y + w.z);
	vec3 p = world_pos * grime_scale;
	vec3 g = texture(grime_tex, p.zy).rgb * w.x
		+ texture(grime_tex, p.xz + vec2(0.37, 0.11)).rgb * w.y
		+ texture(grime_tex, p.xy + vec2(0.71, 0.53)).rgb * w.z;

	// Blotches pull the colour towards an aged, duller tone rather than just darkening it.
	albedo = mix(albedo, albedo * blotch_color.rgb, blotch * g.r);

	float wall = 1.0 - w.y;
	float level = world_pos.y >= floor_levels.y - 0.1 ? floor_levels.y : floor_levels.x;
	float h = world_pos.y - level;
	float edge = skirting_height * (0.55 + 0.9 * g.g);
	float dirt = skirting_dirt * wall * (1.0 - smoothstep(0.0, edge, h));
	float along = w.x > w.z ? world_pos.z : world_pos.x;
	float runs = water_runs * wall * texture(grime_tex, vec2(along * 0.31, world_pos.y * 0.07)).b;
	albedo *= (1.0 - dirt) * (1.0 - runs * 0.55);

	float floor_face = smoothstep(0.6, 0.9, w.y);
	float extra_rough = 0.0;
	float chip = 0.0;
	if (tesserae > 0.0) {
		vec2 cell = uv * tesserae;
		vec2 id = floor(cell);
		vec2 f = fract(cell);
		float edge = min(min(f.x, 1.0 - f.x), min(f.y, 1.0 - f.y));
		float grout = 1.0 - smoothstep(0.04, 0.12, edge);
		float h = fract(sin(dot(id, vec2(127.1, 311.7))) * 43758.5453);
		float h2 = fract(sin(dot(id, vec2(269.5, 183.3))) * 43758.5453);
		// Chips cluster where the floor is old (blotches), so they read as damage, not noise.
		chip = step(h, chips * (0.3 + 1.6 * g.r)) * floor_face;
		vec3 mortar = vec3(0.26, 0.22, 0.18);
		albedo = mix(albedo, mortar * (0.7 + 0.5 * h2), chip * smoothstep(0.02, 0.1, edge));
		float gd = grout_dirt * grout * (0.45 + 0.9 * g.g) * floor_face;
		albedo *= 1.0 - gd * 0.6;
		// Each tessera sits at a slightly different polish.
		extra_rough += (h2 - 0.5) * 0.12 * floor_face + gd * 0.3 + chip * 0.5;
	}
	// Polish: worn bright along the busy middle (low g.r), dull and dirty in the corners (high g.r).
	extra_rough += polish_wear * floor_face * (g.r - 0.35) * 0.6;

	ALBEDO = albedo;
	METALLIC = metallic;
	SPECULAR = specular;
	float r = roughness * texture(rough_tex, uv).r;
	r += (g.g - 0.5) * rough_variation + dirt * 0.35 + runs * 0.2 + extra_rough;
	ROUGHNESS = clamp(r, 0.03, 1.0);
	NORMAL_MAP = mix(texture(normal_tex, uv).rgb, vec3(0.5, 0.5, 1.0), chip * 0.6);
	NORMAL_MAP_DEPTH = normal_strength;
	if (sheen > 0.0) {
		// Velvet and pile: light catches the fibres at grazing angles.
		float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
		ALBEDO += albedo * rim * sheen;
	}
}
