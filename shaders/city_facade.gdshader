// Fachadas de la megaciudad B · Sólida (spec docs/circuito-luz-ambiente.md, 5.1), el truco de la maqueta: hormigón con
// luz y ventanas por coordenadas de mundo, sin UV ni texturas. Va en las MultiMesh de cuerpos de RaceScenery: cada
// instancia es una caja alineada a los ejes con el tono de su edificio en COLOR.
//   Ventanas en las caras verticales: celda de 3,4 × 3,8 m (a lo ancho de la fachada y desde el suelo de la ciudad),
//   hueco del 18 al 82 % y del 22 al 78 %; el 16 % encendidas, en tres tonos, × windows (CityWindows × 1,5).
//   Cristal oscuro (rugosidad 0,12, metal 0,6) para que de día refleje el cielo; hormigón con rugosidad 0,82.
//   De lejos, cuando una celda baja de un píxel (fwidth), se pasa a la media (42 % de cristal, 5 % de luz): sin chisporroteo.
//   Azoteas (caras horizontales) sin ventanas.
// Los hashes son enteros: el fract(sin(dot)) de la maqueta da cortes en Godot (como en ambience_sky.gdshader).
// Las derivadas se toman fuera de cualquier rama. Recibe sombras y la niebla de Godot; no proyecta (RaceScenery).
shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back;

uniform vec3 glass_color : source_color = vec3(0.102, 0.141, 0.2);   // Palette.CityGlass (lo pone RaceScenery)
uniform float glass_mix = 0.85;
uniform float glass_roughness = 0.12;
uniform float glass_metallic = 0.6;
uniform float concrete_roughness = 0.82;
uniform float concrete_metallic = 0.1;
uniform float concrete = 1.0;                       // CityConcrete de la ambientación (lo pone RaceScenery)
// Resplandor de noche (CityGlow de la ambientación), que imita el halo del bloom de la maqueta solo en la ciudad:
//   halo de cada ventana encendida que se apaga hacia el hormigón de su celda (de lejos, su media) y un fondo suave con
//   el tono medio de las ventanas, por el tono de cada edificio y más flojo en las azoteas.
uniform float glow = 0.0;
uniform vec3 glow_tone = vec3(0.65, 0.76, 0.87);    // tono medio de las ventanas (lo pone RaceScenery)
uniform float halo_gain = 1.5;                      // halo × ventanas × glow
uniform float halo_falloff = 9.0;                   // caída del halo, por unidad de celda fuera del hueco
uniform float mean_halo = 0.043;                    // media del halo en la celda, para lo lejano
uniform float base_gain = 0.0;                      // fondo × glow
uniform float base_roof = 0.3;                      // el fondo en las azoteas, × esto
uniform float concrete_ref = 0.38;                  // tono medio del hormigón: el fondo va por tono / esto
uniform vec2 cell = vec2(3.4, 3.8);                  // m: ancho y alto de la celda de una ventana
uniform vec4 window_box = vec4(0.18, 0.82, 0.22, 0.78);   // hueco en la celda: x de, x a, y de, y a
uniform float lit_share = 0.16;
uniform float block_size = 57.0;                     // m: el reparto de encendidas cambia por bloques
// Tonos de las ventanas: en la maqueta son números lineales del shader, así que van sin source_color
uniform vec3 tone_cold = vec3(0.651, 0.722, 0.847);  // Palette.CityWindowCold
uniform vec3 tone_cyan = vec3(0.42, 0.859, 1.0);     // Palette.CityWindowCyan
uniform vec3 tone_warm = vec3(1.0, 0.784, 0.565);    // Palette.CityWindowWarm
uniform float windows = 1.5;                         // CityWindows de la ambientación × 1,5
uniform vec2 aa_range = vec2(0.3, 0.9);              // fwidth de la celda: de nítido a la media
uniform float mean_glass = 0.42;
uniform float mean_light = 0.05;
uniform float ground_y = -262.0;                     // suelo de la ciudad (m)

varying vec3 v_world;
varying vec3 v_normal;
varying vec3 v_color;

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	// Cajas alineadas a los ejes: la escala no cambia hacia dónde mira la cara
	v_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
	v_color = COLOR.rgb;
}

float city_hash(ivec2 p, uint salt) {
	uvec2 q = uvec2(p + ivec2(65536));
	uint h = (q.x * 1597334677u) ^ (q.y * 3812015801u) ^ (salt * 2654435761u);
	h = h * 747796405u + 2891336453u;
	h ^= h >> 16u;
	h *= 2246822519u;
	h ^= h >> 13u;
	return float(h >> 8u) * (1.0 / 16777216.0);
}

void fragment() {
	vec3 n = normalize(v_normal);
	float facade = step(abs(n.y), 0.5);
	vec2 tg = vec2(-n.z, n.x);
	float tl = length(tg);
	tg = tl > 1e-3 ? tg / tl : vec2(1.0, 0.0);

	vec2 cu = vec2(dot(v_world.xz, tg) / cell.x, (v_world.y - ground_y) / cell.y);
	vec2 ci = floor(cu);
	vec2 cf = fract(cu);
	float fw = max(fwidth(cu.x), fwidth(cu.y));
	float aa = smoothstep(aa_range.x, aa_range.y, fw);

	float in_w = step(window_box.x, cf.x) * step(cf.x, window_box.y) * step(window_box.z, cf.y) * step(cf.y, window_box.w);
	ivec2 cell_id = ivec2(ci);
	float hv = city_hash(cell_id + ivec2(floor(v_world.xz / block_size)), 1u);
	float tone = city_hash(cell_id, 2u);
	float on = step(hv, lit_share);
	float wm = mix(in_w, mean_glass, aa) * facade;
	float wl = mix(in_w * on, mean_light, aa) * facade;
	vec2 half_w = 0.5 * vec2(window_box.y - window_box.x, window_box.w - window_box.z);
	vec2 center = 0.5 * vec2(window_box.x + window_box.y, window_box.z + window_box.w);
	vec2 dq = max(abs(cf - center) - half_w, vec2(0.0));
	float halo = mix(on * (1.0 - in_w) * exp(-length(dq) * halo_falloff), mean_halo, aa) * facade;
	float base = base_gain * mix(base_roof, 1.0, facade) * dot(v_color, vec3(1.0 / 3.0)) / concrete_ref;
	vec3 wc = tone < 0.45 ? tone_cold : (tone < 0.75 ? tone_cyan : tone_warm);

	ALBEDO = mix(v_color * concrete, glass_color, wm * glass_mix);
	ROUGHNESS = mix(concrete_roughness, glass_roughness, wm);
	METALLIC = mix(concrete_metallic, glass_metallic, wm);
	EMISSION = wc * wl * windows + (wc * halo * halo_gain * windows + glow_tone * base) * glow;
}
