// KitEmissive (spec docs/circuito-kit-base.md, 4.1): luz incrustada. Donde la máscara B está encendida, el color de
// Palette por la intensidad (> 1 entra en el glow), con un patrón sobre s; el resto, una base oscura con luz.
// pattern: 0 fija, 1 pulso que viaja (kit_pulse), 2 parpadeo (kit_flicker), 3 ola que sigue a tu nave (7.1 de
// circuito-suelo-pianos-barrera: base light_energy, ola wave_amount), 4 barrido de chevrons (7.2: base light_energy),
// 5 juntas del piano que se encienden al pisarlas (8.3: base light_energy).
// Spec circuito-meta-salida (2.2 y 2.3): 6, franjas de la meta y los pórticos: brillo UV.x de cada franja (light_energy
// lo multiplica) y ola UV.y que sigue a tu nave; 7, lámparas del semáforo: la máscara A es la columna / 4 y se encienden
// las lamps_on primeras (lamp_on veces light_energy; apagadas, light_energy). alpha_orange: la máscara A pasa de
// light_color a orange_color (torre: cian / naranja).
// curve_orange: en los tramos de curva de su lado, light_color pasa a orange_color (15.1.4), con su ola; la cresta manda.
// crest: la máscara A pasa al naranja de cresta con latido y sin ola (4.4). barrier_flash: el destello de la barrera
// lleva el color hacia flash_color e intensidad × (1 + flash_boost · I) (8.1). El reloj es vectory_time: en pausa se congela.
// Túnel 2.0 (spec circuito-tunel-wipeout, 5.2; las mismas cuentas que TunnelLightPatterns): 8 cometas que corren hacia
// delante, 9 latido (el de TunnelBeat: beat_speed y beat_frequency los pone TrackKitBuilder desde Track), 10 respiración y
// 11 seguidilla hacia la boca. I = anim_base + anim_amp · p (light_energy no cuenta) y el color hacia blanco en el pico.
// Postes de luz (spec circuito-postes, 5.1): 12, la lente: I = anim_base + anim_amp · vectory_posts.x (PostLight de la
// ambientación), con anim_min como mínimo (el halo no se apaga de día).
// Ambientación (spec circuito-luz-ambiente, 4.5): la emisión × vectory_track_lights, salvo con track_lights_exempt (el
// semáforo y el túnel, decisión del usuario).
shader_type spatial;
render_mode cull_back;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

global uniform vec2 vectory_posts;   // postes de luz de la ambientación: x luz, y haz; a 0 fuera de carrera

uniform vec4 base_color : source_color = vec4(0.05, 0.055, 0.06, 1.0);
uniform vec3 light_color = vec3(0.21, 0.906, 1.0);   // tal cual, sin pasar a lineal: como las líneas y el túnel
uniform float light_energy = 2.0;
uniform float roughness = 0.35;
uniform int pattern = 0;
uniform float pattern_floor = 0.35;     // brillo entre pulsos o en el parpadeo bajo
uniform float pulse_speed = 60.0;       // m/s
uniform float pulse_spacing = 40.0;     // m
uniform float pulse_width = 3.0;        // m
uniform float flicker_cell = 4.0;       // m
uniform float flicker_rate = 6.0;       // Hz
uniform float wave_amount = 0.0;        // ola de tu nave (pattern 3)
uniform bool curve_orange = false;
uniform vec3 orange_color = vec3(1.0, 0.616, 0.196);
uniform bool crest = false;
uniform vec3 crest_color = vec3(1.0, 0.616, 0.196);
uniform bool barrier_flash = false;
uniform vec3 flash_color = vec3(1.0, 0.616, 0.196);
uniform float flash_boost = 2.0;    // intensidad × (1 + esto · I) en el destello
uniform float kerb_gain = 2.6;      // juntas del piano (pattern 5): cuánto suben al pisarlas
uniform float kerb_width = 7.0;     // m de s alrededor de la nave
uniform bool alpha_orange = false;
// Destello de la pieza (spec circuito-meta-salida, 3.4 y 6.3): piece_flash (f, 0–1) lo pone cada pieza puntual en su
// instancia; la luz × (1 + flash_gain · f) y hacia flash_white_color al flash_white · f. Con flash_gain 0, nada
instance uniform float piece_flash = 0.0;
// Tinte del destello por instancia (la meta: el color del ánimo o tu naranja); con a = 0, flash_white_color
instance uniform vec4 piece_flash_tint = vec4(0.0);
uniform float flash_gain = 0.0;
uniform float flash_white = 0.0;
uniform vec3 flash_white_color = vec3(1.0, 0.94, 0.86);
uniform float lamps_on = 0.0;       // pattern 7: columnas encendidas (0–5)
uniform float lamp_on = 90.0;       // pattern 7: encendida = light_energy × esto (0,05 → 4,5)
// Patrones 8–11 (túnel 2.0): intensidad y forma de cada uno
uniform float anim_base = 1.6;
uniform float anim_amp = 0.4;
uniform float comet_speed = 190.0;      // m/s
uniform float comet_spacing = 150.0;    // m
uniform float comet_width = 0.03;       // de la fase
uniform float beat_speed = 250.0;       // m/s (TunnelBeat.DefaultSpeed)
uniform float beat_frequency = 1.1;     // latidos por segundo (TunnelBeat.DefaultFrequency)
uniform float breath_rate = 2.5;        // rad/s
uniform float breath_scale = 0.15;      // rad/m
uniform float chase_rate = 1.4;         // ciclos por segundo
uniform float chase_length = 90.0;      // m de s por ciclo
uniform float chase_width = 0.07;
uniform float anim_min = 0.0;           // patrón 12: la intensidad no baja de aquí
uniform bool track_lights_exempt = false;

float tunnel_e(float x) {
	return exp(-x * x);
}

// p (0–1, el latido algo más) del patrón 8–11 en s
float tunnel_shape(float s) {
	float t = vectory_time;
	if (pattern == 8)
		return tunnel_e((fract((s - comet_speed * t) / max(comet_spacing, 1e-3)) - 0.5) / max(comet_width, 1e-4));
	if (pattern == 9) {
		float f = fract((t - s / max(beat_speed, 1e-3)) * beat_frequency);
		return tunnel_e(f / 0.05) + 0.6 * tunnel_e((f - 0.2) / 0.05) + tunnel_e((f - 1.0) / 0.05);
	}
	if (pattern == 10)
		return 0.5 + 0.5 * sin(breath_rate * t + breath_scale * s);
	return tunnel_e((fract(chase_rate * t - s / max(chase_length, 1e-3)) - 0.5) / max(chase_width, 1e-4));
}

void fragment() {
	float light = COLOR.b;
	vec3 lc = curve_orange ? mix(light_color, orange_color, kit_orange(UV2.x, UV2.y)) : light_color;
	if (alpha_orange)
		lc = mix(light_color, orange_color, COLOR.a);
	vec3 c;
	if (pattern == 12) {
		// Antes que la rama del túnel, que se queda con los de 8 en adelante
		c = lc * max(anim_min, anim_base + anim_amp * vectory_posts.x);
	} else if (pattern >= 8) {
		float p = tunnel_shape(UV2.x);
		float i = anim_base + anim_amp * p;
		c = mix(lc * i, lc * 0.4 + vec3(0.6), clamp(anim_amp * p / 6.0, 0.0, 0.4));
	} else if (pattern == 6) {
		float base_i = UV.x * light_energy;
		float i = base_i + kit_meta_wave(UV2.x, UV.y) * light_energy;
		c = kit_glow_color(lc, i, base_i);
	} else if (pattern == 7) {
		float column = floor(COLOR.a * 4.0 + 0.5);
		c = lc * light_energy * (column < lamps_on - 0.5 ? lamp_on : 1.0);
	} else if (pattern == 3) {
		float i = kit_ship_wave(UV2.x, light_energy, wave_amount);
		c = kit_glow_color(lc, i, light_energy);
	} else if (pattern == 4) {
		float i = kit_sweep(UV2.x, light_energy);
		c = kit_glow_color(lc, i, light_energy);
	} else if (pattern == 5) {
		float i = kit_kerb_joint(UV2.x, UV2.y, light_energy, kerb_gain, kerb_width);
		c = kit_glow_color(lc, i, light_energy);
	} else {
		float k = 1.0;
		if (pattern == 1)
			k = mix(pattern_floor, 1.0, kit_pulse(UV2.x, pulse_speed, pulse_spacing, pulse_width));
		else if (pattern == 2)
			k = kit_flicker(UV2.x, flicker_cell, flicker_rate, pattern_floor);
		c = lc * light_energy * k;
	}
	if (crest)
		c = mix(c, crest_color * kit_crest_beat(), COLOR.a);
	if (barrier_flash) {
		float f = kit_flash(UV2.x, UV2.y);
		if (f > 0.0) {
			float level = max(max(c.r, c.g), max(c.b, light_energy));
			c = mix(c, flash_color * level, f) * (1.0 + flash_boost * f);
		}
	}
	ALBEDO = base_color.rgb * (1.0 - light);
	vec2 dc = kit_coord(UV, UV2);
	ROUGHNESS = kit_spec_aa(kit_detail_roughness(roughness, dc, kit_detail_fade(fwidth(dc))), dFdx(NORMAL), dFdy(NORMAL));
	if (flash_gain > 0.0 && piece_flash > 0.0) {
		c *= 1.0 + flash_gain * piece_flash;
		vec3 tint = piece_flash_tint.a > 0.0 ? piece_flash_tint.rgb : flash_white_color;
		c = mix(c, tint * max(c.r, max(c.g, c.b)), flash_white * piece_flash);
	}
	EMISSION = c * light * (track_lights_exempt ? 1.0 : vectory_track_lights);
}
