// Haces de anclaje (spec docs/circuito-luz-ambiente.md, 5.2), los de la maqueta: líneas que cuelgan del canto de la
// losa, del fondo al cian según el peso de cada vértice en UV.x ((1 − a)^1,8, AnchorField): mix(base, glow, peso · peak).
// Una sola malla de líneas por circuito (RaceScenery). En suma y sin escribir profundidad. Sin la niebla de Godot (en
// aditivo sumaría su color): se apaga con la de la ambientación (vectory_fog), como la lluvia.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

uniform vec3 anchor_base : source_color = vec3(0.02, 0.027, 0.051);   // Palette.AnchorBase (lo pone RaceScenery)
uniform vec3 anchor_glow : source_color = vec3(0.212, 0.906, 1.0);    // Palette.AnchorGlow
uniform float peak = 0.7;

varying float v_distance;
varying float v_world_y;   // y del mundo, para la niebla de altura

void vertex() {
	v_distance = length((MODELVIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);
	v_world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

// y: la del mundo. Con la de altura (spec docs/circuito-atmosfera.md, 6.2) queda 1 − la mayor de las dos, como en la
// niebla de Godot: max(profundidad, 1 − exp(min(0, (y − altura) · densidad))). Con densidad 0, solo la de profundidad
float fog_keep(float d, float y) {
	float depth = vectory_fog.z > 0.0 ? smoothstep(vectory_fog.x, vectory_fog.y, d) : 0.0;
	float height = 1.0 - exp(min(0.0, (y - vectory_fog_height) * vectory_fog_height_density));
	return 1.0 - max(depth, height);
}

void fragment() {
	ALBEDO = mix(anchor_base, anchor_glow, UV.x * peak) * fog_keep(v_distance, v_world_y);
	ALPHA = 1.0;
}
