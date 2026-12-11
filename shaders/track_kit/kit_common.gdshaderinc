// Parte común de los materiales del kit de circuito (spec docs/circuito-kit-base.md, 4.1). Con luz, al contrario que
// el túnel. Máscaras en el color de vértice (R desgaste, G suciedad, B luz incrustada, A libre), detalle procedural sobre
// UV2 = (s, x'), humedad global y patrones de luz sobre s. Los globales los declara project.godot y los pone
// TrackKitUniforms cada frame.

global uniform float vectory_time;      // s de carrera; se congela en pausa
global uniform float vectory_wetness;   // humedad global (0–1)
global uniform sampler2D vectory_ships; // 8 × 2: fila 0 por nave (s, lateral, velocidad, 1 jugador / 0 rival / −1 vacío); fila 1, R su contacto con el piano
global uniform vec4 vectory_player;          // tu nave: s, largo de la vuelta, medio ancho de la pista, 1 si hay nave
global uniform vec4 vectory_barrier_lights;  // fila de luces de la barrera: separación, s de la primera, cuántas, energía
global uniform vec4 vectory_blink;           // parpadeo de esas luces: periodo, parte encendida, fundido (s), brillo apagada
global uniform vec4 vectory_motion;          // x difuminado por velocidad 0–1 (las reales bajan a w · (1 − x)), y estiramiento
global uniform vec4 vectory_barrier_flash_left;   // destello de la barrera izquierda: s del impacto, radio, intensidad máxima
global uniform vec4 vectory_barrier_flash_right;  // ídem derecha
global uniform sampler2D vectory_orange_spans;    // tramos naranjas de curva (15.1.4): por texel inicio, largo, lado (+1 derecha, −1 izquierda), fundido
global uniform sampler2D vectory_orange_lights;   // factor naranja de cada luz de la fila de la barrera: R derecha, G izquierda
global uniform float vectory_track_lights;        // luces de la pista de la ambientación (spec circuito-luz-ambiente, 4.5); 1 fuera de carrera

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

// Cuánto detalle cabe en el píxel: 1 de cerca, 0 cuando un píxel cubre media celda o más. Sin él, el ruido fino
// chisporrotea a partir de 10–20 m (la pista se ve muy rasante). fw: fwidth de las coordenadas del detalle, que hay que
// sacar en fragment()
float kit_detail_fade(vec2 fw) {
	float cells = max(fw.x, fw.y) / max(detail_scale, 1e-3);
	return 1.0 - smoothstep(0.12, 0.5, cells);
}

// Rugosidad con el detalle (±detail_roughness / 2), apagado con la distancia por fade
float kit_detail_roughness(float roughness, vec2 uv2, float fade) {
	return clamp(roughness + (kit_detail(uv2) - 0.5) * detail_roughness * fade, 0.02, 1.0);
}

// Antialiasing del brillo (Kaplanyan y Hoffmann, el mismo cálculo que el limitador de rugosidad de Godot, que está
// apagado en project.godot por el carbono de la cabina): sube la rugosidad donde la normal cambia mucho de un píxel al
// siguiente, en los biseles y las aristas de lejos. dx, dy: dFdx y dFdy de NORMAL, sacados en fragment()
const float SPEC_AA_VARIANCE = 0.25;
const float SPEC_AA_LIMIT = 0.18;
float kit_spec_aa(float roughness, vec3 dx, vec3 dy) {
	float variance = SPEC_AA_VARIANCE * (dot(dx, dx) + dot(dy, dy));
	float a = roughness * roughness;
	return sqrt(sqrt(a * a + min(2.0 * variance, SPEC_AA_LIMIT)));
}

// Mapa de normales del detalle, en espacio tangente (para NORMAL_MAP): el gradiente del ruido
vec3 kit_detail_normal(vec2 uv2, float fade) {
	if (fade <= 0.0)
		return vec3(0.5, 0.5, 1.0);
	float e = detail_scale * 0.25;
	float h = kit_detail(uv2);
	float hx = kit_detail(uv2 + vec2(e, 0.0));
	float hy = kit_detail(uv2 + vec2(0.0, e));
	vec2 g = vec2(h - hx, h - hy) * detail_normal * 4.0 * fade;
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

// Su contacto con el piano (0–1)
float kit_ship_kerb(int i) {
	return texelFetch(vectory_ships, ivec2(i, 1), 0).r;
}

// ---------- Luces animadas (spec docs/circuito-suelo-pianos-barrera.md, 7 y 4.4; las mismas cuentas que KitLightPatterns) ----------

// s − s0 envuelta a ± media vuelta
float kit_wrap(float ds, float lap) {
	return lap > 0.0 ? ds - floor(ds / lap + 0.5) * lap : ds;
}

// 7.1: base + ola con el pico 10 m por delante de tu nave
float kit_ship_wave(float s, float base_i, float wave) {
	if (vectory_player.w <= 0.0)
		return base_i;
	float x = (kit_wrap(s - vectory_player.x, vectory_player.y) - 10.0) / 26.0;
	return base_i + wave * exp(-x * x);
}

// Ola de las franjas de la meta (spec circuito-meta-salida, 2.3): ola · exp(−((s − s_nave − 4) / 7)²), con la s de la
// pieza (UV2.x) y la de tu nave
float kit_meta_wave(float s, float wave) {
	if (vectory_player.w <= 0.0 || wave <= 0.0)
		return 0.0;
	float x = (kit_wrap(s - vectory_player.x, vectory_player.y) - 4.0) / 7.0;
	return wave * exp(-x * x);
}

// 7.1: el color C · I, hacia blanco cuanto más pasa de su base
vec3 kit_glow_color(vec3 c, float i, float base_i) {
	return mix(c * i, c * 0.4 + vec3(0.6), clamp((i - base_i) / 6.0, 0.0, 0.5));
}

// 7.2: barrido de los chevrons en el sentido de la marcha
float kit_sweep(float s, float base_i) {
	float f = fract(2.2 * vectory_time - s / 45.0);
	float x = (f - 0.5) / 0.07;
	return base_i + 2.2 * exp(-x * x);
}

// 4.4: latido del tramo de cresta, de ×0,9 a ×1,5 a 0,8 Hz
float kit_crest_beat() {
	return 2.2 * (1.2 + 0.3 * sin(6.2831853 * 0.8 * vectory_time));
}

// Parpadeo de la luz n.º j de un lado (KitLightPatterns.Blink)
float kit_blink(float j, bool left) {
	float period = max(vectory_blink.x, 0.05);
	float f = clamp(vectory_blink.z / period, 1e-4, 0.5);
	float duty = clamp(vectory_blink.y, f, 1.0 - f);
	float phase = fract(j * 0.618034 + (left ? 0.5 : 0.0));
	float u = fract(vectory_time / period + phase);
	float on = smoothstep(0.0, f, u) * (1.0 - smoothstep(duty, duty + f, u));
	return mix(vectory_blink.w, 1.0, on);
}

// Naranja de los tramos de curva en (s, lateral) (15.1.4, CurveOrangeSpans.Factor): de 0 a 1 con el fundido de la
// entrada y la salida, solo en el lado del tramo
float kit_orange(float s, float lateral) {
	float side = lateral >= 0.0 ? 1.0 : -1.0;
	float lap = vectory_player.y;
	int n = textureSize(vectory_orange_spans, 0).x;
	float o = 0.0;
	for (int i = 0; i < n; i++) {
		vec4 span = texelFetch(vectory_orange_spans, ivec2(i, 0), 0);
		if (span.y <= 0.0 || span.z != side)
			continue;
		float q = s - span.x;
		if (lap > 0.0)
			q = mod(q, lap);
		if (q < 0.0 || q > span.y)
			continue;
		float fade = max(span.w, 0.01);
		o = max(o, smoothstep(0.0, fade, q) * (1.0 - smoothstep(span.y - fade, span.y, q)));
	}
	return o;
}

// El factor naranja de la luz n.º j de la fila, de su lado
float kit_light_orange(float j, bool left) {
	vec2 o = texelFetch(vectory_orange_lights, ivec2(int(j), 0), 0).rg;
	return left ? o.g : o.r;
}

// Brillo pintado de la fila de luces de la barrera (decisión del usuario, etapa 3: encendidas en toda la vuelta, cada una
// con su parpadeo) sobre una superficie en (s, lateral, altura). Las tres más cercanas de su lado, como una OmniLight3D
// (atenuación de Godot con decay 1), menos lo que ya dan las reales junto a tu nave (BarrierLightLayout: 1 − w) y con
// su mismo empuje. facing: 0 superficie hacia arriba (suelo, piano), 1 cara de la barrera (sin término de ángulo).
// offset: (m por fuera del borde, altura) de la luz; range: su alcance. Devuelve la energía que llega (× color × albedo).
// shape: (estiramiento a lo largo, aplastado en alto) de la mancha; painted_only: sin luces reales en esta pieza (la
// barrera), así pinta también las de junto a tu nave. Cada luz suma con su color: mix(color, orange, su factor naranja)
// (15.1.4). Devuelve energía × color
vec3 kit_barrier_glow_shaped(float s, float lateral, float height, float facing, vec2 offset, float range, vec2 shape,
		bool painted_only, vec3 color, vec3 orange) {
	float sp = vectory_barrier_lights.x;
	float count = vectory_barrier_lights.z;
	if (sp <= 0.0 || count < 1.0)
		return vec3(0.0);
	float lap = vectory_player.y;
	float side = lateral >= 0.0 ? 1.0 : -1.0;
	float first = vectory_barrier_lights.y;
	float dl = lateral - side * (vectory_player.z + offset.x);
	float dh = (height - offset.y) * shape.y;
	float j0 = floor((s - first) / sp + 0.5);
	// Difuminado con la velocidad: estela hacia atrás de cada luz (contra la marcha, hacia tu nave), nítida por delante;
	// baja algo su pico para no ganar luz
	float blur = vectory_motion.x;
	float stretch = max(vectory_motion.y, 1.0);
	vec3 total = vec3(0.0);
	// Las luces que llegan: hasta range · stretch m a lo largo (sin estirar, la del tramo y sus dos vecinas)
	int reach = clamp(int(ceil(range * stretch * shape.x / sp - 0.5)), 1, 4);
	for (int k = -reach; k <= reach; k++) {
		float j = mod(j0 + float(k), count);
		float ls = first + j * sp;
		float ds = kit_wrap(s - ls, lap) / shape.x;
		if (ds < 0.0)
			ds /= stretch;
		float d = sqrt(ds * ds + dl * dl + dh * dh);
		float nd = d / range;
		nd = max(1.0 - nd * nd * nd * nd, 0.0);
		float att = nd * nd / max(d, 0.05);
		// En la cara de la barrera la luz real va casi rasante: se ve por su reflejo, no por el difuso
		float ndl = mix(clamp(-dh / max(d, 1e-3), 0.0, 1.0), 1.0, facing);
		float share = 1.0;
		float boost = 1.0;
		if (vectory_player.w > 0.0) {
			float dp = kit_wrap(ls - vectory_player.x, lap);
			float dd = abs(dp) / (2.0 * sp);
			share = painted_only ? 1.0 : 1.0 - max(0.0, 1.0 - dd * dd) * (1.0 - blur);
			float x = (dp - 10.0) / 26.0;
			boost = 1.0 + 0.6 * exp(-x * x);
		}
		total += att * ndl * share * boost * kit_blink(j, side < 0.0) * mix(color, orange, kit_light_orange(j, side < 0.0));
	}
	return total * vectory_barrier_lights.w * inversesqrt(0.5 + 0.5 * stretch);
}

// Destello naranja de la barrera (circuito-suelo-pianos-barrera 8.1, BarrierFlash.IntensityAt): el del lado de lateral
// en s, de su intensidad en el impacto a 0 en el radio
float kit_flash(float s, float lateral) {
	vec4 f = lateral >= 0.0 ? vectory_barrier_flash_right : vectory_barrier_flash_left;
	if (f.z <= 0.0 || f.y <= 0.0)
		return 0.0;
	float d = abs(kit_wrap(s - f.x, vectory_player.y));
	return f.z * clamp(1.0 - d / f.y, 0.0, 1.0);
}

// Junta de luz del piano (8.3): base + gain · hit · exp(−(ds / width)²) · (0,7 + 0,3 · sen(60 t)) por cada nave que pisa
// el piano de ese lado (spec: gain 2,6, width 7 m)
float kit_kerb_joint(float s, float lateral, float base_i, float gain, float width) {
	float lap = vectory_player.y;
	float sum = 0.0;
	for (int i = 0; i < 8; i++) {
		float hit = kit_ship_kerb(i);
		if (hit <= 1e-3)
			continue;
		vec4 ship = kit_ship(i);
		if (ship.w < 0.0 || (ship.y >= 0.0) != (lateral >= 0.0))
			continue;
		float ds = kit_wrap(s - ship.x, lap) / max(width, 0.1);
		sum += hit * exp(-ds * ds);
	}
	return base_i + gain * sum * (0.7 + 0.3 * sin(60.0 * vectory_time));
}

vec3 kit_barrier_glow(float s, float lateral, float height, float facing, vec2 offset, float range, vec3 color, vec3 orange) {
	return kit_barrier_glow_shaped(s, lateral, height, facing, offset, range, vec2(1.0), false, color, orange);
}
