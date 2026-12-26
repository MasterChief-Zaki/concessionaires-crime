// Rain-soaked ground outside: stone paving, asphalt, kerbs and garden earth. Puddles gather
// in the low spots and ring with falling drops; everything wet mirrors the sky and, through
// screen-space reflections, the lamps and lit windows. World-space, so it never tiles visibly.
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#include "res://levels/villa/exterior/shaders/wet_ground.gdshaderinc"
