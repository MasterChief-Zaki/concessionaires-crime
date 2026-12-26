// Thin blown glass with a cut lower half, for Nadia's service flutes and what is left of them. Clear glass is seen by
// its edges and its highlights, so the colour is added over the background (premultiplied): the body hardly tints
// what is behind it, the walls darken and catch light where they turn away, and each flat of the cutting answers a
// lamp on its own. The highlights of the lamps are held below a ceiling: glass this small near a lamp would otherwise
// burn out white. UV is x round the glass (0 to 1) and y its height in metres, on whole glasses and on their pieces.
// COLOR.r is 1 on a broken edge.
shader_type spatial;
render_mode blend_premul_alpha, depth_draw_never, cull_back, specular_schlick_ggx, shadows_disabled;

uniform vec3 tint : source_color = vec3(0.8, 0.9, 0.86);
uniform float body : hint_range(0.0, 1.0) = 0.035;
uniform float wall : hint_range(0.0, 1.0) = 0.5;
// How many flats go round it, where the cutting starts, and where its arches end.
uniform float flats = 9.0;
uniform float cut_from = 0.009;
uniform float cut_to = 0.112;
uniform float arch = 0.016;
uniform float sparkle = 5.0;
uniform float ceiling = 1.15;

void fragment() {
	float around = UV.x * flats;
	float across = fract(around) - 0.5;
	float top = cut_to - arch * 4.0 * across * across;
	float soft = max(fwidth(UV.y), 0.0004);
	float cut = smoothstep(cut_from, cut_from + 0.003, UV.y) * (1.0 - smoothstep(top - soft, top + soft, UV.y)) * step(0.5, flats);

	// A flat has one direction all across: the round normal turned back to the flat's middle.
	float lean = -across * TAU / max(flats, 1.0);
	vec3 round_normal = normalize(NORMAL);
	vec3 flat_normal = normalize(round_normal * cos(lean) + normalize(TANGENT) * sin(lean));
	vec3 n = normalize(mix(round_normal, flat_normal, cut * 0.92));

	// The ridges between the flats and the rim of the cutting are ground a little rough and bright.
	float line = clamp(fwidth(around) * 1.4, 0.03, 0.5);
	float ridge = cut * smoothstep(0.5 - line, 0.5, abs(across)) * min(1.0, 0.09 / line);
	float rim = step(0.5, flats) * smoothstep(cut_from, cut_from + 0.003, UV.y)
			* (1.0 - smoothstep(0.0, soft * 1.5 + 0.0005, abs(UV.y - top))) * min(1.0, 0.0012 / soft);
	float bright = max(max(ridge, rim) * 0.7, COLOR.r);

	NORMAL = n;
	float turned = 1.0 - clamp(dot(n, VIEW), 0.0, 1.0);
	float edge = pow(turned, 2.6);
	float solid = clamp(body + edge * wall + bright * 0.5, 0.0, 0.9);
	ALBEDO = tint * mix(0.35, 1.0, clamp(bright + edge * 0.5, 0.0, 1.0)) * solid;
	ALPHA = solid * 0.8;
	ROUGHNESS = 0.06;
	SPECULAR = 0.6;
}

void light() {
	vec3 lamp = LIGHT_COLOR / PI * ATTENUATION;
	float facing = max(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0);
	// A tight glint in a softer sheen.
	float lobe = pow(facing, 900.0) + 0.05 * pow(facing, 60.0);
	SPECULAR_LIGHT += min(lamp * lobe * sparkle, vec3(ceiling));
	DIFFUSE_LIGHT += min(lamp * (0.35 + 0.65 * max(dot(NORMAL, LIGHT), 0.0)), vec3(1.6));
}
