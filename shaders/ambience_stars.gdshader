// Estrellas de las ambientaciones con Stars (spec docs/circuito-luz-ambiente.md, 5.4): las 2.500 de la maqueta en una
// esfera de 3.800 m que sigue a la cámara, de tamaño fijo en pantalla (1,6 px), sin niebla y sin escribir profundidad.
// Cada estrella es un cuadrado de 4 vértices con la misma posición (relativa a la cámara, StarField) y la esquina en UV
// (−1 o 1): aquí se le suma la posición de la cámara y se abre en pantalla el tamaño en píxeles. No van como puntos
// porque con D3D12 POINT_SIZE no cambia el tamaño (siempre 1 px). Transparente para dibujarse después del cielo.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled, skip_vertex_transform;

uniform vec3 star_color : source_color = vec3(0.651, 0.722, 0.847);   // Palette.AmbienceStar (lo pone RaceWeather)
uniform float star_size = 1.6;                                        // px de lado
uniform float opacity = 1.0;

void vertex() {
	vec3 camera = INV_VIEW_MATRIX[3].xyz;
	vec4 view = VIEW_MATRIX * vec4(camera + VERTEX, 1.0);
	VERTEX = view.xyz;
	vec4 clip = PROJECTION_MATRIX * view;
	// La NDC mide 2 de lado a lado: medio lado de star_size px = star_size / tamaño de la pantalla
	clip.xy += UV * star_size / VIEWPORT_SIZE * clip.w;
	POSITION = clip;
}

void fragment() {
	ALBEDO = star_color;
	ALPHA = opacity;
}
