// Shared by the ghost spectacles' shaders (ghost_acetate*, ghost_gold, ghost_lens, ghost_afterimage).
// Everything works in the mesh's own space, in metres: x to the wearer's left, y up, z out of the front.

uniform sampler3D mottle : filter_linear_mipmap, repeat_enable;
// How much of a ghost it is: 0 plain spectacles, 1 a spectre. GhostGlasses.Strength drives it.
uniform float ghost : hint_range(0.0, 1.0) = 0.0;
// How much of it is here at all: 0 gone, 1 whole. It draws itself in from the bridge to the ear tips.
uniform float presence : hint_range(0.0, 1.0) = 1.0;
// Extra light inside it for a moment (speaking, arriving), 0 to 1.
uniform float warmth : hint_range(0.0, 1.0) = 0.0;
// How wide the glints are open, which is how much of their light falls on the frame around them.
uniform float eyes : hint_range(0.0, 1.5) = 1.0;
uniform vec3 lamp_color : source_color = vec3(1.0, 0.56, 0.2);
uniform vec3 breath_color : source_color = vec3(0.74, 0.86, 1.0);
uniform vec3 glint_color : source_color = vec3(1.0, 0.90, 0.70);
// Where this mesh starts and ends in the order the parts arrive: x at the bridge or hinge, y at the far end.
uniform vec2 arrival = vec2(0.0, 0.55);

const float TILE = 0.040; // the mottle volume repeats every 40 mm

// The block is cut at a slant, so no line along the frame ever comes back to the same place in it.
const mat3 SLANT = mat3(vec3(0.803, 0.422, 0.421), vec3(-0.561, 0.775, 0.292), vec3(-0.203, -0.471, 0.859));

vec3 in_block(vec3 at) {
	return SLANT * at / TILE;
}

// How far gone it is, 0 while the tortoiseshell is solid (see GhostGlasses.SpectralFrom) to 1. It starts briskly, so
// that half way up the scale is plainly half a ghost.
float spectre() {
	float left = 1.0 - clamp((ghost - 0.3) / 0.7, 0.0, 1.0);
	return 1.0 - left * left;
}
// The rounded edge of a transparent body holds more light than its middle. Where a whole edge falls inside a pixel
// or two its average is used, so a thin wire does not break into dashes. spread is how fast the angle changes
// from one pixel to the next.
float edge_light(float facing, float spread) {
	float edge = pow(1.0 - clamp(facing, 0.0, 1.0), 2.6);
	return mix(edge, 0.14, smoothstep(0.15, 0.6, spread));
}

// The light of the two glints on the frame around them, for a ghost in a dark room.
float eyeshine(vec3 at) {
	vec2 away = vec2(abs(at.x) - 0.036, at.y + 0.0078);
	return exp(-length(vec3(away, at.z)) / 0.026) * eyes * smoothstep(0.0, 0.18, ghost);
}

// How far this spot has arrived: below 0 it is not here yet, just above 0 it is catching light.
// along is 0 at the bridge (or hinge) and 1 at the far end; grain is the volume's flat noise; haste above 1
// brings a material in ahead of the others.
float arrived(float along, float grain, float haste) {
	float turn = mix(arrival.x, arrival.y, along) * 0.8 + grain * 0.2;
	return presence * haste - turn + step(1.0, presence);
}

// Towards the ear tips a strong ghost runs out into nothing. 1 solid, 0 gone.
float trailing(float run, float grain) {
	float reach = mix(1.6, 0.52, smoothstep(0.25, 1.0, ghost));
	return 1.0 - smoothstep(reach - 0.3, reach + 0.12, run + (grain - 0.5) * 0.3 * smoothstep(0.25, 1.0, ghost));
}
