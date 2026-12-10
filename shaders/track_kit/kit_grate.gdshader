// Rejilla de las pasarelas (spec docs/circuito-meta-salida.md, 3.7 y 6.6): KitMetal con recorte. UV en metros sobre el
// plano; pletinas de bar_width m cada cell m en las dos direcciones. Por las dos caras. De lejos, cuando una celda cabe
// en pocos píxeles, deja de recortar y queda entera, más oscura, sin centellear.
shader_type spatial;
render_mode cull_disabled;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

uniform vec4 metal_color : source_color = vec4(0.2, 0.22, 0.25, 1.0);
uniform float roughness = 0.45;
uniform float wear_roughness = 0.65;
uniform float dirt_darken = 0.5;
uniform float metallic = 0.85;
uniform float cell = 0.25;
uniform float bar_width = 0.05;

void fragment() {
	vec2 p = UV / max(cell, 1e-3);
	vec2 fw = fwidth(p);
	float w = bar_width / max(cell, 1e-3);
	// Distancia al centro de la pletina más cercana en cada eje, en celdas
	vec2 d = abs(fract(p + 0.5) - 0.5);
	vec2 aa = max(fw, vec2(1e-4));
	vec2 bars = 1.0 - smoothstep(vec2(w * 0.5) - aa * 0.5, vec2(w * 0.5) + aa * 0.5, d);
	float solid = max(bars.x, bars.y);
	// Cobertura media de la rejilla: 1 − (1 − w)²
	float coverage = 1.0 - (1.0 - w) * (1.0 - w);
	float far = smoothstep(0.25, 0.6, max(fw.x, fw.y));
	// De lejos, entera y oscurecida por su cobertura (como si se viera el hueco oscuro de debajo)
	ALPHA = mix(solid, 1.0, far);
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	float wear = COLOR.r;
	float dirt = COLOR.g;
	float wet = kit_wet(dirt);
	ALBEDO = kit_wet_albedo(metal_color.rgb * mix(1.0, dirt_darken, dirt), wet) * mix(1.0, coverage, far);
	METALLIC = metallic;
	ROUGHNESS = kit_spec_aa(kit_wet_roughness(mix(roughness, wear_roughness, wear), wet), dFdx(NORMAL), dFdy(NORMAL));
}
