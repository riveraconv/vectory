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

void vertex() {
	if (UV.y >= count) {
		// Detrás de la cámara: fuera del recorte
		VERTEX = vec3(0.0, 0.0, 10.0);
		v_distance = 0.0;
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
		VERTEX = (VIEW_MATRIX * vec4(camera + rel, 1.0)).xyz;
	}
}

// Lo que queda tras la niebla de profundidad de la carrera (la de los hologramas del kit). Sin niebla, 1
float fog_keep(float d) {
	return vectory_fog.z > 0.0 ? 1.0 - smoothstep(vectory_fog.x, vectory_fog.y, d) : 1.0;
}

void fragment() {
	ALBEDO = rain_color * opacity * amount * fog_keep(v_distance);
	ALPHA = 1.0;
}
