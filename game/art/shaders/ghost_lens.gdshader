// A lens of the ghost spectacles: nearly invisible glass, a sheen at grazing angles, and one oval glint that
// does the work of an eye. The glint floats a little behind the glass, as the reflection of a lamp in a curved
// lens does, and is cut by two lids. Breath mists the glass from below. Colour is added over the background
// (premultiplied), so the glass can shine without greying what is behind it. Only the solid middle of the glint
// writes depth, which keeps rain and dust beyond it from being drawn over the eye.
shader_type spatial;
render_mode blend_premul_alpha, depth_prepass_alpha, cull_back, diffuse_burley, specular_schlick_ggx, fog_disabled;

#include "ghost_glasses.gdshaderinc"

uniform float glint_energy = 2.0;
// Metres from the lens centre, half its width and height, and its slope in radians.
uniform vec2 glint_at = vec2(0.0, -0.0078);
uniform vec2 glint_size = vec2(0.0062, 0.0041);
uniform float glint_tilt = 0.0;
// How far each lid covers it, 0 open to 1 shut. The lower lid bulges, which turns the glint into a smile.
uniform float upper_lid : hint_range(0.0, 1.0) = 0.0;
uniform float lower_lid : hint_range(0.0, 1.0) = 0.0;
uniform float mist : hint_range(0.0, 1.0) = 0.0;

const float BEHIND = 0.006;
// Across a room the glints would shrink to specks and the acting with them, so they grow to keep half their height at
// this share of the picture's, up to MOST times their size.
const float LEAST = 0.0030;
const float MOST = 1.9;

varying vec3 at;
varying vec3 eye;
varying float grown;

void vertex() {
	at = VERTEX;
	eye = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
	grown = clamp(LEAST * 2.0 * length(eye) / (abs(PROJECTION_MATRIX[1][1]) * 0.0041), 1.0, MOST);
}

float ellipse(vec2 p, vec2 r) {
	float k0 = length(p / r);
	float k1 = length(p / (r * r));
	return k0 < 1e-4 ? -min(r.x, r.y) : k0 * (k0 - 1.0) / k1;
}

void fragment() {
	vec3 ray = normalize(at - eye);
	bool from_front = ray.z < 0.0;
	vec2 float_at = at.xy + ray.xy * (BEHIND / max(abs(ray.z), 0.25));
	vec2 p = float_at - glint_at;
	float c = cos(glint_tilt);
	float s = sin(glint_tilt);
	p = vec2(c * p.x + s * p.y, c * p.y - s * p.x);
	vec2 size = glint_size * grown;
	float d = ellipse(p, size);
	float across = clamp(p.x / size.x, -1.0, 1.0);
	float upper = size.y * (1.0 - 2.08 * upper_lid) + size.y * 0.16 * upper_lid * (1.0 - across * across);
	float lower = size.y * (-1.0 + 2.08 * lower_lid * (1.0 - 0.62 * across * across));
	d = max(d, max(p.y - upper, lower - p.y));
	float soft = max(length(fwidth(float_at)) * 0.75, 0.00016);
	float glint = 1.0 - smoothstep(-soft, soft, d);
	float halo = exp(-max(d, 0.0) / (0.0022 * grown)) * 0.05 * (1.0 - 0.9 * max(upper_lid, lower_lid));
	// Seen from behind there is no eye, only the light of it through the glass.
	float faces = from_front ? 1.0 : 0.0;
	float bright = glint_energy * faces;

	// Breath: a slow curl of condensation rising from the lower, inner glass.
	vec2 q = at.xy / TILE;
	float curl = texture(mottle, vec3(q * 0.55 + vec2(0.0, -TIME * 0.02), TIME * 0.035)).b;
	float fine = texture(mottle, vec3(q * 1.7, 0.4 + TIME * 0.02)).b;
	float rise = smoothstep(0.024, -0.021, at.y + (curl - 0.5) * 0.026);
	float fog = mist * smoothstep(0.80 - 0.45 * mist, 1.25, rise * 0.8 + curl * 0.45) * mix(0.6, 1.0, fine);
	float cover = fog * 0.42;

	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	float whole = smoothstep(0.25, 0.8, presence);
	cover *= whole;
	float edge = smoothstep(0.7, 1.0, length(at.xy / vec2(0.028, 0.0215)));
	ALBEDO = mix(vec3(0.60), breath_color, 0.4) * cover;
	METALLIC = 0.0;
	SPECULAR = 0.5 * whole;
	ROUGHNESS = mix(0.03, 0.55, clamp(fog * 1.4, 0.0, 1.0));
	vec3 spirit = breath_color * (rim * 0.10 + edge * 0.018) * ghost * ghost * whole
			+ lamp_color * exp(-length(p) / 0.012) * (0.012 * ghost + 0.03 * ghost * ghost + 0.02 * warmth) * faces;
	EMISSION = glint_color * (glint + halo) * bright + spirit + breath_color * cover * 0.05 * ghost;
	ALPHA = clamp(max(glint * faces, cover + (0.012 + rim * 0.06) * whole), 0.0, 1.0);
}

// The breath is lit by the room. The clean glass takes no highlights from single lamps: the glint stands for them
// all, and another beside it would read as a third eye. The room's own reflection still slides over it.
void light() {
	DIFFUSE_LIGHT += clamp(dot(NORMAL, LIGHT) * 0.6 + 0.4, 0.0, 1.0) * ATTENUATION * LIGHT_COLOR / PI;
}
