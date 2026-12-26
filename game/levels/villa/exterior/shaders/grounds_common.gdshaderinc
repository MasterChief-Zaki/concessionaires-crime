// Shared by everything on the villa's ground: where water stands, how rain rings on it and how wet
// things mirror the night. World-space, so flags, gravel, setts and the basin agree. Original
// implementation.
#ifdef WET_LAMPS
#include "res://levels/villa/exterior/shaders/exterior_lamps.gdshaderinc"
#else
#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"
#endif

// Low ground, 0 dry .. 1 deepest. The same field as wet_ground.gdshader, so puddles run on from the
// terrace and the street into the grounds.
float gr_hollow(vec2 p) {
	return ex_fbm(p * 0.22 + 1.7, 4);
}

// Rings from drops landing in standing water, as a slope in xz. near fades them out with distance.
vec2 gr_ripples(vec2 p, float t, float rate) {
	vec2 acc = vec2(0.0);
	for (int layer = 0; layer < 2; layer++) {
		float cell = layer == 0 ? 0.33 : 0.19;
		vec2 g = p / cell + float(layer) * 7.3;
		vec2 id = floor(g);
		for (int j = -1; j <= 1; j++) {
			for (int i = -1; i <= 1; i++) {
				vec2 cid = id + vec2(float(i), float(j));
				vec3 h = ex_hash32(cid);
				float beat = t * (0.8 + h.z * 0.7) * rate + h.z * 11.0;
				// Each fall lands somewhere new in its cell.
				vec2 c = cid + 0.15 + 0.7 * ex_hash32(cid + floor(beat) * 3.1).xy;
				vec2 d = g - c;
				float l = length(d);
				float age = fract(beat);
				float r = age * 0.95;
				float ring = sin(clamp((l - r) * 26.0, -3.1416, 3.1416)) * smoothstep(0.13, 0.0, abs(l - r));
				acc += d / max(l, 1e-3) * ring * (1.0 - age) * (1.0 - age);
			}
		}
	}
	return acc * 0.25;
}

// What a wet surface mirrors when no lamp or window is in the way: the lit cloud. Cheap, for surfaces
// too rough to show its shape.
vec3 gr_clouds(vec3 r, float flash, vec3 flash_dir) {
	float up = clamp(r.y * 0.5 + 0.5, 0.0, 1.0);
	return mix(EX_HAZE * 0.7, EX_HAZE * 1.6 + EX_CITY_GLOW * 0.10, up)
		+ vec3(0.5, 0.58, 0.8) * flash * 0.12 * max(dot(r, normalize(flash_dir)), 0.0);
}

float gr_fresnel(vec3 view_w, vec3 n) {
	return 0.04 + 0.96 * pow(1.0 - clamp(dot(-view_w, n), 0.0, 1.0), 5.0);
}

// Swaying in the wet wind, as foliage.gdshader does it, so old and new trees keep time.
vec3 gr_sway(vec3 vertex, vec3 origin, float height, float amount, vec2 wind, float flutter, float weight, float t) {
	float phase = dot(origin, vec3(0.37, 0.0, 0.61));
	float h = clamp(vertex.y / height, 0.0, 1.5);
	float gust = 0.6 + 0.4 * sin(t * 0.23 + phase * 0.3) * sin(t * 0.071 + phase);
	float bend = (sin(t * 0.9 + phase) * 0.6 + sin(t * 1.7 + phase * 1.3) * 0.25 + 0.5) * gust;
	vec3 offset = vec3(wind.x, 0.0, wind.y) * bend * amount * h * h;
	float f = sin(t * 4.7 + dot(vertex, vec3(1.3, 0.7, 1.1)) * 2.0 + phase) * flutter * weight * gust;
	// Heavy drops knock single leaves down now and then.
	float knock = pow(max(sin(t * 2.3 + dot(vertex, vec3(5.1, 3.7, 4.3))), 0.0), 24.0) * flutter * weight;
	return offset + vec3(f * 0.6, f - knock, f * 0.4);
}
