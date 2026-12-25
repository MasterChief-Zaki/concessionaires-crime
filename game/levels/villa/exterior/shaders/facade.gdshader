// Facades of the neighbouring apartment buildings: rain-dark stucco, rows of tall windows with
// wooden shutters, and here and there a lit room behind thin curtains. Ground floors have shop
// fronts behind rolled shutters. Window layout comes from the mesh: UV is metres along the
// facade and up from the ground; COLOR carries the face kind (r: 0.25 windowed, 0.5 plain,
// 0.75 iron railing), the building's seed (g) and its style (b). Original implementation.
shader_type spatial;
render_mode cull_disabled, ambient_light_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

uniform float haze = 0.010;
uniform float sky_fill = 1.0;
uniform float lit_fraction = 0.3;
uniform float window_glow = 1.7;
/// Share of the ground-floor shops still open; a plain lit front, so only for buildings seen from far off.
instance uniform float open_shops = 0.12;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;
varying vec3 world_n;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

vec3 stucco(float seed) {
	float k = ex_hash11(seed * 13.1);
	vec3 a = vec3(0.78, 0.68, 0.52); // sand
	vec3 b = vec3(0.74, 0.56, 0.44); // faded terracotta
	vec3 c = vec3(0.70, 0.69, 0.64); // grey limewash
	vec3 d = vec3(0.82, 0.76, 0.62); // cream
	return k < 0.25 ? a : (k < 0.5 ? b : (k < 0.75 ? c : d));
}

void fragment() {
	float kind = floor(COLOR.r * 4.0 + 0.5);
	float seed = floor(COLOR.g * 255.0 + 0.5);
	float style = COLOR.b; // 0 belle epoque, 1 art deco
	vec2 p = UV;
	float t = TIME;
	vec3 wall = stucco(seed);
	// Age and rain: streaks under sills, a damp band at the foot, grime in the hollows.
	float streak = ex_fbm(vec2(p.x * 3.0, p.y * 0.25 + seed), 4);
	float grime = ex_fbm(p * 0.4 + seed, 4);
	wall *= 0.72 + 0.35 * grime;
	wall *= 1.0 - 0.25 * smoothstep(0.5, 0.8, streak);
	wall *= 1.0 - 0.3 * (1.0 - smoothstep(0.0, 1.2, p.y));
	vec3 base = wall * 0.4; // soaked
	float rough = 0.55;
	vec3 emit = vec3(0.0);
	float metal = 0.0;

	bool deco = style > 0.5;
	float bay = deco ? 3.6 : 3.1;
	float ground_h = deco ? 4.4 : 4.8;
	float floor_h = deco ? 3.3 : 3.6;

	if (kind > 0.5 && kind < 1.5) {
		float fi = p.y < ground_h ? 0.0 : 1.0 + floor((p.y - ground_h) / floor_h);
		float fy = p.y < ground_h ? p.y : mod(p.y - ground_h, floor_h);
		float bi = floor(p.x / bay);
		float fx = mod(p.x, bay) - bay * 0.5;
		vec3 h = ex_hash32(vec2(bi + seed * 7.0, fi + seed * 3.0));

		// String course at each floor line, slightly proud and paler.
		float course = smoothstep(0.0, 0.03, fy) * (1.0 - smoothstep(0.22, 0.26, fy));
		if (fi > 0.0) {
			base = mix(base, wall * 0.62, 1.0 - smoothstep(0.0, 0.25, fy));
		}

		if (fi < 0.5) {
			// Ground floor: rusticated piers, shop fronts behind rolled iron shutters.
			float rust = step(0.92, fract(p.y / 0.45)) * 0.35;
			base *= 1.0 - rust;
			float hw = bay * 0.36;
			if (abs(fx) < hw && fy > 0.25 && fy < ground_h - 0.9) {
				float shop = h.x;
				if (shop < open_shops) {
					// One shop still open late on New Year's Eve.
					float glow = 0.8 + 0.2 * ex_noise(vec2(fx * 4.0, fy * 2.0));
					emit = vec3(1.0, 0.68, 0.36) * glow * window_glow * 0.55;
					base = vec3(0.02);
					rough = 0.1;
				} else {
					float rib = 0.5 + 0.5 * sin(fy * 70.0);
					base = mix(vec3(0.05, 0.055, 0.05), vec3(0.1, 0.1, 0.09), rib) * (0.7 + 0.3 * h.y);
					rough = 0.35;
					metal = 0.5;
				}
			}
		} else {
			// Upper floors: tall windows (belle epoque) or wide ones (art deco).
			float ww = deco ? 0.95 : 0.62;
			float sill = deco ? 0.85 : 0.45;
			float head = deco ? 2.55 : 2.95;
			// Art deco: a run of vertical fins between bays.
			if (deco && abs(abs(fx) - bay * 0.5) < 0.1) {
				base = wall * 0.62;
			}
			float inx = ww - abs(fx);
			float iny = min(fy - sill, head - fy);
			if (inx > 0.0 && iny > 0.0) {
				float frame = 1.0 - step(0.07, min(inx, iny));
				float state = h.y;
				float lit = step(1.0 - lit_fraction, state);
				float shutter = (1.0 - lit) * step(0.45, h.z);
				vec2 w = vec2(fx / ww, (fy - sill) / (head - sill)); // -1..1, 0..1
				if (frame > 0.5) {
					base = vec3(0.07, 0.05, 0.035);
					rough = 0.5;
				} else if (shutter > 0.5) {
					// Louvred wooden shutters, painted green or brown, closed against the rain.
					float louvre = 0.5 + 0.5 * sin(fy * 62.0);
					vec3 paint = h.x < 0.5 ? vec3(0.13, 0.17, 0.12) : vec3(0.2, 0.13, 0.08);
					float split = smoothstep(0.02, 0.0, abs(w.x));
					base = paint * (0.55 + 0.45 * louvre) * (1.0 - split * 0.7);
					rough = 0.45;
				} else if (lit > 0.5) {
					// A lit room: curtains with folds, a lamp somewhere inside, glazing bars.
					float folds = 0.6 + 0.4 * sin(w.x * 18.0 + h.x * 9.0) * ex_noise(vec2(w.x * 6.0, 1.0));
					float lamp = exp(-pow((w.x - (h.z - 0.5) * 1.2) * 1.4, 2.0)) * (0.6 + 0.4 * w.y);
					vec3 warm = mix(vec3(1.0, 0.5, 0.2), vec3(1.0, 0.74, 0.46), h.x) * (0.55 + 0.7 * fract(h.z * 7.3));
					float bars = max(step(abs(w.x), 0.025), step(abs(fract(w.y * 3.0) - 0.5), 0.02));
					float open = smoothstep(0.25, 0.12, abs(w.x)) * step(0.7, h.x);
					emit = warm * (0.35 + 0.65 * lamp) * mix(folds, 1.3, open) * window_glow * (1.0 - bars * 0.85);
					// Someone moves in the room now and then.
					float who = step(0.85, h.z) * smoothstep(0.1, 0.0, abs(w.x - sin(t * 0.21 + h.x * 9.0) * 0.6)) * step(w.y, 0.75);
					emit *= 1.0 - who * 0.7;
					base = vec3(0.02);
					rough = 0.08;
				} else {
					// Dark glass: a dim room, the sky caught in it.
					vec3 v = normalize(world_pos - INV_VIEW_MATRIX[3].xyz);
					vec3 r = reflect(v, world_n);
					float bars = max(step(abs(w.x), 0.025), step(abs(fract(w.y * 3.0) - 0.5), 0.02));
					base = vec3(0.012, 0.012, 0.014) * (1.0 + bars * 3.0);
					emit = ex_sky(r, t, flash, flash_dir) * 0.35 * (1.0 - bars) + vec3(0.03, 0.02, 0.012) * h.x * 0.4;
					rough = 0.06;
				}
			} else if (inx > -0.12 && inx <= 0.0 && iny > -0.12 && fy < head + 0.12) {
				// Moulded surround, paler stucco.
				base = wall * 0.66;
			}
			// Belle epoque: a pediment over the first-floor windows.
			if (!deco && fi < 1.5 && abs(fx) < ww + 0.18 && fy > head + 0.12 && fy < head + 0.38) {
				base = wall * 0.7;
			}
		}
		base *= 1.0 - course * 0.0;
	} else if (kind > 2.5) {
		// Wrought-iron balcony railing: bars, a top rail and a bottom rail, open between.
		float bar = step(abs(fract(p.x / 0.12) - 0.5), 0.09);
		float rails = step(fract(p.y) , 0.06) + step(0.94, fract(p.y));
		float scroll = step(abs(fract(p.y) - 0.82), 0.025);
		if (bar + rails + scroll < 0.5) {
			discard;
		}
		base = vec3(0.03, 0.03, 0.028);
		rough = 0.3;
		metal = 0.6;
	} else if (kind > 1.5) {
		// Plain parts: cornices, slabs, parapets and the blind side walls.
		base = wall * 0.5 * (0.8 + 0.3 * ex_noise(p * 2.0));
	}

	ALBEDO = base;
	ROUGHNESS = rough;
	METALLIC = metal;
	vec3 nw = normalize(world_n);
	EMISSION = emit + ex_sky_fill(nw, sky_fill) * base * 1.6;
	float d = length(world_pos - INV_VIEW_MATRIX[3].xyz);
	FOG = vec4(EX_HAZE, ex_haze_amount(d, haze) * (1.0 - clamp(length(emit) * 0.08, 0.0, 0.5)));
}
