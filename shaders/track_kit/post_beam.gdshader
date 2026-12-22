// Haz de los postes de luz (spec docs/circuito-postes.md, 6.2; beamMat de la maqueta 6): un cono abierto de la luz a la
// pista, por las dos caras (MultiMesh de LightPosts, malla unidad estirada). v = UV.y: 1 arriba y 0 en el suelo, donde se
// apaga del todo y no marca un borde. |N·V|² borra la silueta. Se apaga cerca de la cámara, así que al cruzarlo no hay
// fogonazo; quieto y sin parpadeo.
// En suma, sin escribir profundidad y sin luz; sin la niebla de Godot: se apaga con la de la ambientación (fog_keep).
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

global uniform vec2 vectory_posts;           // postes de luz de la ambientación (spec circuito-postes, 5.2): x PostLight, y PostBeam
global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay (aditivo: se apaga con ella)
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

uniform vec3 post_color : source_color = vec3(1.0);   // el del tipo (Palette), lo pone LightPosts
uniform float gain = 0.45;
uniform float cap = 0.25;                    // tope de un haz entero: cada píxel lo suman dos caras, así que la mitad cada una
uniform float near_from = 6.0;               // m a la cámara: apagado hasta aquí…
uniform float near_to = 18.0;                // …y entero desde aquí

// Lo que queda tras la niebla de profundidad de la carrera (la de Godot: smoothstep de la distancia): en aditivo, la
// niebla de Godot sumaría su color, así que estos shaders van sin ella y se apagan solos. Sin niebla, 1
// y: la del mundo. Con la de altura (spec docs/circuito-atmosfera.md, 6.2) queda 1 − la mayor de las dos, como en la
// niebla de Godot: max(profundidad, 1 − exp(min(0, (y − altura) · densidad))). Con densidad 0, solo la de profundidad
float fog_keep(float d, float y) {
	float depth = vectory_fog.z > 0.0 ? smoothstep(vectory_fog.x, vectory_fog.y, d) : 0.0;
	float height = 1.0 - exp(min(0.0, (y - vectory_fog_height) * vectory_fog_height_density));
	return 1.0 - max(depth, height);
}

void vertex() {
	// La malla va estirada (radio y largo distintos): la normal, dividida por el cuadrado de cada escala, para que siga
	// siendo perpendicular al cono
	mat3 m = mat3(MODEL_MATRIX);
	NORMAL = NORMAL / vec3(dot(m[0], m[0]), dot(m[1], m[1]), dot(m[2], m[2]));
}

void fragment() {
	float d = length(VERTEX);
	float facing = abs(dot(normalize(NORMAL), VIEW));
	// clamp: con MSAA, en el borde del triángulo v puede salirse un poco y pow daría NaN
	float a = pow(clamp(UV.y, 0.0, 1.0), 1.6) * vectory_posts.y * gain;
	// El tope va antes que |N·V|²: con mucha luz, la silueta sigue borrada
	ALBEDO = post_color * min(a, cap * 0.5) * facing * facing * smoothstep(near_from, near_to, d)
		* fog_keep(d, (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).y);
	ALPHA = 1.0;
}
