// Parte común de los materiales del kit de circuito (spec docs/circuito-kit-base.md, 4.1). Con luz, al contrario que
// el túnel. Máscaras en el color de vértice (R desgaste, G suciedad, B luz incrustada, A libre), detalle procedural sobre
// UV2 = (s, x'), humedad global y patrones de luz sobre s. Los globales los declara project.godot y los pone
// TrackKitUniforms cada frame.

global uniform float vectory_time;      // s de carrera; se congela en pausa
global uniform float vectory_wetness;   // humedad global (0–1)
global uniform sampler2D vectory_ships; // 8 × 1: por nave (s, lateral, velocidad, 1 jugador / 0 rival / −1 vacío)

uniform float detail_scale = 0.35;      // m: tamaño del grano del detalle procedural
uniform float detail_roughness = 0.12;  // cuánto varía la rugosidad con el detalle
uniform float detail_normal = 0.25;     // fuerza del relieve del detalle
uniform bool detail_on_uv = false;   // piezas puntuales: su UV2 es constante (s y lateral de la colocación), el detalle va en UV

const float WET_ROUGHNESS = 0.15;       // la rugosidad baja hasta esta fracción con la humedad entera
const float WET_DARKEN = 0.6;           // y la base se oscurece hasta este factor

// Ruido de valor estable (sin texturas): hash de la celda y mezcla suave
// Las celdas se repiten cada 289 para que el hash no pierda precisión con s de miles de metros
float kit_hash(vec2 p) {
	p = mod(p, 289.0);
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float kit_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = kit_hash(i);
	float b = kit_hash(i + vec2(1.0, 0.0));
	float c = kit_hash(i + vec2(0.0, 1.0));
	float d = kit_hash(i + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

// Coordenadas del detalle
vec2 kit_coord(vec2 uv, vec2 uv2) {
	return detail_on_uv ? uv : uv2;
}

// Dos octavas, en 0–1
float kit_detail(vec2 uv2) {
	vec2 p = uv2 / max(detail_scale, 1e-3);
	return 0.65 * kit_noise(p) + 0.35 * kit_noise(p * 2.7 + 17.0);
}

// Rugosidad con el detalle (±detail_roughness / 2)
float kit_detail_roughness(float roughness, vec2 uv2) {
	return clamp(roughness + (kit_detail(uv2) - 0.5) * detail_roughness, 0.02, 1.0);
}

// Mapa de normales del detalle, en espacio tangente (para NORMAL_MAP): el gradiente del ruido
vec3 kit_detail_normal(vec2 uv2) {
	float e = detail_scale * 0.25;
	float h = kit_detail(uv2);
	float hx = kit_detail(uv2 + vec2(e, 0.0));
	float hy = kit_detail(uv2 + vec2(0.0, e));
	vec2 g = vec2(h - hx, h - hy) * detail_normal * 4.0;
	return normalize(vec3(g, 1.0)) * 0.5 + 0.5;
}

// Humedad en las zonas G: factor 0–1
float kit_wet(float g) {
	return clamp(vectory_wetness * g, 0.0, 1.0);
}

float kit_wet_roughness(float roughness, float wet) {
	return roughness * mix(1.0, WET_ROUGHNESS, wet);
}

vec3 kit_wet_albedo(vec3 albedo, float wet) {
	return albedo * mix(1.0, WET_DARKEN, wet);
}

// ---------- Patrones de luz sobre s ----------

// Pulso que viaja hacia delante: uno cada "spacing" m, a "speed" m/s, de "width" m; 0–1
float kit_pulse(float s, float speed, float spacing, float width) {
	float d = fract((s - vectory_time * speed) / max(spacing, 1e-3)) * spacing;
	d = min(d, spacing - d);
	return exp(-(d * d) / max(width * width, 1e-6));
}

// Ola alrededor de una s dada (la de una nave), de "width" m, en una vuelta de "lap" m; 0–1
float kit_wave(float s, float center, float width, float lap) {
	float d = abs(s - center);
	d = min(d, lap - d);
	return exp(-(d * d) / max(width * width, 1e-6));
}

// Parpadeo: cada tramo de "cell" m de s cambia a "rate" Hz entre 1 y "low"
float kit_flicker(float s, float cell, float rate, float low) {
	float k = kit_hash(vec2(floor(s / max(cell, 1e-3)), floor(vectory_time * rate)));
	return mix(low, 1.0, step(0.3, k));
}

// Datos de la nave i (0–7) de vectory_ships
vec4 kit_ship(int i) {
	return texelFetch(vectory_ships, ivec2(i, 0), 0);
}
