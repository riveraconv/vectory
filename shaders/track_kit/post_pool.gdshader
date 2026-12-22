// Luz pintada de los postes de luz (spec docs/circuito-postes.md, 6.1): un parche por punto de luz sobre el suelo y los
// pianos, todos en una malla (LightPostPaint, LightPosts). UV: el punto dentro de la elipse (0 en el centro, 1 en el borde);
// UV2.x: la s de su poste. Se apaga con el mismo peso w con el que se enciende la luz real de ese poste (LightPostLights).
// En suma, sin escribir profundidad y sin luz; sin la niebla de Godot: se apaga con la de la ambientación (fog_keep).
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

global uniform vec4 vectory_player;          // tu nave: s, la vuelta, el medio ancho y si la hay
global uniform vec2 vectory_posts;           // postes de luz de la ambientación (spec circuito-postes, 5.2): x PostLight, y PostBeam
global uniform vec4 vectory_fog;             // niebla de la ambientación: de, a (m), 1 si la hay (aditivo: se apaga con ella)
global uniform float vectory_fog_height;          // niebla de altura: altura en el mundo (m), la de RaceAmbience
global uniform float vectory_fog_height_density;  // …y su densidad (0 = sin ella)

uniform vec3 post_color : source_color = vec3(1.0);   // el del tipo (Palette), lo pone LightPosts
uniform float strength = 0.09;               // Track.PostPoolStrength y el suelo (seco, más)
// La ventana de w, en m de s: LightPostLightSettings.Window (Behind, FullBehind, FullAhead, Ahead)
uniform vec4 window = vec4(30.0, 15.0, 95.0, 135.0);

varying flat float v_painted;

float smooth_step(float from, float to, float x) {
	if (to <= from) {
		return x < from ? 0.0 : 1.0;
	}
	float t = clamp((x - from) / (to - from), 0.0, 1.0);
	return t * t * (3.0 - 2.0 * t);
}

// w(d), la de LightPostLights.Weight y Distance: si cambia una, cambia la otra. Sin nave, 0
float post_weight(float post_s) {
	if (vectory_player.w <= 0.0) {
		return 0.0;
	}
	float d = post_s - vectory_player.x;
	d = vectory_player.y > 0.0 ? d - floor(d / vectory_player.y + 0.5) * vectory_player.y : d;
	return smooth_step(-window.x, -window.y, d) * (1.0 - smooth_step(window.z, window.w, d));
}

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
	v_painted = 1.0 - post_weight(UV2.x);
}

void fragment() {
	// Caída de la maqueta (dotDecal): 1 en el centro, 0,55 al 35 %, 0,15 al 70 % y 0 en el borde
	float r = length(UV);
	float fall = r < 0.35 ? mix(1.0, 0.55, r / 0.35)
		: (r < 0.7 ? mix(0.55, 0.15, (r - 0.35) / 0.35) : mix(0.15, 0.0, clamp((r - 0.7) / 0.3, 0.0, 1.0)));
	ALBEDO = post_color * strength * vectory_posts.x * v_painted * fall
		* fog_keep(length(VERTEX), (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).y);
	ALPHA = 1.0;
}
