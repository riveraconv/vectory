// Haces de anclaje (spec docs/circuito-luz-ambiente.md, 5.2), los de la maqueta: líneas que cuelgan del canto de la
// losa, del fondo al cian según el peso de cada vértice en UV.x ((1 − a)^1,8, AnchorField): mix(base, glow, peso · peak).
// Una sola malla de líneas por circuito (RaceScenery). En suma y sin escribir profundidad. Sin la niebla de Godot (en
// aditivo sumaría su color): se apaga con la de la ambientación (vectory_fog), como la lluvia.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay

uniform vec3 anchor_base : source_color = vec3(0.02, 0.027, 0.051);   // Palette.AnchorBase (lo pone RaceScenery)
uniform vec3 anchor_glow : source_color = vec3(0.212, 0.906, 1.0);    // Palette.AnchorGlow
uniform float peak = 0.7;

varying float v_distance;

void vertex() {
	v_distance = length((MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);
}

float fog_keep(float d) {
	return vectory_fog.z > 0.0 ? 1.0 - smoothstep(vectory_fog.x, vectory_fog.y, d) : 1.0;
}

void fragment() {
	ALBEDO = mix(anchor_base, anchor_glow, UV.x * peak) * fog_keep(v_distance);
	ALPHA = 1.0;
}
