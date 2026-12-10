// Lit milk and opal glass for the kit lamps (the Glow mesh of the sconce, pendant and banker
// lamp). A flat emissive globe reads as a white disc; real opal glass is brightest where the
// bulb sits right behind it and dims towards the rim, where the light crosses more glass at a
// slant. On top of that the bulb shows through as a soft hot core, and moulded rings in the
// glass break the surface. Driven by LampFlicker through the energy parameter.
shader_type spatial;
render_mode blend_mix, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec3 glass_color : source_color = vec3(0.92, 0.88, 0.8);
uniform vec3 glow_color : source_color = vec3(1.0, 0.72, 0.44);
uniform vec3 core_color : source_color = vec3(1.0, 0.86, 0.62);
uniform float energy = 1.4;
// Bulb centre and glass radius in the mesh's own space (metres).
uniform vec3 bulb = vec3(0.0);
uniform float radius = 0.1;
uniform float core_size = 0.28;
uniform float core_strength = 2.2;
uniform float rim_floor = 0.22;
uniform float rings = 0.0;
uniform float roughness : hint_range(0.0, 1.0) = 0.22;

varying vec3 local_pos;
varying vec3 local_cam;

void vertex() {
	local_pos = VERTEX;
	local_cam = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
}

void fragment() {
	// Grade: straight-on glass glows fully, the slanted rim drops toward rim_floor.
	float facing = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	float grade = mix(rim_floor, 1.0, pow(facing, 1.3));
	// The bulb seen through the glass: closest approach of the eye ray to the bulb centre.
	vec3 ray = normalize(local_pos - local_cam);
	vec3 to_bulb = bulb - local_cam;
	float along = max(dot(to_bulb, ray), 0.0);
	float miss = length(to_bulb - ray * along) / max(radius, 1e-3);
	float core = exp(-pow(miss / core_size, 2.0));
	// Moulded rings around the globe (height bands in mesh space), faint.
	float band = rings > 0.0 ? 1.0 - rings * 0.5 * (0.5 + 0.5 * cos((local_pos.y - bulb.y) / radius * 9.0)) : 1.0;
	vec3 glow = glow_color * grade * band + core_color * core * core_strength;
	ALBEDO = glass_color * 0.25;
	ROUGHNESS = roughness;
	SPECULAR = 0.5;
	EMISSION = glow * energy;
}
