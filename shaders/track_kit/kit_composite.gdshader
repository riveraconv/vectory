// KitComposite (spec docs/circuito-kit-base.md, 4.1): suelo y placas. Dieléctrico oscuro; la humedad, en las zonas G,
// baja la rugosidad y oscurece (suelo mojado de la spec del suelo). El desgaste (R) lo aclara y lo vuelve mate.
shader_type spatial;
render_mode cull_back;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

uniform vec4 base_color : source_color = vec4(0.06, 0.065, 0.075, 1.0);
uniform vec4 wear_color : source_color = vec4(0.12, 0.125, 0.135, 1.0);
uniform float roughness = 0.7;
uniform float wear_roughness = 0.85;

void fragment() {
	float wear = COLOR.r;
	float wet = kit_wet(COLOR.g);
	ALBEDO = kit_wet_albedo(mix(base_color.rgb, wear_color.rgb, wear), wet);
	ROUGHNESS = kit_wet_roughness(kit_detail_roughness(mix(roughness, wear_roughness, wear), kit_coord(UV, UV2)), wet);
	NORMAL_MAP = kit_detail_normal(kit_coord(UV, UV2));
}
