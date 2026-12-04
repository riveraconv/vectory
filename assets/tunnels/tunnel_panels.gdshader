// Túnel de paneles (spec docs/circuito-tunel.md, 4.3): el sombreado de la maqueta designs/circuito-tunel.html, modo 2.
// Sin luces: el color lo pone todo el sombreado. Los valores mayores que 1 son a propósito, para el glow.
// UV = (u del perfil, y / 11); UV2 = (s: m desde la entrada del túnel, u). Un material por pieza, con su "kind".
// Los colores llegan de Palette (TunnelBuilder) tal cual, sin pasar de sRGB a lineal.
shader_type spatial;
render_mode unshaded, cull_disabled;

const int KIND_SHELL = 0;    // tubo
const int KIND_STRIP = 1;    // franja del techo
const int KIND_SEAM = 2;     // juntas
const int KIND_EDGE = 3;     // borde de las bocas
const int KIND_OUTER = 4;    // piel exterior
const int KIND_FRAME = 5;    // marco de las bocas

const float BEAT_WIDTH = 0.05;      // anchura de cada golpe del latido, en fase
const float SECOND_BEAT = 0.2;      // fase del segundo golpe…
const float SECOND_BEAT_LEVEL = 0.6;   // …y su fuerza
const float STRIP_BASE = 0.4;       // brillo de la franja (y del tubo) sin latido
const float TUBE_BEAT = 1.6;        // lo que suma el latido al brillo del tubo
const float TUBE_SPREAD = 3.0;      // m²: anchura del brillo del tubo alrededor de la franja
const float SHADE_LOW = 0.55;       // degradado del tubo y el marco: abajo…
const float SHADE_HIGH = 0.45;      // …más esto arriba
const float OUTER_LOW = 0.6;        // degradado de la piel exterior
const float OUTER_HIGH = 0.4;
const float OUTER_LINE = 0.55;      // línea de cada junta de módulo en la piel exterior
const float OUTER_LINE_WIDTH = 0.12;   // m
const float SEAM_LEVEL = 0.75;
// La maqueta pone 1,5 ± 0,2 con ACES; la carrera no tiene tonemap y cada canal se recorta por su cuenta: a 1,5 el
// naranja se queda en amarillo. A 1 ± 0,13 el rojo casi no se recorta, sigue naranja y pasa del umbral del glow.
const float EDGE_LEVEL = 1.0;
const float EDGE_WOBBLE = 0.13;
const float EDGE_WOBBLE_SPEED = 3.0;   // rad/s
// Relieve (no está en la maqueta): sin luces, las caras que la cámara ve de lado se oscurecen hasta este factor, para que
// se lean los resaltes de las juntas y el reborde de la franja. No toca la piel exterior ni el borde de las bocas.
const float RELIEF_LOW = 0.5;

uniform float time = 0.0;           // s: avanza con la carrera y se congela en pausa
uniform int kind = 0;
uniform float perimeter = 42.239;   // m del perfil
uniform float module_len = 8.0;     // Lm de este túnel
uniform float beat_speed = 250.0;   // m/s
uniform float beat_frequency = 1.1;
uniform float tube_glow = 0.13;
uniform float strip_max = 2.0;
uniform vec3 cyan_color;
uniform vec3 blue_color;
uniform vec3 white_color;
uniform vec3 edge_color;
uniform vec3 shell_color;
uniform vec3 frame_color;
uniform vec3 outer_color;

float e(float x) {
	return exp(-x * x);
}

// beatC de la maqueta: el latido avanza por el túnel a beat_speed m/s
float beat(float s) {
	float f = fract((time - s / beat_speed) * beat_frequency);
	return e(f / BEAT_WIDTH) + SECOND_BEAT_LEVEL * e((f - SECOND_BEAT) / BEAT_WIDTH) + e((f - 1.0) / BEAT_WIDTH);
}

void fragment() {
	float s = UV2.x;
	float u = UV2.y;
	float h = clamp(UV.y, 0.0, 1.0);
	vec3 c;
	if (kind == KIND_SHELL || kind == KIND_FRAME) {
		float du = abs(u - 0.5) * perimeter;
		float g = (STRIP_BASE + TUBE_BEAT * beat(s)) * exp(-du * du / TUBE_SPREAD) * tube_glow;
		vec3 base = kind == KIND_SHELL ? shell_color : frame_color;
		c = base * (SHADE_LOW + SHADE_HIGH * h) + cyan_color * g;
	} else if (kind == KIND_STRIP) {
		float b = beat(s);
		c = mix(cyan_color, white_color, clamp(b, 0.0, 1.0)) * (STRIP_BASE + (strip_max - STRIP_BASE) * b);
	} else if (kind == KIND_SEAM) {
		c = blue_color * SEAM_LEVEL;
	} else if (kind == KIND_OUTER) {
		float d = abs(mod(s + module_len * 0.5, module_len) - module_len * 0.5);
		c = outer_color * (OUTER_LOW + OUTER_HIGH * h) + blue_color * OUTER_LINE * e(d / OUTER_LINE_WIDTH);
	} else {
		c = edge_color * (EDGE_LEVEL + EDGE_WOBBLE * sin(EDGE_WOBBLE_SPEED * time));
	}
	if (kind != KIND_EDGE && kind != KIND_OUTER) {
		float facing = abs(dot(normalize(NORMAL), normalize(VIEW)));
		c *= mix(RELIEF_LOW, 1.0, facing);
	}
	ALBEDO = c;
}
