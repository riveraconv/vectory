// KitEmissive (spec docs/circuito-kit-base.md, 4.1): luz incrustada. Donde la máscara B está encendida, el color de
// Palette por la intensidad (> 1 entra en el glow), con un patrón sobre s; el resto, una base oscura con luz.
// pattern: 0 fija, 1 pulso que viaja (kit_pulse), 2 parpadeo (kit_flicker), 3 ola que sigue a tu nave (7.1 de
// circuito-suelo-pianos-barrera: base light_energy, ola wave_amount), 4 barrido de chevrons (7.2: base light_energy),
// 5 juntas del piano que se encienden al pisarlas (8.3: base light_energy).
// curve_orange: en los tramos de curva de su lado, light_color pasa a orange_color (15.1.4), con su ola; la cresta manda.
// crest: la máscara A pasa al naranja de cresta con latido y sin ola (4.4). barrier_flash: el destello de la barrera
// lleva el color hacia flash_color e intensidad × (1 + flash_boost · I) (8.1). El reloj es vectory_time: en pausa se congela.
shader_type spatial;
render_mode cull_back;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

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

void fragment() {
	float light = COLOR.b;
	vec3 lc = curve_orange ? mix(light_color, orange_color, kit_orange(UV2.x, UV2.y)) : light_color;
	vec3 c;
	if (pattern == 3) {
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
	EMISSION = c * light;
}
