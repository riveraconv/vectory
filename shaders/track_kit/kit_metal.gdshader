// KitMetal (spec docs/circuito-kit-base.md, 4.1): perfiles, tornillos y estructura. Metálico; el desgaste (R) lo vuelve
// más rugoso y la suciedad (G) lo oscurece.
shader_type spatial;
render_mode cull_back;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

uniform vec4 metal_color : source_color = vec4(0.6, 0.62, 0.65, 1.0);
uniform float roughness = 0.3;
uniform float wear_roughness = 0.65;
uniform float dirt_darken = 0.5;

void fragment() {
	float wear = COLOR.r;
	float dirt = COLOR.g;
	float wet = kit_wet(dirt);
	ALBEDO = kit_wet_albedo(metal_color.rgb * mix(1.0, dirt_darken, dirt), wet);
	METALLIC = 1.0;
	ROUGHNESS = kit_wet_roughness(kit_detail_roughness(mix(roughness, wear_roughness, wear), kit_coord(UV, UV2)), wet);
	NORMAL_MAP = kit_detail_normal(kit_coord(UV, UV2));
}
