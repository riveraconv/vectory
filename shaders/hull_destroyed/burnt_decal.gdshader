// Calcas de un casco roto: con los agujeros de la chapa de debajo (burnt_common)
shader_type spatial;
render_mode cull_disabled, depth_draw_never;

#define BURNT_TEARS
#define BURNT_ALPHA
#include "res://shaders/hull_destroyed/burnt_common.gdshaderinc"
