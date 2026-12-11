// Cielo de las ambientaciones de carrera (spec docs/circuito-luz-ambiente.md, 3.1): el mismo de la maqueta, un solo
// shader para las 5 (solo cambian sus uniformes, que pone RaceAmbience una vez al montar). Es el fondo de la carrera y la
// fuente de sus reflejos y de su luz ambiente.
//   Degradado arriba / horizonte / abajo con una banda de brillo en el horizonte (horizonte × 0,22 · e^(−16·|h|)).
//   Disco y halo del sol o la luna: disco pow(d, 900 / tamaño) × 14, halo pow(d, 14) × 0,55 × glow + pow(d, 3) × 0,12 × glow.
//   Nubes: fbm de 5 octavas sobre d.xz / (h + 0,07), que se desplaza con vectory_time (se congela en pausa). En el pase del
//   cubemap (reflejos y ambiente) van quietas, así el radiance no cambia de un frame a otro.
// La dirección del astro va en un uniforme (la misma de la DirectionalLight3D): con LIGHT0_* Godot rehace el radiance
// cada vez que cambia la luz, y dentro del túnel el sol baja frame a frame.
shader_type sky;
render_mode disable_fog;

global uniform float vectory_time;

uniform vec3 sky_top : source_color = vec3(0.0);
uniform vec3 sky_horizon : source_color = vec3(0.0);
uniform vec3 sky_bottom : source_color = vec3(0.0);
uniform vec3 sun_direction = vec3(0.0, 1.0, 0.0);   // hacia el astro
uniform vec3 sun_color : source_color = vec3(1.0);
uniform float sun_tint = 1.0;                       // 0,6 de noche y 1,2 de día (la maqueta)
uniform float sun_size = 1.0;
uniform float sun_glow = 1.0;
uniform float clouds = 0.0;
uniform vec3 cloud_color : source_color = vec3(1.0);
uniform float cloud_speed = 0.004;

// Hash entero de la celda: el de la maqueta (fract(sin(dot)) · 43758) sale con cortes rectos en Godot, porque el
// compilador reordena dot(i + 1, k) y a estos valores el seno pierde los decimales
float sky_hash(vec2 p) {
	uvec2 q = uvec2(ivec2(p) + ivec2(65536));
	uint h = (q.x * 1597334677u) ^ (q.y * 3812015801u);
	h = h * 747796405u + 2891336453u;
	h ^= h >> 16u;
	h *= 2246822519u;
	h ^= h >> 13u;
	return float(h) * (1.0 / 4294967296.0);
}

float sky_noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(sky_hash(i), sky_hash(i + vec2(1.0, 0.0)), f.x),
		mix(sky_hash(i + vec2(0.0, 1.0)), sky_hash(i + vec2(1.0)), f.x), f.y);
}

float sky_fbm(vec2 p) {
	float a = 0.5;
	float s = 0.0;
	for (int k = 0; k < 5; k++) {
		s += a * sky_noise(p);
		p = p * 2.03 + 17.0;
		a *= 0.5;
	}
	return s;
}

void sky() {
	vec3 d = normalize(EYEDIR);
	float h = d.y;
	vec3 col = h > 0.0
		? mix(sky_horizon, sky_top, pow(smoothstep(0.0, 0.55, h), 0.65))
		: mix(sky_horizon, sky_bottom, smoothstep(0.0, -0.22, h));
	col += sky_horizon * 0.22 * exp(-abs(h) * 16.0);
	float sd = max(dot(d, normalize(sun_direction)), 0.0);
	if (h > 0.0 && clouds > 0.0) {
		float t = AT_CUBEMAP_PASS ? 0.0 : vectory_time;
		vec2 p = d.xz / (h + 0.07) * 0.9 + vec2(t * cloud_speed, 0.0);
		float n = sky_fbm(p * 1.6);
		float c = smoothstep(0.5, 0.85, n) * clouds * smoothstep(0.0, 0.12, h);
		vec3 cc = cloud_color * (0.55 + 0.6 * pow(sd, 5.0) + 0.25 * h);
		col = mix(col, cc, clamp(c, 0.0, 1.0));
	}
	vec3 sc = sun_color * sun_tint;
	col += sc * (pow(sd, 900.0 / max(sun_size, 1e-3)) * 14.0 + pow(sd, 14.0) * 0.55 * sun_glow + pow(sd, 3.0) * 0.12 * sun_glow);
	COLOR = col;
}
