// Tortoiseshell acetate with depth: the eye's ray is bent into the plastic and walked through a small volume
// of pigment, so blotches lie at different depths and slide against each other as the frame turns, and thin or
// clear places let light through. Included by ghost_acetate (solid) and ghost_acetate_spectral (see-through).

uniform sampler2D wear : hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
// Colour of the clear plastic, and how strongly the pigment takes each colour out of light passing through it.
uniform vec3 ground : source_color = vec3(0.58, 0.395, 0.165);
uniform vec3 pigment = vec3(1.8, 2.05, 2.85);
uniform float density = 1.5;
uniform float mottling : hint_range(0.0, 1.0) = 1.0;
uniform float polish : hint_range(0.0, 1.0) = 0.22;
// Which part of the block this piece was cut from.
uniform vec3 cut = vec3(0.0);

const int LAYERS = 7;
const float LAYER = 0.00055; // metres between samples: about 4 mm in all, the thickness of a brow

varying vec3 at;
varying vec3 eye;
varying vec3 out_dir;
varying float from_afar;

void vertex() {
	at = VERTEX;
	eye = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
	out_dir = NORMAL;
	from_afar = smoothstep(0.7, 2.4, length(eye));
}

void fragment() {
	vec3 grain = texture(mottle, in_block(at) + cut).rgb;
	float along = COLOR.b > 0.0 ? COLOR.b : clamp(abs(at.x) / 0.074, 0.0, 1.0);
	float here = arrived(along, grain.b, 1.0);
	float trail = trailing(COLOR.b, grain.b);
	if (here <= 0.0 || trail <= 0.004) {
		discard;
	}

	// Through the plastic.
	vec3 look = normalize(at - eye);
	vec3 ray = refract(look, normalize(out_dir), 1.0 / 1.49);
	float through = 0.0;
	vec3 body = vec3(0.0);
	float share = 0.34;
	for (int i = 0; i < LAYERS; i++) {
		vec3 p = in_block(at + ray * LAYER * (float(i) + 0.35)) + cut;
		vec3 m = textureLod(mottle, p, 0.0).rgb;
		// Smaller flecks ride between the blotches, so the pattern holds up at any distance.
		vec3 f = textureLod(mottle, p.zxy * 2.3 + 0.37, 0.0).rgb;
		float load = mix(0.10, m.r * 0.66 + f.r * f.r * 0.14 + m.g * 0.10 + 0.13, mottling);
		through += load * density * 0.5;
		body += share * exp(-pigment * through) * mix(0.8, 1.2, m.b);
		through += load * density * 0.5;
		share *= 0.82;
	}
	vec3 passes = exp(-pigment * through * 0.8);

	// Handling: hairlines, dull patches, edges rubbed matt, dirt where a cloth does not reach.
	vec3 marks = texture(wear, UV).rgb;
	float rubbed = COLOR.g * smoothstep(0.35, 0.8, grain.b);
	float dirt = (1.0 - COLOR.r) * 0.75;
	NORMAL_MAP = vec3(marks.rg, 1.0);
	NORMAL_MAP_DEPTH = 0.10;
	ALBEDO = ground * body * (1.0 - 0.75 * dirt) + vec3(0.045, 0.035, 0.026) * (marks.b * 0.35 + rubbed * 0.5);
	ROUGHNESS = clamp(polish + marks.b * 0.24 + rubbed * 0.22 + dirt * 0.4, 0.04, 1.0);
	SPECULAR = 0.45;
	METALLIC = 0.0;
	BACKLIGHT = ground * passes * 0.9 * COLOR.r;
	AO = mix(1.0, COLOR.r, 0.8);
	AO_LIGHT_AFFECT = 0.35;

	// The ghost: lamplight held in the clear amber, a cold edge, and a bright seam where it is still arriving.
	float facing = dot(NORMAL, VIEW);
	float rim = edge_light(facing, fwidth(facing));
	float lit = ghost * 0.10 + warmth * (0.10 + 0.30 * ghost);
	// From across a room the bar would sink into a black line, so it answers its own light more from there.
	vec3 inner = (lamp_color * ground * passes * lit * 3.2 + ALBEDO * eyeshine(at) * 1.1) * mix(1.0, 2.6, from_afar);
	vec3 cold = breath_color * rim * (0.05 * ghost + 0.75 * ghost * ghost);
	// The front end of a temple lies behind the brow; its edge would show through as a hard bright shape.
	cold *= COLOR.b > 0.0 ? smoothstep(0.06, 0.2, COLOR.b) : 1.0;
	// Colour drains out of a strong ghost, as it does from a double exposure.
	float drained = 0.45 * spectre();
	ALBEDO = mix(ALBEDO, breath_color * dot(ALBEDO, vec3(0.4, 0.45, 0.15)), drained);
	inner = mix(inner, breath_color * dot(inner, vec3(0.4, 0.45, 0.15)), drained);
	float seam = (1.0 - smoothstep(0.0, 0.10, here)) * (1.0 - step(1.0, presence));
	EMISSION = (inner + cold) * trail + lamp_color * seam * 2.6;
#ifdef SPECTRAL
	// Across a room the bar is a few pixels tall, and as clear as this it would be lost: it keeps more of itself.
	float veil = mix(1.0, mix(0.20, 0.55, from_afar), spectre());
	// The dark blotches keep more of their body than the clear amber.
	float hold = mix(veil, 1.0, clamp(rim * 1.1 + (1.0 - passes.r) * 0.28, 0.0, 1.0));
	ALPHA = clamp(hold * trail + seam, 0.0, 1.0);
#endif
}
