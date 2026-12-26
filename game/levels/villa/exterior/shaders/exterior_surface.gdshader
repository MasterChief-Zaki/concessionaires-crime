// The villa's outside and everything built round it: render, stone, timber, copper, iron. A texture
// set laid on in world space (so no wall tiles visibly and no mesh needs UVs), then years of weather:
// painted stripes, repairs, fallen render with the brick behind it, rising damp, rain runs and soot.
// Materials are written by art/source/exterior/make_exterior_materials.py. Original implementation.
//
// Vertex colour carries what depends on the form (baked by exterior_kit.py); white is neutral, so a
// mesh without colours works too:
//   r  open to the sky (1) .. tucked into a corner (0)
//   g  clean (1) .. right under a dripping ledge (0)
//   b  rained on (1) .. sheltered (0)
//   a  paint: 1 the material's tint, 0.5 a worn edge, 0 its second colour (stripe_b)
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#include "res://levels/villa/exterior/shaders/exterior_common.gdshaderinc"

group_uniforms Surface;
uniform sampler2D albedo_tex : source_color, hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D grime_tex : hint_default_black, filter_linear_mipmap, repeat_enable;
/// The colour of the surface, and the colour it bleaches to between the two heights in high_range.
uniform vec3 tint : source_color = vec3(0.8);
uniform vec3 tint_high : source_color = vec3(0.8);
uniform vec2 high_range = vec2(100.0, 101.0);
/// Brings the texture's mean to 1, so tint is the colour one sees.
uniform float tex_gain = 1.0;
/// Take only the texture's light and dark, not its colour.
uniform float tex_grey : hint_range(0.0, 1.0) = 0.0;
/// Metres per repeat.
uniform float tex_scale = 2.0;
uniform float normal_strength = 0.6;
/// Take the texture from the mesh UVs instead of world space (grain along a board, carved panels).
uniform bool use_uv = false;
uniform float roughness_dry : hint_range(0.0, 1.0) = 0.85;
uniform float metallic : hint_range(0.0, 1.0) = 0.0;

group_uniforms Weather;
uniform float wetness : hint_range(0.0, 1.0) = 0.6;
uniform float streaks : hint_range(0.0, 1.0) = 0.5;
uniform float soot : hint_range(0.0, 1.0) = 0.4;
uniform float damp_top = -10.0;
uniform float patch_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec3 patch_tint : source_color = vec3(0.55, 0.4, 0.33);
/// One broad repair at a known place: its middle and half size in the world (size 0 for none).
uniform vec3 repair_at = vec3(0.0);
uniform vec3 repair_size = vec3(0.0);
/// How much render has fallen off, showing the brick.
uniform float loss : hint_range(0.0, 1.0) = 0.0;
/// Brickwork all over (a bare chimney).
uniform bool brick = false;
/// What the weather turns it into (silvered timber, bare wood under paint, rust) and how much of it.
uniform vec3 weather_tint : source_color = vec3(0.4);
uniform float weather_amount : hint_range(0.0, 1.0) = 0.0;
uniform float weather_scale = 6.0;
uniform float weather_edge = 0.25;
/// How much one object may differ from the next.
uniform float vary : hint_range(0.0, 1.0) = 0.0;

group_uniforms Stripes;
uniform bool stripes_on = false;
uniform vec3 stripe_a : source_color = vec3(0.72, 0.58, 0.37);
uniform vec3 stripe_b : source_color = vec3(0.25, 0.06, 0.04);
uniform float stripe_base = 0.50;
uniform float stripe_height = 0.38;
uniform float stripe_top = 5.05;

group_uniforms Night;
uniform float sky_fill = 1.0;
uniform float haze = 0.010;
uniform float flash = 0.0;
uniform vec3 flash_dir = vec3(0.5, 0.3, -0.8);

varying vec3 world_pos;
varying vec3 world_n;
varying flat float object_seed;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_n = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	object_seed = ex_hash21(floor(MODEL_MATRIX[3].xz * 3.7) + floor(MODEL_MATRIX[3].y * 1.9));
}

// Brickwork in wall space (along, up): r mortar, g the brick's own shade.
vec2 bricks(vec2 p) {
	vec2 q = p / vec2(0.235, 0.078);
	q.x += 0.5 * mod(floor(q.y), 2.0);
	vec2 f = fract(q);
	vec2 e = min(f, 1.0 - f) * vec2(0.235, 0.078);
	return vec2(1.0 - smoothstep(0.003, 0.008, min(e.x, e.y)), ex_hash21(floor(q)));
}

void fragment() {
	vec3 n = normalize(world_n);
	vec3 w = pow(abs(n), vec3(6.0));
	w /= w.x + w.y + w.z;
	// Never quite black: the corner of a wall still sees the wet ground and the lit cloud.
	float ao = mix(0.38, 1.0, COLOR.r);
	float ledge = 1.0 - COLOR.g;
	float rained = COLOR.b;
	float worn = 1.0 - clamp(abs(COLOR.a - 0.5) * 4.0, 0.0, 1.0);
	float second = 1.0 - smoothstep(0.2, 0.3, COLOR.a);
	float wall = 1.0 - smoothstep(0.3, 0.7, w.y);
	float top = smoothstep(0.5, 0.9, n.y);
	// Position on the wall: along it and up.
	vec2 q = vec2(w.x > w.z ? world_pos.z : world_pos.x, world_pos.y);

	// ---- the texture set
	vec3 tex;
	vec3 nw = n;
	if (use_uv) {
		tex = texture(albedo_tex, UV).rgb;
		vec2 txy = texture(normal_tex, UV).xy * 2.0 - 1.0; // the compressed texture keeps two channels only
		vec3 t = vec3(txy, sqrt(max(0.0, 1.0 - dot(txy, txy))));
		vec3 nv = normalize(TANGENT * t.x * normal_strength + BINORMAL * t.y * normal_strength + NORMAL * max(t.z, 0.2));
		nw = normalize((INV_VIEW_MATRIX * vec4(nv, 0.0)).xyz);
		// Carving: the slopes gather dirt.
		tex *= mix(1.0, smoothstep(0.35, 0.95, t.z), clamp(normal_strength - 0.8, 0.0, 1.0));
	} else {
		vec3 p = world_pos / tex_scale;
		vec2 ux = p.zy;
		vec2 uy = p.xz + 0.37;
		vec2 uz = p.xy + 0.71;
		vec2 dxx = dFdx(ux), dxy = dFdy(ux), dyx = dFdx(uy), dyy = dFdy(uy), dzx = dFdx(uz), dzy = dFdy(uz);
		tex = vec3(0.0);
		vec3 bend = vec3(0.0);
		if (w.x > 0.02) {
			tex += textureGrad(albedo_tex, ux, dxx, dxy).rgb * w.x;
			vec2 t = textureGrad(normal_tex, ux, dxx, dxy).xy * 2.0 - 1.0;
			bend += vec3(0.0, t.y, t.x) * w.x;
		}
		if (w.y > 0.02) {
			tex += textureGrad(albedo_tex, uy, dyx, dyy).rgb * w.y;
			vec2 t = textureGrad(normal_tex, uy, dyx, dyy).xy * 2.0 - 1.0;
			bend += vec3(t.x, 0.0, t.y) * w.y;
		}
		if (w.z > 0.02) {
			tex += textureGrad(albedo_tex, uz, dzx, dzy).rgb * w.z;
			vec2 t = textureGrad(normal_tex, uz, dzx, dzy).xy * 2.0 - 1.0;
			bend += vec3(t.x, t.y, 0.0) * w.z;
		}
		nw = normalize(n + bend * normal_strength);
	}
	tex = mix(tex, vec3(dot(tex, vec3(0.3333))), tex_grey) * tex_gain;

	// ---- noise that every kind of age shares
	vec3 gp = world_pos * 0.22;
	vec3 g = texture(grime_tex, gp.zy).rgb * w.x + texture(grime_tex, gp.xz + 0.37).rgb * w.y + texture(grime_tex, gp.xy + 0.71).rgb * w.z;
	vec2 fq = wall > 0.5 ? q : world_pos.xz;
	float soft = texture(grime_tex, fq * 1.3 + 0.19).g;
	float fine = soft * 0.45 + ex_fbm(fq * 13.0, 3) * 0.65;
	float runs = max(smoothstep(0.04, 0.5, texture(grime_tex, vec2(q.x * 0.47, q.y * 0.045 + 0.3)).b),
		smoothstep(0.45, 0.85, ex_noise(vec2(q.x * 8.0, q.y * 0.45))) * 0.8);
	float big = texture(grime_tex, fq * 0.071 + 0.53).r;

	// ---- paint
	vec3 paint = mix(tint, tint_high, smoothstep(high_range.x, high_range.y, world_pos.y + (g.g - 0.5) * 2.0));
	float rough = roughness_dry;
	float metal = metallic;
	if (stripes_on) {
		float y = world_pos.y + (fine - 0.5) * 0.022 + (g.g - 0.5) * 0.018;
		float k = (y - stripe_base) / stripe_height;
		float inside = step(0.0, k) * step(world_pos.y, stripe_top);
		float odd = mod(floor(k), 2.0) * inside;
		// The red was brushed on over the cream: thin along its edges and rubbed through in places.
		float edge = min(fract(k), 1.0 - fract(k)) * stripe_height;
		float cover = smoothstep(-0.01, 0.05, edge + (fine - 0.55) * 0.05) * (1.0 - 0.55 * smoothstep(0.5, 0.78, g.r * 0.6 + fine * 0.45));
		paint = mix(stripe_a, stripe_b, odd * mix(0.45, 1.0, cover));
	}
	paint = mix(paint, stripe_b, second * (0.72 + 0.28 * (1.0 - smoothstep(0.45, 0.75, fine))));
	paint *= 1.0 + (object_seed - 0.5) * vary;
	vec3 base = paint * tex;
	base *= 0.86 + 0.28 * g.r;

	// ---- repairs: patches of a newer, pinker render with a trowelled edge
	float mend = 0.0;
	if (patch_amount > 0.0) {
		float f = big * 0.65 + g.g * 0.35;
		mend = smoothstep(0.0, 0.012, f - mix(0.85, 0.5, patch_amount)) * wall;
	}
	if (repair_size.y > 0.0) {
		vec3 d = (abs(world_pos - repair_at) - repair_size) + (g.g - 0.5) * 0.7 + (fine - 0.5) * 0.12;
		mend = max(mend, 1.0 - smoothstep(0.0, 0.015, max(d.x, max(d.y, d.z))));
	}
	base = mix(base, patch_tint * mix(vec3(1.0), tex, 0.6) * (0.9 + 0.2 * fine), mend * 0.85);

	// ---- weathering of the material itself: silvered timber, bare wood, rust, verdigris gone
	if (weather_amount > 0.0) {
		float f = texture(grime_tex, (use_uv ? UV * vec2(1.0, 0.35) : fq * vec2(1.0, 0.5)) * weather_scale * 0.17 + object_seed).g;
		float where = rained * 0.55 + f * 0.6 + worn * 0.6 + ledge * 0.2;
		float m = smoothstep(1.0 - weather_amount, 1.0 - weather_amount + weather_edge, where);
		base = mix(base, weather_tint * mix(vec3(1.0), tex, 0.7), m);
		rough = mix(rough, 0.85, m * 0.6);
		metal *= 1.0 - m;
	} else {
		base = mix(base, base * 1.25 + 0.015, worn * (0.5 + 0.5 * fine));
	}

	// ---- render gone: brick, a step back, with a shadow under the broken lip
	float gone = brick ? 1.0 : 0.0;
	float shade = 0.0;
	if (loss > 0.0) {
		float low = exp(-max(world_pos.y + 0.3, 0.0) * 0.9);
		float th = 0.97 - loss * (0.22 + 0.35 * low + 0.2 * ledge);
		float f = big * 0.45 + g.r * 0.3 + fine * 0.3;
		gone = smoothstep(th, th + 0.01, f) * wall;
		vec2 lip = fq + vec2(0.0, 0.022);
		float above = big * 0.45 + g.r * 0.3 + (texture(grime_tex, lip * 1.3 + 0.19).g * 0.45 + ex_fbm(lip * 13.0, 3) * 0.65) * 0.3;
		shade = clamp(gone - smoothstep(th, th + 0.01, above), 0.0, 1.0);
	}
	if (gone > 0.0) {
		vec2 b = bricks(q);
		vec3 clay = mix(vec3(0.20, 0.075, 0.045), vec3(0.31, 0.135, 0.08), b.y) * (0.75 + 0.5 * fine);
		clay = mix(clay, vec3(0.27, 0.235, 0.19), b.x * 0.8);
		base = mix(base, clay * (1.0 - 0.6 * shade), gone);
		rough = mix(rough, 0.95, gone);
	}

	// ---- damp from the ground, runs under ledges, soot in the corners
	float damp = smoothstep(damp_top + 0.35, damp_top - 0.5, world_pos.y + (g.g - 0.5) * 1.1) * wall;
	base *= mix(vec3(1.0), vec3(0.62, 0.66, 0.56), damp * 0.8);
	float run = ledge * (0.3 + 0.9 * runs) + streaks * 0.35 * runs * rained;
	base = mix(base, base * vec3(0.30, 0.28, 0.27), clamp(run * streaks * 1.5, 0.0, 0.85) * wall);
	float dirt = soot * clamp((1.0 - ao) * 1.1 + top * 0.35 * g.r, 0.0, 1.0);
	base = mix(base, base * vec3(0.34, 0.31, 0.29), dirt * 0.8);

	// ---- wet
	float wet = wetness * (0.3 + 0.7 * rained) * (0.75 + 0.5 * runs);
	wet = clamp(max(wet, damp * 0.6), 0.0, 1.0);
	float pool = top * rained * smoothstep(0.5, 0.62, big * 0.6 + g.g * 0.4) * step(0.01, wetness);
	base *= mix(1.0, 0.62, wet) * mix(1.0, 0.7, pool);
	rough = mix(mix(rough, 0.34, wet * 0.75), 0.05, pool);
	nw = normalize(mix(nw, n, pool * 0.9));

	// Lamps out here cast no shadows, so the corners darken by themselves.
	ALBEDO = base * mix(1.0, ao, 0.65);
	ROUGHNESS = clamp(rough + (fine - 0.5) * 0.12, 0.04, 1.0);
	METALLIC = metal;
	SPECULAR = 0.5 * mix(0.3, 1.0, ao);
	NORMAL = normalize((VIEW_MATRIX * vec4(nw, 0.0)).xyz);

	// The cloudy sky: a soft fill, and its reflection in what is wet.
	vec3 eye = INV_VIEW_MATRIX[3].xyz;
	vec3 view_w = normalize(world_pos - eye);
	float fres = 0.04 + 0.96 * pow(1.0 - max(dot(-view_w, nw), 0.0), 5.0);
	float up = clamp(reflect(view_w, nw).y * 0.5 + 0.5, 0.0, 1.0);
	vec3 clouds = mix(EX_HAZE * 0.8, EX_HAZE * 1.6 + EX_CITY_GLOW * 0.10, up) + vec3(0.5, 0.58, 0.8) * flash * 0.12 * max(dot(nw, normalize(flash_dir)), 0.0);
	EMISSION = ex_sky_fill(nw, sky_fill) * base * 2.0 * ao * ao + clouds * fres * mix(0.25, 1.0, max(wet * 0.7, pool)) * ao;

	FOG = vec4(EX_HAZE, ex_haze_amount(length(world_pos - eye), haze));
}
