// Neones de la megaciudad (spec docs/circuito-luz-ambiente.md, 5.1): carteles verticales de 12 m de ancho, sin luz y a
// dos caras, como los MeshBasicMaterial de la maqueta. Una MultiMesh con todos (RaceScenery): la instancia lleva en
// COLOR.r si es magenta (1) o cian (0). Color × gain (1,6 × CityNeons de la ambientación). Opacos: la niebla de Godot
// los funde con el color de la niebla, como en la maqueta.
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_opaque, cull_disabled, shadows_disabled;

uniform vec3 neon_cyan : source_color = vec3(0.212, 0.906, 1.0);      // Palette.CityNeonCyan (lo pone RaceScenery)
uniform vec3 neon_magenta : source_color = vec3(1.0, 0.263, 0.816);   // Palette.CityNeonMagenta
uniform float gain = 1.6;

varying float v_magenta;

void vertex() {
	v_magenta = COLOR.r;
}

void fragment() {
	ALBEDO = mix(neon_cyan, neon_magenta, step(0.5, v_magenta)) * gain;
}
