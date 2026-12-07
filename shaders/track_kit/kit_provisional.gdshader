// Material provisional de las piezas del kit de circuito sin material propio (spec docs/circuito-kit-base.md, etapa 2).
// Con luz y una cara: si una pieza sale del revés, no se ve. La superficie se ve un poco aunque no haya luces y la
// máscara B (luz incrustada) se enciende. Lo sustituye la biblioteca del kit (etapa 3).
shader_type spatial;
render_mode cull_back;

uniform vec3 surface_color = vec3(0.42, 0.45, 0.5);
uniform vec3 light_color = vec3(0.21, 0.906, 1.0);
uniform float light_energy = 3.0;
uniform float self_light = 0.35;   // parte de la superficie que se ve sin luces
uniform float roughness_value = 0.6;

void fragment() {
	float light = COLOR.b;
	ALBEDO = surface_color * (1.0 - light);
	ROUGHNESS = roughness_value;
	EMISSION = light_color * light * light_energy + surface_color * self_light * (1.0 - light);
}
