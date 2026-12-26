// Rain-soaked ground as in wet_ground.gdshader, for where one walks outside: the lamps of the whole street
// lie in it as streaks, as they do in the river.
shader_type spatial;
render_mode cull_back, ambient_light_disabled;

#define WET_LAMPS
#include "res://levels/villa/exterior/shaders/wet_ground.gdshaderinc"
