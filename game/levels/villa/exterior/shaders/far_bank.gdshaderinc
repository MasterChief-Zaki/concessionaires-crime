// The far bank of the Nile: a low skyline of houses and blocks with the odd dome and minaret,
// lamps along the quay and lit windows. Shared by the bank itself and by the river, which
// mirrors it. Coordinates are metres along the bank (x) and above the water (y).

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

const float BANK_TOP = 2.6;

// Height of the skyline at x, and in .y a mask for minarets/domes (1) or blocks (0).
vec2 bank_skyline(float x) {
	float bw = 26.0;
	float bi = floor(x / bw);
	float fx = fract(x / bw);
	vec3 h = ex_hash32(vec2(bi, 3.7));
	// Blocks of different widths: split each cell in two at a random point.
	float split = 0.3 + 0.4 * h.x;
	float hl = BANK_TOP + 6.0 + 22.0 * h.y * h.y;
	float hr = BANK_TOP + 5.0 + 18.0 * ex_hash11(bi * 7.7 + 1.0);
	float y = fx < split ? hl : hr;
	// Parapets and water tanks break the flat roofs.
	y += step(0.8, ex_hash11(floor(x / 4.0) * 3.1)) * 1.6;
	float special = 0.0;
	// Now and then a dome or a minaret.
	float mi = floor(x / 180.0);
	vec3 m = ex_hash32(vec2(mi, 9.1));
	float mx = (mi + 0.2 + 0.6 * m.x) * 180.0;
	float dx = abs(x - mx);
	if (m.y < 0.6) {
		// Minaret: a slender shaft with a gallery and a pointed cap.
		float top = BANK_TOP + 38.0 + 12.0 * m.z;
		float shaft = step(dx, 1.4) * (top - 4.0);
		float gallery = step(dx, 2.2) * step(0.0, 1.0) * (top - 12.0);
		float cap = max(0.0, 1.0 - dx / 1.2) * 5.0 + top - 4.0;
		float my = max(max(shaft, gallery * step(dx, 2.2)), step(dx, 1.2) * cap);
		if (my > y) {
			y = my;
			special = 1.0;
		}
	}
	float di = floor((x + 90.0) / 240.0);
	vec3 dm = ex_hash32(vec2(di, 5.3));
	float dcx = (di + 0.3 + 0.4 * dm.x) * 240.0 - 90.0;
	float ddx = abs(x - dcx);
	if (dm.y < 0.55 && ddx < 9.0) {
		float drum = BANK_TOP + 14.0 + 6.0 * dm.z;
		float dome = drum + sqrt(max(81.0 - ddx * ddx, 0.0)) * 0.9;
		if (dome > y) {
			y = dome;
			special = 2.0;
		}
	}
	return vec2(y, special);
}

// Light given off by the far bank at q (metres along, metres up). sy stretches each light
// vertically (for its reflection in moving water).
vec3 bank_lights(vec2 q, float sy) {
	vec3 acc = vec3(0.0);
	// Quay lamps every 32 m, warm.
	float li = floor(q.x / 32.0 + 0.5);
	float lx = li * 32.0 + (ex_hash11(li * 4.1) - 0.5) * 6.0;
	vec2 dq = vec2((q.x - lx) / 0.9, (q.y - (BANK_TOP + 4.2)) / (0.9 + sy));
	acc += vec3(1.0, 0.66, 0.32) * 6.0 * exp(-dot(dq, dq)) * step(0.15, ex_hash11(li * 2.3));
	// Windows: a grid of 3.2 m bays and 3.1 m floors on the block faces, a few lit.
	vec2 sk = bank_skyline(q.x);
	if (q.y < sk.x - 1.0 && q.y > BANK_TOP + 2.0 && sk.y < 0.5) {
		vec2 c = vec2(floor(q.x / 3.2), floor((q.y - BANK_TOP) / 3.1));
		vec3 h = ex_hash32(c + 11.0);
		if (h.x < 0.13) {
			vec2 f = vec2(fract(q.x / 3.2) - 0.5, fract((q.y - BANK_TOP) / 3.1) - 0.5);
			vec2 w = vec2(f.x / 0.22, f.y / (0.3 + sy / 3.1));
			float lit = exp(-dot(w, w) * 2.0);
			acc += mix(vec3(1.0, 0.6, 0.28), vec3(1.0, 0.85, 0.6), h.y) * lit * (1.2 + 2.0 * h.z);
		}
	}
	// A string of lights on a minaret gallery.
	if (sk.y > 0.5 && sk.y < 1.5 && q.y > sk.x - 16.0 && q.y < sk.x - 10.0) {
		float g = exp(-pow((q.y - (sk.x - 12.5)) / (0.5 + sy * 0.5), 2.0));
		acc += vec3(1.0, 0.82, 0.55) * g * 1.5;
	}
	return acc;
}
