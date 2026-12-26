// Lamps mirrored in wet ground. A lamp lights the ground only within its reach, but wet stone shows it from
// much further off, as a streak drawn out towards the eye. VillaExterior gives every material that takes
// light_count the lamps, and the boxes of the house, which hide the lamps behind it. Original implementation.
#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

const int EX_MAX_LAMPS = 40;
const int EX_MAX_BOXES = 12;

/// xyz position, w how brightly it shows.
uniform vec4 lights[EX_MAX_LAMPS];
/// rgb colour, a reach in metres.
uniform vec4 light_colors[EX_MAX_LAMPS];
uniform int light_count = 0;
uniform vec4 box_min[EX_MAX_BOXES];
uniform vec4 box_max[EX_MAX_BOXES];
uniform int box_count = 0;
uniform float lamp_mirror = 4.0;

// How far a ray runs before it meets the house.
float ex_house_hit(vec3 p, vec3 dir) {
	vec3 inv = 1.0 / (dir + vec3(1e-5));
	float hit = 1e4;
	for (int i = 0; i < EX_MAX_BOXES; i++) {
		if (i >= box_count) {
			break;
		}
		vec3 a = (box_min[i].xyz - p) * inv;
		vec3 b = (box_max[i].xyz - p) * inv;
		vec3 lo = min(a, b);
		vec3 hi = max(a, b);
		float enter = max(lo.x, max(lo.y, lo.z));
		float leave = min(hi.x, min(hi.y, hi.z));
		if (enter > 0.0 && enter < leave) {
			hit = min(hit, enter);
		}
	}
	return hit;
}

// view_w runs from the eye to p; n is the rough normal, close to straight up.
vec3 ex_lamp_mirror(vec3 p, vec3 view_w, vec3 n, float rough) {
	float ndv = max(dot(-view_w, n), 0.02);
	if (light_count == 0 || n.y < 0.5) {
		return vec3(0.0);
	}
	float stop = ex_house_hit(p + vec3(0.0, 0.05, 0.0), normalize(vec3(view_w.x, abs(view_w.y) + 0.02, view_w.z)));
	// Never sharper than a lantern is wide.
	float a = max(rough * rough, 0.012);
	float a2 = a * a;
	vec3 sum = vec3(0.0);
	for (int i = 0; i < EX_MAX_LAMPS; i++) {
		if (i >= light_count) {
			break;
		}
		vec3 to = lights[i].xyz - p;
		float d2 = dot(to, to);
		float d = sqrt(d2);
		float reach = light_colors[i].a;
		// Near by, the light itself does it.
		float far = smoothstep(reach * 0.3, reach * 0.9, d) * (1.0 - smoothstep(70.0, 110.0, d)) * lights[i].w;
		vec3 l = to / d;
		float ndl = dot(n, l);
		if (far <= 0.001 || ndl <= 0.0 || d > stop + 3.0) {
			continue;
		}
		vec3 h = normalize(l - view_w);
		float ndh = max(dot(n, h), 0.0);
		float k = ndh * ndh * (a2 - 1.0) + 1.0;
		float shape = a2 / (PI * k * k);
		float vis = 0.5 / (ndl * sqrt(ndv * ndv * (1.0 - a2) + a2) + ndv * sqrt(ndl * ndl * (1.0 - a2) + a2));
		float f = 0.04 + 0.96 * pow(1.0 - max(dot(h, l), 0.0), 5.0);
		sum += light_colors[i].rgb * min(shape * vis * f * ndl * far * 5.0 / d2, 6.0);
	}
	return sum * lamp_mirror;
}

// The broad sheen a lamp close by lays over rough wet asphalt, all the way from its foot towards the eye: the
// light itself makes only the bright heart of it. dull is how rough the ground is.
vec3 ex_lamp_sheen(vec3 p, vec3 view_w, float dull) {
	vec2 to_eye = normalize(-view_w.xz + vec2(1e-4));
	vec3 sum = vec3(0.0);
	for (int i = 0; i < EX_MAX_LAMPS; i++) {
		if (i >= light_count) {
			break;
		}
		vec3 to = lights[i].xyz - p;
		float d2 = dot(to, to);
		if (d2 > 900.0 || to.y < 0.5) {
			continue;
		}
		float along = dot(to.xz, -to_eye);
		vec2 off = to.xz + to_eye * along;
		float wide = 0.35 + dull * to.y;
		float streak = exp(-dot(off, off) / (wide * wide)) * smoothstep(-1.5, 1.0, along);
		sum += light_colors[i].rgb * lights[i].w * streak * smoothstep(900.0, 100.0, d2) / (1.0 + d2 * 0.05);
	}
	return sum;
}
