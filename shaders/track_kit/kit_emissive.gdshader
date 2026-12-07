// KitEmissive (spec docs/circuito-kit-base.md, 4.1): luz incrustada. Donde la máscara B está encendida, el color de
// Palette por la intensidad (> 1 entra en el glow), con un patrón sobre s; el resto, una base oscura con luz.
// pattern: 0 fija, 1 pulso que viaja (kit_pulse), 2 parpadeo (kit_flicker). El reloj es vectory_time: en pausa se congela.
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

void fragment() {
	float light = COLOR.b;
	float k = 1.0;
	if (pattern == 1)
		k = mix(pattern_floor, 1.0, kit_pulse(UV2.x, pulse_speed, pulse_spacing, pulse_width));
	else if (pattern == 2)
		k = kit_flicker(UV2.x, flicker_cell, flicker_rate, pattern_floor);
	ALBEDO = base_color.rgb * (1.0 - light);
	ROUGHNESS = kit_detail_roughness(roughness, kit_coord(UV, UV2));
	EMISSION = light_color * light_energy * light * k;
}
