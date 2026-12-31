// Material quemado de un casco roto (spec docs/naves-13-destruccion.md, 4.4): burnt() de la maqueta sobre el material del
// casco sano, con la pintura que lleva la nave. Lo incluyen los shaders de esta carpeta, cada uno con lo suyo:
//   BURNT_TEARS     chapa, librea y calcas: se recorta en los desgarros, con el borde quemado y a trozos al rojo
//   BURNT_SKELETON  el esqueleto: recortado en cuadernas y larguerillos
//   BURNT_GLASS     cristal agrietado y a medio romper
//   BURNT_ALPHA     transparente (cristales y calcas)
// La malla trae en CUSTOM0.xyz su posición en el casco sano (m) y en COLOR.r el peso del desgarro. Los colores, de Palette:
// los del quemado van lineales, como en la maqueta.

uniform float shown = 1.0;   // 0: la malla encogida a un punto, para compilar el shader al cargar sin que se vea

// El material del casco sano
uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable, hint_default_white;
uniform sampler2D roughness_texture : filter_linear_mipmap, repeat_enable, hint_default_white;
uniform vec4 roughness_channel = vec4(0.0, 1.0, 0.0, 0.0);
uniform sampler2D normal_texture : filter_linear_mipmap, repeat_enable, hint_normal;
uniform float normal_scale = 1.0;
uniform vec2 uv_scale = vec2(1.0);
uniform float specular = 0.5;
uniform vec4 finish = vec4(0.0, 1.0, 0.0, 0.0);   // metal, rugosidad, barniz y rugosidad del barniz
uniform float iridescence = 0.0;
// Piezas del mismo material pintadas de otra manera (las derivas de VECTOR con librea): dentro de esta caja del casco sano,
// simétrica en x, va el otro acabado
uniform vec3 other_min = vec3(1.0);
uniform vec3 other_max = vec3(-1.0);
uniform vec4 other_albedo : source_color = vec4(1.0);
uniform vec4 other_finish = vec4(0.0, 1.0, 0.0, 0.0);
uniform float other_iridescence = 0.0;

uniform vec3 soot_color;
uniform vec3 soot_light_color;
uniform vec3 ash_color;
uniform vec3 rust_color;
uniform vec3 scratch_color;
uniform vec3 inside_color;
#ifdef BURNT_TEARS
uniform vec3 edge_color;
#endif
#ifdef BURNT_GLASS
uniform vec3 crack_color;
#endif
#if defined(BURNT_TEARS) || defined(BURNT_SKELETON)
uniform vec3 hot_color;
uniform vec2 heat = vec2(0.0);   // fuerza del rojo y segundos desde que se rompió
#endif

varying vec3 sane;
varying float tear;

// El hash de la maqueta, fract(x·y·z·(x+y+z)) con x = 17·fract(celda·0,3183099 + 0,1), hecho con enteros: da los mismos valores
// (así las manchas y los agujeros caen donde allí) y siempre los mismos a los dos lados de una celda; en coma flotante, no
uvec3 lattice(ivec3 p) {
	return ((uvec3(p) * 1367130624u + 429496730u) >> 5u) * 17u;   // x, con 27 bits de decimales
}
float mixed(uint xy, uint half_xy, uint z) {
	uint high, low, xyz;
	umulExtended(xy, z, xyz, low);
	umulExtended(xyz, half_xy + (z >> 1u), high, low);
	return float(((high << 21u) | (low >> 11u)) >> 8u) / 16777216.0;
}
float hash(ivec3 p) {
	uvec3 a = lattice(p);
	uint xy, low;
	umulExtended(a.x, a.y, xy, low);
	return mixed(xy, (a.x >> 1u) + (a.y >> 1u), a.z);
}
float noise(vec3 p) {
	vec3 cell = floor(p);
	vec3 f = p - cell;
	f = f * f * (3.0 - 2.0 * f);
	uvec3 a = lattice(ivec3(cell));
	uvec3 b = lattice(ivec3(cell) + 1);
	uvec4 xs = uvec4(a.x, b.x, a.x, b.x);
	uvec4 ys = uvec4(a.y, a.y, b.y, b.y);
	uvec4 xy, low;
	umulExtended(xs, ys, xy, low);
	uvec4 halves = (xs >> 1u) + (ys >> 1u);
	vec4 near = vec4(mixed(xy.x, halves.x, a.z), mixed(xy.y, halves.y, a.z), mixed(xy.z, halves.z, a.z), mixed(xy.w, halves.w, a.z));
	vec4 far = vec4(mixed(xy.x, halves.x, b.z), mixed(xy.y, halves.y, b.z), mixed(xy.z, halves.z, b.z), mixed(xy.w, halves.w, b.z));
	vec4 v = mix(near, far, f.z);
	vec2 row = mix(v.xz, v.yw, f.x);
	return mix(row.x, row.y, f.y);
}
float fbm(vec3 p) {
	return noise(p) * 0.5 + noise(p * 2.1 + 3.0) * 0.27 + noise(p * 4.3 + 7.0) * 0.15 + noise(p * 9.1 + 1.0) * 0.08;
}

void vertex() {
	sane = CUSTOM0.xyz;
	tear = COLOR.r;
	VERTEX *= shown;
	UV *= uv_scale;
}

void fragment() {
	// ---------- Lo que falta ----------
#ifdef BURNT_SKELETON
	vec2 rib = abs(fract(sane.zx * vec2(2.9, 2.6)) - 0.5);
	if (rib.x < 0.40 && rib.y < 0.42)
		discard;
#endif
	float edge = 0.0;
#ifdef BURNT_TEARS
	// Lejos de un desgarro el ruido no llega ni al borde (0,40): se ahorra
	if (tear > 0.013) {
		float hole = tear + (fbm(sane * vec3(2.6, 2.6, 1.7) + 20.0) - 0.5) * 2.1 * (0.25 + min(1.0, tear * 1.6))
			+ (noise(sane * 11.0) - 0.5) * 0.2;
		if (hole > 0.62)
			discard;
		edge = smoothstep(0.40, 0.62, hole);
	}
#endif
	float n = fbm(sane * 1.35 + 4.0);
#ifdef BURNT_GLASS
	if (n > 0.45 && hash(ivec3(floor(sane * 2.6))) > 0.62)
		discard;
#endif

	// ---------- El material sano ----------
	vec4 paint = albedo;
	vec4 surface = finish;
	float iris = iridescence;
	vec3 mirrored = vec3(abs(sane.x), sane.yz);
	if (all(greaterThanEqual(mirrored, other_min)) && all(lessThanEqual(mirrored, other_max))) {
		paint = other_albedo;
		surface = other_finish;
		iris = other_iridescence;
	}
	paint *= texture(albedo_texture, UV);
	float metal = surface.x;
	float rough = surface.y * dot(texture(roughness_texture, UV), roughness_channel);
	NORMAL_MAP = texture(normal_texture, UV).xyz;
	NORMAL_MAP_DEPTH = normal_scale;

#ifdef BURNT_GLASS
	// Grietas: los bordes de unas celdas
	vec3 c = sane * 3.2;
	float first = 1e3;
	float second = 1e3;
	for (int i = 0; i < 9; i++) {
		ivec3 cell = ivec3(floor(c)) + ivec3(i % 3 - 1, i / 3 - 1, 0);
		vec3 at = vec3(cell) + vec3(hash(cell), hash(cell + 7), hash(cell + 13));
		float d = length((at - c) * vec3(1.0, 1.0, 0.8));
		if (d < first) {
			second = first;
			first = d;
		} else {
			second = min(second, d);
		}
	}
	float crack = 1.0 - smoothstep(0.0, 0.045, second - first);
	paint = mix(paint, vec4(crack_color, 0.95), vec4(vec3(crack * 0.8), crack));
#endif

	// ---------- El quemado ----------
	float n2 = fbm(sane * 3.3 + 11.0);
	// Hollín: media nave, sobre todo la popa y el morro
	float ends = smoothstep(-0.4, 2.4, sane.z) * 0.20 + (1.0 - smoothstep(-3.2, -1.4, sane.z)) * 0.20;
	float burnt = max(smoothstep(0.44, 0.60, n + ends * 0.8 + tear * 0.24), edge * 0.9);
	// Rayones a lo largo, hasta el metal
	float scratch = 0.0;
	if (n2 > 0.45)
		scratch = smoothstep(0.74, 0.80, noise(sane * vec3(27.0, 27.0, 4.8)) + tear * 0.08) * smoothstep(0.45, 0.6, n2)
			* (1.0 - burnt * 0.8);
	float ring = smoothstep(0.05, 0.45, burnt) * (1.0 - smoothstep(0.45, 0.95, burnt));
	vec3 color = paint.rgb * (1.0 - 0.45 * n2);
	color = mix(color, rust_color, ring * 0.55);
	if (burnt > 0.0) {
		vec3 soot = mix(soot_color, soot_light_color, smoothstep(0.35, 0.75, n2));
		soot = mix(soot, ash_color, smoothstep(0.62, 0.85, fbm(sane * 2.1 + 31.0)) * 0.45);
		color = mix(color, soot, burnt * 0.97);
	}
	if (scratch > 0.0)
		color = mix(color, scratch_color * (0.7 + 0.5 * noise(sane * 26.0)), scratch * 0.7);
#ifdef BURNT_TEARS
	color = mix(color, edge_color, smoothstep(0.72, 0.95, edge) * 0.7);
#endif
	if (!FRONT_FACING)
		color = inside_color * (0.6 + n2);

	ALBEDO = color;
#ifdef BURNT_ALPHA
	ALPHA = paint.a;
#endif
	METALLIC = mix(metal * (1.0 - burnt * 0.8), 0.95, scratch);
	ROUGHNESS = mix(mix(mix(rough, 0.5, 0.5), 0.93, burnt), 0.34, scratch);   // también la pintura que queda pierde brillo
	SPECULAR = specular;
	CLEARCOAT = surface.z * (1.0 - burnt) * (1.0 - scratch) * 0.5;
	CLEARCOAT_ROUGHNESS = max(surface.w, 0.25);

	// Cambio de color con el ángulo (perla, camaleón y cúpulas): la pasada del casco sano (ShipHull3D), donde queda pintura
	float t = 1.0 - clamp(abs(dot(normalize(NORMAL), normalize(VIEW))), 0.0, 1.0);
	vec3 film = 0.5 + 0.5 * cos(6.28318 * (vec3(0.0, 0.33, 0.67) + t * 1.6 + 0.12));
	EMISSION = film * ((0.08 + 0.92 * t * t) * iris * (1.0 - burnt) * (FRONT_FACING ? 1.0 : 0.0));

	// ---------- Al rojo ----------
#if defined(BURNT_TEARS) || defined(BURNT_SKELETON)
	float glow = 0.0;
#ifdef BURNT_TEARS
	if (edge > 0.86)
		glow = smoothstep(0.86, 1.0, edge) * smoothstep(0.45, 0.7, fbm(sane * 1.9 + 60.0)) * 1.1;
#endif
#ifdef BURNT_SKELETON
	if (tear > 0.1)
		glow = smoothstep(0.1, 0.6, tear) * smoothstep(0.5, 0.8, fbm(sane * 1.7 + 2.0)) * 0.13;
#endif
	EMISSION += hot_color * (glow * heat.x * (0.75 + 0.25 * sin(heat.y * 9.0 + sane.z * 7.0 + sane.x * 5.0)));
#endif
}
