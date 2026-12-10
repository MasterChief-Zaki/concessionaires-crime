// Shelf books drawn as one MultiMesh. Each instance picks a spine from the 8 x 2 atlas
// (INSTANCE_CUSTOM.r = cell index 0..15) and a small brightness shift (INSTANCE_CUSTOM.g).
shader_type spatial;

uniform sampler2D atlas : source_color, filter_linear_mipmap_anisotropic, repeat_disable;

varying vec2 cell;
varying float tint;

void vertex() {
	float index = INSTANCE_CUSTOM.r;
	cell = vec2(mod(index, 8.0) / 8.0, floor(index / 8.0) * 0.5);
	tint = INSTANCE_CUSTOM.g > 0.0 ? INSTANCE_CUSTOM.g : 1.0;
}

void fragment() {
	ALBEDO = texture(atlas, UV + cell).rgb * tint;
	ROUGHNESS = 0.72;
	SPECULAR = 0.3;
}
