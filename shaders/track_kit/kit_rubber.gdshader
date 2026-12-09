// KitRubber (spec docs/circuito-kit-base.md, 4.1): grafito, gomas y juntas sordas. Rugosidad alta; el desgaste (R) lo
// aclara un poco.
shader_type spatial;
render_mode cull_back;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

uniform vec4 rubber_color : source_color = vec4(0.05, 0.05, 0.055, 1.0);
uniform vec4 wear_color : source_color = vec4(0.1, 0.1, 0.105, 1.0);
uniform float roughness = 0.9;

void fragment() {
	float wet = kit_wet(COLOR.g);
	ALBEDO = kit_wet_albedo(mix(rubber_color.rgb, wear_color.rgb, COLOR.r), wet);
	vec2 c = kit_coord(UV, UV2);
	float fade = kit_detail_fade(fwidth(c));
	ROUGHNESS = kit_spec_aa(kit_wet_roughness(kit_detail_roughness(roughness, c, fade), wet), dFdx(NORMAL), dFdy(NORMAL));
	NORMAL_MAP = kit_detail_normal(c, fade);
}
