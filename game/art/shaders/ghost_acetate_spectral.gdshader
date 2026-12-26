// The ghost spectacles' tortoiseshell once it can be seen through. It writes depth, so its own far side and
// anything sorted wrongly behind it stay behind it; the gold inside it is solid and shows through.
shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_back, diffuse_burley, specular_schlick_ggx;

#define SPECTRAL
#include "ghost_glasses.gdshaderinc"
#include "ghost_acetate_body.gdshaderinc"
