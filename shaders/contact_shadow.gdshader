// Sombra de contacto de una nave (spec docs/circuito-luz-naves.md, 4): su silueta en negro sobre el suelo, bajo ella.
// Negro con transparencia, sin luz y sin escribir profundidad. Con la niebla de Godot: de lejos se funde con el suelo.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;

uniform sampler2D silhouette : filter_linear_mipmap, repeat_disable;   // blanco, la nave
uniform float pull = 0.25;               // m hacia la cámara: solo gana la profundidad, no se mueve en pantalla
instance uniform float opacity = 0.0;

void vertex() {
	// El plano es recto y la pista no: sin esto, en las hondonadas el suelo asomaría por los extremos
	vec3 eye = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
	vec3 to_eye = eye - VERTEX;
	float d = length((MODEL_MATRIX * vec4(to_eye, 0.0)).xyz);
	VERTEX += to_eye * min(pull / max(d, 0.001), 0.5);
}

void fragment() {
	ALBEDO = vec3(0.0);
	ALPHA = texture(silhouette, UV).r * opacity;
}
