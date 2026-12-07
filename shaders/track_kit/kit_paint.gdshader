// KitPaint (spec docs/circuito-kit-base.md, 4.1): paneles lacados. Dieléctrico de rugosidad media; el desgaste (R) deja
// ver el metal de debajo y la suciedad (G) oscurece y vuelve mate. Los colores los pone TrackKitBuilder desde Palette.
shader_type spatial;
render_mode cull_back;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

uniform vec4 paint_color : source_color = vec4(0.4, 0.42, 0.46, 1.0);
uniform vec4 metal_color : source_color = vec4(0.6, 0.62, 0.65, 1.0);
uniform float roughness = 0.45;
uniform float wear_roughness = 0.35;    // rugosidad del metal que asoma
uniform float dirt_darken = 0.55;       // la suciedad entera deja la base en este factor
uniform float dirt_roughness = 0.9;

void fragment() {
	float wear = COLOR.r;
	float dirt = COLOR.g;
	vec3 albedo = mix(paint_color.rgb, metal_color.rgb, wear);
	float rough = mix(roughness, wear_roughness, wear);
	albedo *= mix(1.0, dirt_darken, dirt);
	rough = mix(rough, dirt_roughness, dirt);
	float wet = kit_wet(dirt);
	ALBEDO = kit_wet_albedo(albedo, wet);
	METALLIC = wear;
	ROUGHNESS = kit_wet_roughness(kit_detail_roughness(rough, kit_coord(UV, UV2)), wet);
	NORMAL_MAP = kit_detail_normal(kit_coord(UV, UV2));
}
