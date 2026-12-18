// Franja de la señal de cresta (spec docs/circuito-cresta.md, 4; bandMat de la maqueta con uV = 4, E · Reactiva): dos
// filas de chevrons ^ con halo, los dos filos, fondo tenue, seguidilla del centro hacia las barreras con la fase de la
// franja (phase, que acumula CrestBands con CrestBandModel), destello y onda al cruzarla una nave (4.4), fundido de los
// extremos, líneas de barrido y parpadeo.
// Aditivo, sin escribir profundidad, por las dos caras y sin luz; sin la niebla de Godot, como los hologramas del kit: se
// apaga con la de la ambientación (fog_keep). uv del QuadMesh: x de 0 (izquierda, x = −20 m) a 1; y de 0 arriba a 1 abajo, así que la
// altura es (1 − UV.y) · alto. El reloj es vectory_time: en pausa se congela.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

global uniform float vectory_time;
global uniform float vectory_track_lights;   // luces de la pista de la ambientación (spec circuito-luz-ambiente, 4.5)
global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay (aditivo: se apaga con ella)
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

// Fase Φ de la seguidilla de esta franja (4.3), en [0, 1)
instance uniform float phase = 0.0;
// Cruce (4.4): destello f, radio y fuerza de la onda y lateral por donde cruzó la nave
instance uniform float flash = 0.0;
instance uniform float ripple_radius = 0.0;
instance uniform float ripple_fade = 0.0;
instance uniform float ripple_x = 0.0;

uniform vec3 band_color = vec3(1.0, 0.616, 0.196);   // Palette.KitCrestBand (lo pone CrestBands)
uniform vec3 warm_white = vec3(1.0, 0.93, 0.8);      // Palette.KitCrestBandWhite
uniform float band_width = 40.0;
uniform float cell_width = 1.6;
uniform float row_height = 0.72;
uniform float row_gap = 0.12;
uniform float stroke = 0.12;
uniform float pulse_width = 0.09;
uniform float brightness = 1.0;
uniform float layer_gain = 0.55;                     // dos capas aditivas (4.5)
uniform float ripple_width = 2.2;

float seg(vec2 p, vec2 a, vec2 b) {
	vec2 pa = p - a;
	vec2 ba = b - a;
	float h = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0);
	return length(pa - ba * h);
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
	float t = vectory_time;
	float height = 2.0 * row_height + row_gap;
	float x = (UV.x - 0.5) * band_width;
	float y = (1.0 - UV.y) * height;
	float row = y < row_height ? 0.0 : (y > row_height + row_gap ? 1.0 : -1.0);
	float ends = 1.0 - smoothstep(19.4, 19.95, abs(x));
	float I = 0.0;
	float pul = 0.0;
	if (row > -0.5) {
		float yl = row < 0.5 ? y : y - row_height - row_gap;
		float xi = x / cell_width + 0.5;
		float xc = floor(xi) * cell_width;
		vec2 p = vec2((fract(xi) - 0.5) * cell_width, yl - row_height * 0.5);
		vec2 a = vec2(-0.4 * cell_width, -0.3 * row_height);
		vec2 b = vec2(0.0, 0.3 * row_height);
		vec2 c = vec2(0.4 * cell_width, -0.3 * row_height);
		float d = min(seg(p, a, b), seg(p, b, c));
		float h = stroke * 0.5;
		float st = 1.0 - smoothstep(h, h + 0.025, d);
		float ha = 1.0 - smoothstep(h, h + 0.4, d);
		// Del centro hacia las barreras; la fila de arriba, un pelín después
		float ph = abs(xc) / 20.0 * 0.55 + row * 0.1;
		float f = fract(phase - ph) - 0.5;
		pul = exp(-f * f / (pulse_width * pulse_width));
		if (ripple_fade > 0.0) {
			float q = (abs(xc - ripple_x) - ripple_radius) / ripple_width;
			pul = max(pul, exp(-q * q) * ripple_fade);
		}
		I = (0.3 + 2.3 * pul) * st + ha * (0.16 + 0.5 * pul) + flash * (2.6 * st + 0.25 * ha);
		// Las celdas que no caben enteras no se dibujan
		if (abs(xc) + 0.4 * cell_width > 19.9) {
			I = 0.0;
		}
	}
	float y1 = y / 0.02;
	float y2 = (y - height) / 0.02;
	I += (exp(-y1 * y1) + exp(-y2 * y2)) * (0.35 + flash) + 0.025 * (1.0 + 4.0 * flash);
	I *= ends * (0.86 + 0.14 * sin(y * 90.0 - t * 7.0)) * (0.94 + 0.06 * sin(t * 37.0));
	vec3 col = mix(band_color, warm_white, clamp(pul * 0.3 + flash * 0.5, 0.0, 0.6)) * I;
	ALBEDO = col * layer_gain * brightness * vectory_track_lights * fog_keep(length(VERTEX), (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).y);
	ALPHA = 1.0;
}
