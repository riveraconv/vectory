// Cristales de un casco roto (burnt_common)
shader_type spatial;
render_mode cull_disabled, depth_draw_never;

#define BURNT_GLASS
#define BURNT_ALPHA
#include "res://shaders/hull_destroyed/burnt_common.gdshaderinc"
