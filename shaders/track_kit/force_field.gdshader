// Campo de fuerza de la parrilla (spec docs/circuito-meta-salida.md, 5.2): aditivo, sin escribir profundidad, por las
// dos caras, con uv de 0 a 1 en la cara (u a lo ancho, v de abajo arriba). Canto, celdas de 22 × 10 con las filas
// desplazadas, barrido que sube, onda y parpadeo. Brillo 1 en los rivales y player_brightness en tu puesto (COLOR.r).
// El reloj es vectory_time: en pausa se congela.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

global uniform float vectory_time;
global uniform float vectory_track_lights;   // luces de la pista de la ambientación (spec circuito-luz-ambiente, 4.5)
global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay (aditivo: se apaga con ella)
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

uniform vec3 field_color = vec3(0.141, 0.357, 1.0);   // Palette.GridField, tal cual como las líneas
uniform vec3 edge_white = vec3(0.8, 0.9, 1.0);
uniform float color_gain = 1.5;
uniform float player_brightness = 1.35;
// GO (5.3): solo se ve donde v < cut, con una línea brillante en el corte que tira a blanco (go_line 1 mientras se
// deshace) y el brillo × boost los primeros instantes; lo pone GridForceFields con GridFieldGo
uniform float cut = 1.0;
uniform float go_line = 0.0;
uniform float boost = 1.0;

// Lo que queda tras la niebla de profundidad de la carrera (la de Godot: smoothstep de la distancia): en aditivo, la
// niebla de Godot sumaría su color, así que estos shaders van sin ella y se apagan solos. Sin niebla, 1
// y: la del mundo. Con la de altura (spec docs/circuito-atmosfera.md, 6.2) queda 1 − la mayor de las dos, como en la
// niebla de Godot: max(profundidad, 1 − exp(min(0, (y − altura) · densidad))). Con densidad 0, solo la de profundidad
float fog_keep(float d, float y) {
	float depth = vectory_fog.z > 0.0 ? smoothstep(vectory_fog.x, vectory_fog.y, d) : 0.0;
	float height = 1.0 - exp(min(0.0, (y - vectory_fog_height) * vectory_fog_height_density));
	return 1.0 - max(depth, height);
}

void fragment() {
	float t = vectory_time;
	float u = UV.x;
	float v = UV.y;
	float ex = 1.0 - abs(2.0 * u - 1.0);
	float ey = 1.0 - abs(2.0 * v - 1.0);
	float edge = 1.0 - smoothstep(0.0, 0.035, min(ex, 2.27 * ey));
	float row = floor(v * 10.0);
	vec2 q = vec2(u * 22.0 + mod(row, 2.0) * 0.5, v * 10.0);
	vec2 f = abs(fract(q) - 0.5);
	float cells = smoothstep(0.43, 0.5, max(f.x, f.y));
	float sv = (v - fract(0.4 * t)) / 0.025;
	float sweep = exp(-sv * sv);
	float wave = 0.5 + 0.5 * sin(38.0 * u - 5.0 * t + 2.0 * sin(11.0 * v + 1.3 * t));
	float flicker = 0.92 + 0.08 * sin(41.0 * t + 7.0 * v);
	float brightness = mix(1.0, player_brightness, COLOR.r);
	float opacity = (0.06 + 0.12 * cells + 0.05 * wave + 0.25 * sweep + 0.9 * edge) * brightness * flicker;
	vec3 c = mix(field_color * color_gain, edge_white, 0.2 * edge);
	if (v >= cut)
		discard;
	float lv = (v - cut) / 0.02;
	float line = go_line * 2.5 * exp(-lv * lv);
	c = mix(c, edge_white, 0.6 * min(1.0, line));
	ALBEDO = c * (opacity * boost + line) * vectory_track_lights * fog_keep(length(VERTEX), (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).y);
	ALPHA = 1.0;
}
