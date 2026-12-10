// Franja de la señal de cresta (spec docs/circuito-cresta.md, 4). PROVISIONAL de la etapa 1 (montaje): solo los dos
// filos, el fondo y una marca por celda, para ver dónde queda; los chevrons y la seguidilla llegan en la etapa 2.
// Aditivo, sin escribir profundidad, por las dos caras y sin luz. uv del QuadMesh: x de 0 (izquierda, x = −20 m) a 1;
// y de 0 arriba a 1 abajo, así que la altura es 1 − UV.y.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled;

uniform vec3 band_color = vec3(1.0, 0.616, 0.196);   // Palette.KitCrestBand (lo pone CrestBands)
uniform float layer_gain = 0.55;                     // dos capas aditivas (4.5)
uniform float band_width = 40.0;
uniform float band_height = 1.56;
uniform float cell_width = 1.6;

void fragment() {
	float x = (UV.x - 0.5) * band_width;
	float y = (1.0 - UV.y) * band_height;
	float edges = exp(-pow(y / 0.02, 2.0)) + exp(-pow((y - band_height) / 0.02, 2.0));
	float xi = x / cell_width + 0.5;
	float tick = (1.0 - smoothstep(0.03, 0.06, abs(fract(xi) - 0.5) * cell_width)) * step(abs(floor(xi) * cell_width) + 0.64, 19.9);
	float fade = 1.0 - smoothstep(19.4, 19.95, abs(x));
	float i = (0.35 * edges + 0.025 + 0.6 * tick) * fade * layer_gain;
	ALBEDO = band_color * i;
	ALPHA = 1.0;
}
