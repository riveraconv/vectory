// Pantallas del kit (spec docs/circuito-meta-salida.md, 2.2, 3.3 y 6.1): KitEmissive sin luz, con la textura que dibuja
// KitScreens (un SubViewport) × brillo. La textura no tiene mipmaps: de lejos se promedian varias muestras según lo que
// ocupa el píxel, para que el texto no centellee. Cristal oscuro casi liso por encima.
shader_type spatial;
render_mode cull_back;

uniform sampler2D screen : source_color, filter_linear, repeat_disable;
uniform float brightness = 1.5;
uniform vec4 base_color : source_color = vec4(0.02, 0.025, 0.035, 1.0);
uniform float roughness = 0.12;

vec3 sample_screen(vec2 uv) {
	vec2 size = vec2(textureSize(screen, 0));
	vec2 fw = fwidth(uv) * size;
	float texels = max(fw.x, fw.y);
	if (texels <= 1.5)
		return texture(screen, uv).rgb;
	// Hasta 4 × 4 muestras repartidas por la huella del píxel
	int n = int(clamp(ceil(texels), 2.0, 4.0));
	vec2 dx = dFdx(uv), dy = dFdy(uv);
	vec3 sum = vec3(0.0);
	for (int i = 0; i < n; i++)
		for (int j = 0; j < n; j++) {
			vec2 o = (vec2(float(i), float(j)) + 0.5) / float(n) - 0.5;
			sum += texture(screen, uv + dx * o.x + dy * o.y).rgb;
		}
	return sum / float(n * n);
}

void fragment() {
	ALBEDO = base_color.rgb;
	METALLIC = 0.0;
	ROUGHNESS = roughness;
	SPECULAR = 0.5;
	EMISSION = sample_screen(UV) * brightness;
}
