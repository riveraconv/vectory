// Chevron holográfico de curva (spec docs/circuito-suelo-pianos-barrera.md, 15.1.3; holoMat de la maqueta, propuesta B
// con la forma «> grueso»): sin luz, aditivo, sin escribir profundidad y por las dos caras. UV de 0 a 1 en el sentido de
// la marcha y de abajo arriba; UV2 = (s del chevron, id del panel). En metros del panel base: p = (UV − 0,5) · (2; 0,9).
// Barrido como 7.2 (× intensity), líneas de barrido, barra que sube, parpadeo, interferencias leves, marco y fondo
// tenue; se apaga a menos de 5 m de la cámara para no llenar la pantalla al atravesarlo. El reloj es vectory_time: en
// pausa se congela. Sin la niebla de Godot (en aditivo sumaría su color): se apaga con la de la ambientación (fog_keep).
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

global uniform float vectory_time;
global uniform float vectory_track_lights;   // luces de la pista de la ambientación (spec circuito-luz-ambiente, 4.5)
global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay (aditivo: se apaga con ella)
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

uniform vec3 holo_color = vec3(1.0, 0.541, 0.165);   // tal cual, como las luces del kit
uniform float intensity = 1.2;
uniform float sweep_rate = 2.2;     // Hz del barrido
uniform float scan = 0.5;           // líneas de barrido y barra
uniform float flicker = 0.2;
uniform float glitch = 0.08;        // interferencias
uniform float background = 0.14;    // marco y fondo
uniform float near_fade_from = 1.0; // m: por debajo, apagado
uniform float near_fade_to = 5.0;   // m: por encima, entero

float h1(float x) {
	return fract(sin(x * 12.9898 + 0.731) * 43758.5453);
}

float sg(vec2 p, vec2 a, vec2 b) {
	vec2 pa = p - a;
	vec2 ba = b - a;
	float h = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0);
	return length(pa - ba * h);
}

// Distancia a un > con la punta en (xt, 0), brazos de a hacia atrás y ± hh de alto
float chev(vec2 p, float xt, float a, float hh) {
	return min(sg(p, vec2(xt - a, hh), vec2(xt, 0.0)), sg(p, vec2(xt, 0.0), vec2(xt - a, -hh)));
}

// > grueso: punta en 0,45, 0,9 hacia atrás, ± 0,4 de alto, 0,24 de grueso
float shp(vec2 p) {
	return chev(p, 0.45, 0.9, 0.4) - 0.12;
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
	float s = UV2.x;
	float id = UV2.y;
	vec2 p = (UV - 0.5) * vec2(2.0, 0.9);
	float tq = floor(t * 20.0);
	float band = floor(UV.y * 9.0);
	float gx = h1(band * 7.1 + id * 3.3 + tq) > 1.0 - glitch * 0.4 ? (h1(band * 1.7 + tq * 0.37 + id) - 0.5) * 0.5 * glitch : 0.0;
	float drop = glitch * step(0.965, h1(tq * 0.71 + id * 5.0)) * 0.85;
	p.x += gx;
	float aa = 0.022;
	float dG = shp(p);
	float dR = shp(p + vec2(0.04 * glitch, 0.0));
	float dB = shp(p - vec2(0.04 * glitch, 0.0));
	float cG = 1.0 - smoothstep(0.0, aa, dG);
	float cR = 1.0 - smoothstep(0.0, aa, dR);
	float cB = 1.0 - smoothstep(0.0, aa, dB);
	float halo = exp(-max(dG, 0.0) / 0.07) * 0.45;
	float sl = mix(1.0, 0.4 + 0.6 * step(0.45, fract(UV.y * 13.0 - t * 1.6)), scan);
	float bx = (fract(t * 0.7 + id * 0.13) - UV.y) / 0.06;
	float bar = scan * 0.9 * exp(-bx * bx);
	float fl = 1.0 - flicker * (0.75 * step(0.9, h1(floor(t * 18.0) + id * 1.3)) + 0.25 * h1(floor(t * 55.0) + id * 2.9));
	float f = fract(sweep_rate * t - s / 45.0);
	float sx = (f - 0.5) / 0.07;
	float I = (0.7 + 2.2 * exp(-sx * sx)) * intensity;
	vec2 q = abs(UV - 0.5) * 2.0;
	float edge = max(smoothstep(0.94, 0.985, q.x), smoothstep(0.88, 0.96, q.y));
	float bg = background * (0.18 + edge * 1.4) * (0.6 + 0.4 * UV.y);
	vec3 c = holo_color * I * ((cG + halo) * sl + bar * cG + bg);
	c += I * 0.6 * glitch * vec3(max(cR - cG, 0.0), 0.0, max(cB - cG, 0.0) * 1.4);
	c = mix(c, (holo_color * 0.4 + 0.6) * I, clamp((I - 0.7 * intensity) / 6.0, 0.0, 0.5) * cG);
	c *= fl * (1.0 - drop);
	c *= smoothstep(near_fade_from, near_fade_to, length(VERTEX));
	ALBEDO = c * vectory_track_lights * fog_keep(length(VERTEX), (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).y);
}
