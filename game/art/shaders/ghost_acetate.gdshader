// The ghost spectacles' tortoiseshell while it is solid (drawn with the opaque world: shadows, SSAO, fog).
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

#include "ghost_glasses.gdshaderinc"
#include "ghost_acetate_body.gdshaderinc"
