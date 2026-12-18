// Ánimo holográfico de la meta (decisión del usuario sobre la spec circuito-meta-salida, 3.4): un panel bajo el brazo con
// el mensaje que toque. La textura message tiene los mensajes en filas (blancos); row elige la fila y holo_color la tiñe.
// Como los chevrons holográficos (kit_holo_chevron): sin luz, aditivo, sin escribir profundidad, por las dos caras (por
// detrás se lee igual: u se da la vuelta), líneas de barrido, barra que sube, parpadeo, interferencias leves, halo y
// fundido cerca de la cámara. alpha: la del mensaje (FinishCheerModel). El reloj es vectory_time: en pausa se congela.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

global uniform float vectory_time;
global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay (aditivo: se apaga con ella)
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

uniform sampler2D message : source_color, filter_linear, repeat_disable;
uniform float rows = 5.0;
uniform float row = 0.0;
uniform vec3 holo_color = vec3(0.212, 0.906, 1.0);
uniform float alpha = 0.0;
uniform float intensity = 2.2;
uniform float scan = 0.45;
uniform float flicker = 0.18;
uniform float glitch = 0.08;
uniform float background = 0.1;
uniform float near_fade_from = 1.0;
uniform float near_fade_to = 6.0;

float h1(float x) {
	return fract(sin(x * 12.9898 + 0.731) * 43758.5453);
}

float letters(vec2 uv) {
	if (uv.x < 0.0 || uv.x > 1.0)
		return 0.0;
	// v del panel de abajo arriba; las filas de la textura, de arriba abajo
	if (uv.y < 0.0 || uv.y > 1.0)
		return 0.0;
	vec2 p = vec2(uv.x, (row + 1.0 - uv.y) / rows);
	return texture(message, p).r;
}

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
	if (alpha <= 0.0)
		discard;
	float t = vectory_time;
	vec2 uv = vec2(FRONT_FACING ? UV.x : 1.0 - UV.x, UV.y);
	float tq = floor(t * 20.0);
	float band = floor(uv.y * 9.0);
	float gx = h1(band * 7.1 + tq) > 1.0 - glitch * 0.4 ? (h1(band * 1.7 + tq * 0.37) - 0.5) * 0.06 * glitch : 0.0;
	float drop = glitch * step(0.97, h1(tq * 0.71)) * 0.8;
	vec2 q = uv + vec2(gx, 0.0);
	float g = letters(q);
	float r = letters(q + vec2(0.004 * glitch, 0.0));
	float b = letters(q - vec2(0.004 * glitch, 0.0));
	// Halo: el mensaje un poco borroso
	float halo = 0.0;
	for (int i = 0; i < 4; i++) {
		float a = float(i) * 1.5708 + 0.785;
		halo += letters(q + vec2(cos(a) * 0.006, sin(a) * 0.05));
	}
	halo *= 0.12;
	float sl = mix(1.0, 0.4 + 0.6 * step(0.45, fract(uv.y * 13.0 - t * 1.6)), scan);
	float bx = (fract(t * 0.7) - uv.y) / 0.06;
	float bar = scan * 0.9 * exp(-bx * bx);
	float fl = 1.0 - flicker * (0.75 * step(0.9, h1(floor(t * 18.0))) + 0.25 * h1(floor(t * 55.0)));
	vec2 e = abs(UV - 0.5) * 2.0;
	float edge = max(smoothstep(0.96, 0.99, e.x), smoothstep(0.88, 0.96, e.y));
	float bg = background * (0.15 + edge * 1.4) * (0.6 + 0.4 * uv.y);
	vec3 c = holo_color * intensity * ((g + halo) * sl + bar * g + bg);
	c += intensity * 0.6 * glitch * vec3(max(r - g, 0.0), 0.0, max(b - g, 0.0) * 1.4);
	c = mix(c, (holo_color * 0.4 + 0.6) * intensity, 0.25 * g);
	c *= fl * (1.0 - drop) * alpha;
	c *= smoothstep(near_fade_from, near_fade_to, length(VERTEX));
	ALBEDO = c * fog_keep(length(VERTEX), (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).y);
}
