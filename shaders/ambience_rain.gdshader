// Lluvia de las ambientaciones con Rain (spec docs/circuito-luz-ambiente.md, 5.4), la de la maqueta: trazos en una caja
// de 70 × 42 × 70 m alrededor de la cámara, en suma y sin escribir profundidad. Una malla fija de líneas con todas las
// semillas (RainField.Seeds), generada una vez: cada trazo son 2 vértices con su semilla en VERTEX, el extremo en UV.x
// (0 abajo, 1 arriba) y su índice en UV.y. Lo mismo que RainField.Offset: caen con vectory_time × fall_speed (se
// congela en pausa) envueltas en y, y en x y z quedan quietas en el mundo, envueltas en la caja que sigue a la cámara.
// En carrera solo cambian uniformes: stroke (el trazo con la velocidad de tu nave), amount (el túnel) y count (PARTICLES;
// los trazos con índice ≥ count se sacan del recorte). Sin la niebla de Godot (en aditivo sumaría su color): se apaga con
// la de la ambientación (vectory_fog), como los hologramas del kit.
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled, skip_vertex_transform;

global uniform float vectory_time;
global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

uniform vec3 rain_color : source_color = vec3(0.624, 0.706, 0.847);   // Palette.AmbienceRain (lo pone RaceWeather)
uniform float opacity = 0.22;
uniform float amount = 1.0;                  // 1 − u del túnel
uniform float count = 3200.0;                // trazos que se dibujan
uniform vec3 stroke = vec3(0.0, 0.9, 0.0);   // de abajo a arriba del trazo (RainField.Stroke)
uniform float fall_speed = 26.0;
uniform float half_width = 35.0;
uniform float bottom = -8.0;
uniform float top = 34.0;

varying float v_distance;
varying float v_world_y;   // y del mundo, para la niebla de altura

void vertex() {
	if (UV.y >= count) {
		// Detrás de la cámara: fuera del recorte
		VERTEX = vec3(0.0, 0.0, 10.0);
		v_distance = 0.0;
		v_world_y = 0.0;
	} else {
		vec3 camera = INV_VIEW_MATRIX[3].xyz;
		float width = 2.0 * half_width;
		float height = top - bottom;
		vec3 rel;
		rel.x = mod(VERTEX.x - camera.x + half_width, width) - half_width;
		rel.y = mod(VERTEX.y - vectory_time * fall_speed - bottom, height) + bottom;
		rel.z = mod(VERTEX.z - camera.z + half_width, width) - half_width;
		rel += stroke * UV.x;
		v_distance = length(rel);
		v_world_y = camera.y + rel.y;
		VERTEX = (VIEW_MATRIX * vec4(camera + rel, 1.0)).xyz;
	}
}

// Lo que queda tras la niebla de profundidad de la carrera (la de los hologramas del kit). Sin niebla, 1
// y: la del mundo. Con la de altura (spec docs/circuito-atmosfera.md, 6.2) queda 1 − la mayor de las dos, como en la
// niebla de Godot: max(profundidad, 1 − exp(min(0, (y − altura) · densidad))). Con densidad 0, solo la de profundidad
float fog_keep(float d, float y) {
	float depth = vectory_fog.z > 0.0 ? smoothstep(vectory_fog.x, vectory_fog.y, d) : 0.0;
	float height = 1.0 - exp(min(0.0, (y - vectory_fog_height) * vectory_fog_height_density));
	return 1.0 - max(depth, height);
}

void fragment() {
	ALBEDO = rain_color * opacity * amount * fog_keep(v_distance, v_world_y);
	ALPHA = 1.0;
}
