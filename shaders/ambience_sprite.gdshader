// Motas redondas de la escenografía (spec docs/circuito-luz-ambiente.md, 5.1 y 5.3): las balizas de las antenas y el
// polvo de luz. Cada mota es un cuadrado de 4 vértices con la misma posición (de mundo) y la esquina en UV (−1 o 1); aquí
// se abre de cara a la cámara con su lado en metros. Caída redonda del sprite de la maqueta: 1 en el centro, 0,5 a 0,35
// del radio y 0 en el borde. En suma y sin escribir profundidad.
//   Parpadeo (balizas, blink = 1): blink_floor + (1 − blink_floor) · (0,5 + 0,5 · sin(blink_speed · t))^blink_power, con
//   vectory_time (se congela en pausa).
//   PARTICLES (polvo): cada mota lleva su rango en UV2.x (DustField.Rank); las de rango ≥ fraction se sacan del recorte.
// Sin la niebla de Godot (en aditivo sumaría su color): se apaga con la de la ambientación (vectory_fog), como la lluvia.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled, skip_vertex_transform;

global uniform float vectory_time;
global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

uniform vec3 sprite_color : source_color = vec3(1.0);   // lo pone RaceScenery (Palette o la ambientación)
uniform float gain = 1.0;
uniform float opacity = 1.0;
uniform float size = 1.0;                    // m de lado
uniform float fraction = 1.0;                // parte que se dibuja (rango < fraction)
uniform float blink = 0.0;                   // 1 = parpadea
uniform float blink_speed = 3.2;
uniform float blink_floor = 0.15;
uniform float blink_power = 6.0;

varying float v_distance;
varying float v_world_y;   // y del mundo de la esquina, para la niebla de altura

void vertex() {
	if (UV2.x >= fraction) {
		// Detrás de la cámara: fuera del recorte
		VERTEX = vec3(0.0, 0.0, 10.0);
		v_distance = 0.0;
		v_world_y = 0.0;
	} else {
		vec4 view = MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
		view.xy += UV * size * 0.5;
		VERTEX = view.xyz;
		v_distance = length(view.xyz);
		v_world_y = (INV_VIEW_MATRIX * view).y;
	}
}

// Lo que queda tras la niebla de profundidad de la carrera. Sin niebla, 1
// y: la del mundo. Con la de altura (spec docs/circuito-atmosfera.md, 6.2) queda 1 − la mayor de las dos, como en la
// niebla de Godot: max(profundidad, 1 − exp(min(0, (y − altura) · densidad))). Con densidad 0, solo la de profundidad
float fog_keep(float d, float y) {
	float depth = vectory_fog.z > 0.0 ? smoothstep(vectory_fog.x, vectory_fog.y, d) : 0.0;
	float height = 1.0 - exp(min(0.0, (y - vectory_fog_height) * vectory_fog_height_density));
	return 1.0 - max(depth, height);
}

void fragment() {
	float r = length(UV);
	float fall = r < 0.35 ? mix(1.0, 0.5, r / 0.35) : mix(0.5, 0.0, clamp((r - 0.35) / 0.65, 0.0, 1.0));
	float wave = pow(0.5 + 0.5 * sin(blink_speed * vectory_time), blink_power);
	float b = mix(1.0, blink_floor + (1.0 - blink_floor) * wave, blink);
	ALBEDO = sprite_color * gain * opacity * fall * b * fog_keep(v_distance, v_world_y);
	ALPHA = 1.0;
}
