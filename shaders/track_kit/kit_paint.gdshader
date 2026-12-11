// KitPaint (spec docs/circuito-kit-base.md, 4.1): paneles lacados. Dieléctrico de rugosidad media; el desgaste (R) deja
// ver el metal de debajo y la suciedad (G) oscurece y vuelve mate. Los colores los pone TrackKitBuilder desde Palette.
// Barniz (clearcoat) para los pianos y brillo pintado de las luces de la barrera (circuito-suelo-pianos-barrera, 5.1 y
// decisión de la etapa 3): glow_amount 0 lo apaga. Destello de la barrera (8.1): emisión flash_color × flash_amount ×
// la intensidad, más fuerte abajo y apagada hacia flash_top (la altura por el perfil, UV.x); flash_amount 0 lo apaga.
// Trim sheet (túnel 2.0, spec circuito-tunel-wipeout 5.1): con trim_on, color × trim_color, rugosidad × trim_rough y la
// normal de trim_normal, todo en UV; la máscara A es el tono del panel y R (el bisel) lo aclara × bevel_gain en vez de
// dejar ver metal. Con trim_on apagado (todos los demás materiales) no cambia nada.
shader_type spatial;
render_mode cull_back;

#include "res://shaders/track_kit/kit_common.gdshaderinc"

uniform vec4 paint_color : source_color = vec4(0.4, 0.42, 0.46, 1.0);
uniform vec4 metal_color : source_color = vec4(0.6, 0.62, 0.65, 1.0);
uniform float roughness = 0.45;
uniform float metallic = 0.0;           // de la pintura; el desgaste llega a 1
uniform float wear_roughness = 0.35;    // rugosidad del metal que asoma
uniform float wear_fade_from = 0.015;   // m por píxel: de aquí en adelante el desgaste se apaga
uniform float wear_fade_to = 0.05;
uniform float dirt_darken = 0.55;       // la suciedad entera deja la base en este factor
uniform float dirt_roughness = 0.9;
uniform float clearcoat_amount = 0.0;
uniform float clearcoat_roughness_value = 0.15;
uniform vec3 glow_color = vec3(0.29, 0.49, 1.0);
uniform vec3 orange_color = vec3(1.0, 0.616, 0.196);   // las luces de la fila en los tramos de curva (15.1.4)
uniform float glow_amount = 0.0;
uniform float glow_specular = 0.0;    // parte que no depende del albedo: el reflejo que dan las reales
uniform float glow_facing = 0.0;        // 0 hacia arriba, 1 cara de la barrera
uniform bool glow_height_from_uv = false;   // la barrera: UV.x es la altura por el perfil
uniform vec2 glow_offset = vec2(0.4, 1.34);
uniform float glow_range = 16.0;
uniform vec2 glow_shape = vec2(1.0);          // (a lo largo, aplastado en alto) de la mancha
uniform bool glow_painted_only = false;       // pieza sin luces reales (la barrera): pinta también las cercanas
// La barrera: su cara es vertical y la x' de UV2 no cambia en ella, así que el detalle va sobre (s, altura por el
// perfil) en vez de UV2; si no, el ruido se estira de arriba abajo en franjas
uniform bool detail_on_face = false;
uniform float dirt_breakup = 0.0;       // 0 la suciedad del color de vértice tal cual; 1 rota en manchas
uniform float dirt_breakup_scale = 0.9; // m: tamaño de esas manchas
uniform vec3 flash_color = vec3(1.0, 0.616, 0.196);
uniform float flash_amount = 0.0;
uniform float flash_top = 2.96;         // m por el perfil: aquí el destello de la cara ya es 0
uniform float flash_tint = 1.0;         // cuánto pasa el color del panel a naranja con el destello entero
uniform bool trim_on = false;
uniform sampler2D trim_color : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D trim_normal : hint_normal, filter_linear_mipmap_anisotropic, repeat_disable;
uniform sampler2D trim_rough : hint_default_white, filter_linear_mipmap_anisotropic, repeat_disable;
uniform float trim_normal_strength = 1.0;
uniform float bevel_gain = 1.35;        // el bisel (R) aclara el panel este factor

void fragment() {
	float wear = COLOR.r;
	float dirt = COLOR.g;
	vec2 dc = detail_on_face ? vec2(UV2.x, UV.x) : kit_coord(UV, UV2);
	// El metal que asoma (tornillos, juntas) mide unos centímetros: cuando el píxel es más grande se apaga, que con MSAA
	// salía en chispas blancas y el suelo mojado las reflejaba
	vec2 fw = fwidth(UV2);
	wear *= 1.0 - smoothstep(wear_fade_from, wear_fade_to, max(fw.x, fw.y));
	if (dirt_breakup > 0.0) {
		// Manchas más anchas que altas, cortadas por un ruido sobre (s, altura)
		vec2 bc = dc / max(dirt_breakup_scale, 1e-3) * vec2(0.5, 1.6) + 31.0;
		float bf = 1.0 - smoothstep(0.12, 0.5, max(fwidth(bc).x, fwidth(bc).y));
		float n = mix(0.5, kit_noise(bc), bf);
		dirt *= mix(1.0, smoothstep(0.25, 0.75, n), dirt_breakup);
	}
	vec3 albedo;
	float rough;
	if (trim_on) {
		// El bisel no es desgaste: aclara; el tono (A) varía cada panel
		albedo = paint_color.rgb * texture(trim_color, UV).rgb * COLOR.a * mix(1.0, bevel_gain, COLOR.r);
		rough = roughness * texture(trim_rough, UV).r;
		wear = 0.0;
	} else {
		albedo = mix(paint_color.rgb, metal_color.rgb, wear);
		rough = mix(roughness, wear_roughness, wear);
	}
	albedo *= mix(1.0, dirt_darken, dirt);
	rough = mix(rough, dirt_roughness, dirt);
	float wet = kit_wet(dirt);
	ALBEDO = kit_wet_albedo(albedo, wet);
	float h = glow_height_from_uv ? UV.x : 0.0;
	// Destello: el panel se tiñe de naranja (si no, las luces que ya lo alumbran lo dejan blanco) y además emite
	float flash = 0.0;
	if (flash_amount > 0.0)
		flash = kit_flash(UV2.x, UV2.y) * (1.0 - clamp(h / max(flash_top, 1e-3), 0.0, 1.0));
	ALBEDO = mix(ALBEDO, flash_color * dot(ALBEDO, vec3(0.333)), clamp(flash * flash_tint, 0.0, 1.0));
	METALLIC = mix(metallic, 1.0, wear);
	float fade = kit_detail_fade(fwidth(dc));
	ROUGHNESS = kit_spec_aa(kit_wet_roughness(kit_detail_roughness(rough, dc, fade), wet), dFdx(NORMAL), dFdy(NORMAL));
	if (trim_on) {
		vec3 tn = texture(trim_normal, UV).rgb * 2.0 - 1.0;
		tn.xy *= trim_normal_strength;
		NORMAL_MAP = normalize(tn) * 0.5 + 0.5;
	} else {
		NORMAL_MAP = kit_detail_normal(dc, fade);
	}
	CLEARCOAT = clearcoat_amount;
	CLEARCOAT_ROUGHNESS = clearcoat_roughness_value;
	vec3 emission = vec3(0.0);
	if (glow_amount > 0.0) {
		emission = (ALBEDO + vec3(glow_specular)) * glow_amount
			* kit_barrier_glow_shaped(UV2.x, UV2.y, h, glow_facing, glow_offset, glow_range, glow_shape, glow_painted_only,
				glow_color, orange_color)
			* (1.0 - clamp(flash * flash_tint, 0.0, 1.0));   // en el destello manda el naranja
	}
	emission += flash_color * flash_amount * flash;
	EMISSION = emission;
}
