// KitComposite (spec docs/circuito-kit-base.md, 4.1): suelo y placas. Dieléctrico oscuro; la humedad, en las zonas G,
// baja la rugosidad y oscurece (suelo mojado de la spec del suelo). El desgaste (R) lo aclara y lo vuelve mate.
// Suelos de circuito-suelo-pianos-barrera (3.2 y 3.3), todo procedural sobre UV2: manchas que cambian la base, charcos
// (fbm de 4 octavas que la humedad global enciende: casi espejo, sin grano y algo más oscuros), juntas más oscuras (G) y
// el brillo pintado de las luces de la barrera. Con los parámetros a sus valores por defecto queda como antes.
shader_type spatial;
render_mode cull_back;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

uniform vec4 base_color : source_color = vec4(0.06, 0.065, 0.075, 1.0);
uniform vec4 wear_color : source_color = vec4(0.12, 0.125, 0.135, 1.0);
uniform float roughness = 0.7;
uniform float wear_roughness = 0.85;
uniform float metallic = 0.0;
uniform float specular_value = 0.5;       // reflejo del suelo (F0 = 0,16 · specular²)
uniform float dirt_darken = 1.0;          // fondo de las juntas (G entero)
uniform float stain_offset = 1.0;         // base × (offset + amount · (manchas − 0,5) − puddle_darken · charco)
uniform float stain_amount = 0.0;
uniform float stain_scale = 3.0;          // m
uniform float puddle_amount = 0.0;        // 0 sin charcos; × vectory_wetness
uniform float puddle_scale = 1.9;         // m: celda del fbm
uniform float puddle_threshold = 0.52;
uniform float puddle_sharpness = 7.0;
uniform float puddle_darken = 0.12;
uniform float puddle_roughness = 0.05;
uniform vec3 glow_color = vec3(0.29, 0.49, 1.0);
uniform vec3 orange_color = vec3(1.0, 0.616, 0.196);   // las luces de la fila en los tramos de curva (15.1.4)
uniform float glow_amount = 0.0;
uniform float glow_specular = 0.0;    // parte que no depende del albedo: el reflejo que dan las reales
uniform vec2 glow_offset = vec2(0.4, 1.34);
uniform float glow_range = 16.0;
// Cristal del ventanal de la meta (spec circuito-meta-salida, 3.7): barniz y luz interior tenue; 0, sin ellos
uniform float clearcoat_amount = 0.0;
uniform float clearcoat_roughness_value = 0.05;
uniform vec4 inner_color : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform float inner_energy = 0.0;
// Mojado entero con la humedad global, sin máscara (spec circuito-luz-ambiente, 4.5: el Wipeout HD con lluvia); 0, solo
// donde lo marca la máscara G
uniform float wet_all = 0.0;

float fbm4(vec2 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 4; i++) {
		v += a * kit_noise(p);
		p = p * 2.03 + vec2(17.0, 31.0);
		a *= 0.5;
	}
	return v / 0.9375;
}

void fragment() {
	vec2 c = kit_coord(UV, UV2);
	float fade = kit_detail_fade(fwidth(c));
	float wear = COLOR.r;
	float dirt = COLOR.g;
	float puddle = 0.0;
	if (puddle_amount > 0.0) {
		float n = fbm4(UV2 / max(puddle_scale, 1e-3));
		puddle = clamp((n - puddle_threshold) * puddle_sharpness, 0.0, 1.0) * clamp(puddle_amount * vectory_wetness, 0.0, 1.0);
	}
	float stains = 0.5;
	if (stain_amount > 0.0) {
		// Las manchas también se apagan de lejos, con su propia escala
		vec2 sc = UV2 / max(stain_scale, 1e-3);
		float sf = 1.0 - smoothstep(0.12, 0.5, max(fwidth(sc).x, fwidth(sc).y));
		stains = mix(0.5, kit_noise(sc), sf);
	}
	vec3 albedo = mix(base_color.rgb, wear_color.rgb, wear);
	albedo *= stain_offset + stain_amount * (stains - 0.5) - puddle_darken * puddle;
	albedo *= mix(1.0, dirt_darken, dirt);
	float wet = max(kit_wet(dirt), clamp(wet_all * vectory_wetness, 0.0, 1.0));
	ALBEDO = kit_wet_albedo(albedo, wet);
	METALLIC = metallic;
	SPECULAR = specular_value;
	float rough = kit_wet_roughness(kit_detail_roughness(mix(roughness, wear_roughness, wear), c, fade), wet);
	ROUGHNESS = kit_spec_aa(mix(rough, puddle_roughness, puddle), dFdx(NORMAL), dFdy(NORMAL));
	NORMAL_MAP = mix(kit_detail_normal(c, fade), vec3(0.5, 0.5, 1.0), puddle);
	CLEARCOAT = clearcoat_amount;
	CLEARCOAT_ROUGHNESS = clearcoat_roughness_value;
	vec3 emission = inner_color.rgb * inner_energy;
	if (glow_amount > 0.0)
		emission += (ALBEDO + vec3(glow_specular)) * glow_amount
			* kit_barrier_glow(UV2.x, UV2.y, 0.0, 0.0, glow_offset, glow_range, glow_color, orange_color);
	EMISSION = emission;
}
