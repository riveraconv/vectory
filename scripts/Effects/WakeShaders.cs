namespace Vectory.Effects;

// Shaders del rastro en pista (spec docs/naves-10-rastro.md, 6), traducidos de designs/naves-rastro.html (cloudM, dropM y
// markM). Las partículas no guardan estado: cada instancia lleva su nacimiento y su velocidad, y aquí se calcula dónde está.
// Nube, gotas y granos: columna 3 de la transformación, dónde nace; 0, velocidad sobre la pista; 1, normal (x, z) y altura al
// nacer; 2, velocidad hacia arriba, freno del aire y gravedad. COLOR: opacidad, vida, tamaño al nacer y al morir.
// INSTANCE_CUSTOM: hora a la que nace, azar, alargado y luz del sitio (WakeLight).
// Marcas: columna 3, principio; 0, fin; 1, normal (x, z) y medio ancho; 2, metros en el principio y largo. COLOR: opacidad y
// vida. INSTANCE_CUSTOM: hora de cada extremo y luz.
// Las gotas y las marcas de la maqueta tapan menos de lo que suman (alfa × 0,8 y × 0,75): con la mezcla normal sale igual
// dividiendo el color por eso mismo.
public static class WakeShaders
{
	public const int MaxShips = 8;

	private const string Common = @"
uniform float now = 0.0;
uniform bool water = true;
uniform vec3 tint = vec3(1.0);        // agua o polvo
uniform vec3 sky_light = vec3(0.0);
uniform vec3 ground_light = vec3(0.0);
uniform vec3 sun_light = vec3(0.0);
uniform vec3 sun_direction = vec3(0.0, 1.0, 0.0);
uniform vec3 barrier_blue = vec3(0.0);
uniform vec3 barrier_orange = vec3(0.0);
uniform vec3 post_light = vec3(0.0);
// Las llamas de las 8 naves, una por columna: sitio en el mundo y fuerza, y su color. En matrices y no en arrays: un array
// se copiaría en la memoria de C# cada frame
uniform mat4 flame_at_a;
uniform mat4 flame_at_b;
uniform mat4 flame_color_a;
uniform mat4 flame_color_b;
uniform vec4 spark_at = vec4(0.0);    // las chispas de tu nave: sitio y fuerza
uniform vec3 spark_color = vec3(0.0);
uniform vec3 scratch_white = vec3(0.0);   // arañazo al rojo, según se enfría
uniform vec3 scratch_orange = vec3(0.0);
uniform vec3 scratch_red = vec3(0.0);
vec3 barrier_light(float packed) { return mix(barrier_blue, barrier_orange, floor(packed) / 63.0); }
vec3 lamps(vec3 world, float packed) {
	vec3 sum = post_light * fract(packed) / 0.99;
	for (int i = 0; i < 4; i++) {
		vec3 a = flame_at_a[i].xyz - world, b = flame_at_b[i].xyz - world;
		sum += flame_color_a[i].rgb * (flame_at_a[i].w / (1.0 + 0.55 * dot(a, a)));
		sum += flame_color_b[i].rgb * (flame_at_b[i].w / (1.0 + 0.55 * dot(b, b)));
	}
	vec3 s = spark_at.xyz - world;
	return sum + spark_color * (spark_at.w / (1.0 + 0.55 * dot(s, s)));
}
vec3 up_of(vec4 column) { return vec3(column.x, sqrt(max(0.0, 1.0 - column.x * column.x - column.y * column.y)), column.y); }
";

	// Nube: agua pulverizada o polvo. Volumen falso: la luz le da por un lado y a contraluz del sol se enciende. Se deshace con
	// la edad, se funde con el suelo en sus últimos 35 cm y con la cámara entre 9 y 3 m
	public const string Cloud = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, skip_vertex_transform;
uniform sampler2D puff : filter_linear_mipmap, repeat_disable;
uniform float near_fade = 1.0;        // en cabina, solo una parte
" + Common + @"
varying float opacity;
varying float height;
varying float worn;                   // edad / vida
varying vec2 corner;
varying vec2 facing;
varying vec3 lamp;
varying vec3 side_light;
void vertex() {
	float t = now - INSTANCE_CUSTOM.x;
	float life = COLOR.y;
	if (t < 0.0 || t >= life) {
		VERTEX = vec3(0.0);
		POSITION = vec4(2.0, 2.0, 2.0, 1.0);
	} else {
		float u = clamp(t / life, 0.0, 1.0);
		vec3 velocity = MODEL_MATRIX[0].xyz;
		vec3 up = up_of(MODEL_MATRIX[1]);
		float drag = MODEL_MATRIX[2].y;
		float keep = exp(-drag * t);
		float travel = (1.0 - keep) / drag;
		float size = mix(COLOR.z, COLOR.w, pow(u, 0.55));
		float seed = INSTANCE_CUSTOM.y;
		float h = max(size * 0.3, MODEL_MATRIX[1].z + MODEL_MATRIX[2].x * travel - 0.5 * MODEL_MATRIX[2].z * t * t);
		vec3 center = MODEL_MATRIX[3].xyz + velocity * travel + up * h;
		center += vec3(sin(seed * 43.0 + t * 3.1), 0.0, cos(seed * 71.0 + t * 2.7)) * 0.16 * u * size;
		// Recién nacida, estirada en el sentido en el que va
		vec3 going = (VIEW_MATRIX * vec4(velocity * keep + up * (MODEL_MATRIX[2].x * keep - MODEL_MATRIX[2].z * t), 0.0)).xyz;
		vec2 dir = length(going.xy) > 0.2 ? normalize(going.xy) : vec2(1.0, 0.0);
		vec2 p = VERTEX.xy * 2.0;
		vec2 q = dir * p.x * size * (1.0 + INSTANCE_CUSTOM.z * (1.0 - u)) + vec2(-dir.y, dir.x) * p.y * size;
		VERTEX = (VIEW_MATRIX * vec4(center, 1.0)).xyz + vec3(q, 0.0);
		vec3 offset = INV_VIEW_MATRIX[0].xyz * q.x + INV_VIEW_MATRIX[1].xyz * q.y;
		height = h + dot(offset, up);
		float a = seed * 6.283 + t * (seed - 0.5) * 1.6;
		UV = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a))) * p * 0.5 + 0.5;
		corner = p;
		facing = q / size;
		worn = u;
		lamp = lamps(center + offset, INSTANCE_CUSTOM.w);
		side_light = barrier_light(INSTANCE_CUSTOM.w);
		opacity = COLOR.x * smoothstep(0.0, 0.07, u) * pow(1.0 - u, 1.35) * mix(1.0, smoothstep(3.0, 9.0, -VERTEX.z), near_fade);
		POSITION = PROJECTION_MATRIX * vec4(VERTEX, 1.0);   // si una rama la escribe, la otra también
	}
}
void fragment() {
	vec4 t = texture(puff, UV);
	float a = t.a * (1.0 - smoothstep(0.65, 1.0, length(corner)));
	a *= mix(1.0, smoothstep(0.12 + worn * 0.42, 0.62 + worn * 0.4, t.r + 0.18), 0.75);
	a *= opacity * smoothstep(0.0, 0.35, height);
	vec3 n = normalize(vec3(facing * 0.95 + (t.r - 0.5) * 0.5, 0.55));
	vec3 sun = (VIEW_MATRIX * vec4(sun_direction, 0.0)).xyz;
	float up = dot(n, VIEW_MATRIX[1].xyz) * 0.5 + 0.5;
	float lit = clamp(dot(n, sun) * 0.6 + 0.4, 0.0, 1.0);
	float through = pow(max(dot(normalize(VERTEX), sun), 0.0), 7.0);
	vec3 light = mix(ground_light, sky_light, up) + sun_light * (lit * lit * 0.9 + through * 1.5)
		+ side_light * (0.55 + 0.45 * (1.0 - up)) + lamp;
	ALBEDO = tint * light * (0.72 + 0.55 * t.r);
	ALPHA = clamp(a, 0.0, 1.0);
}
";

	// Gotas y granos: trazos con el desenfoque real de la cámara. Nunca más finos que un píxel: por debajo baja su opacidad
	public const string Drop = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, skip_vertex_transform;
uniform vec3 camera_velocity = vec3(0.0);
uniform float shutter = 0.009;        // s
" + Common + @"
varying float opacity;
varying vec2 corner;
varying float glint;
varying float grain;
varying vec3 lamp;
varying vec3 side_light;
void vertex() {
	float t = now - INSTANCE_CUSTOM.x;
	float life = COLOR.y;
	float gravity = MODEL_MATRIX[2].z;
	float h = MODEL_MATRIX[1].z + MODEL_MATRIX[2].x * t - 0.5 * gravity * t * t;
	bool shown = t >= 0.0 && t < life && h >= 0.0;
	if (shown) {
		float u = clamp(t / life, 0.0, 1.0);
		vec3 velocity = MODEL_MATRIX[0].xyz;
		vec3 up = up_of(MODEL_MATRIX[1]);
		float drag = MODEL_MATRIX[2].y;
		float keep = exp(-drag * t);
		vec3 center = MODEL_MATRIX[3].xyz + velocity * (1.0 - keep) / drag + up * h;
		vec3 going = velocity * keep + up * (MODEL_MATRIX[2].x - gravity * t) - camera_velocity;
		float speed = length(going);
		float thick = COLOR.z;
		vec3 tail = going / max(speed, 0.01) * clamp(speed * shutter, thick * 1.2, COLOR.w);
		vec3 a = (VIEW_MATRIX * vec4(center, 1.0)).xyz;
		vec3 b = (VIEW_MATRIX * vec4(center - tail, 1.0)).xyz;
		float z = max(-a.z, 0.1);
		float pixel = 2.0 / (abs(PROJECTION_MATRIX[1][1]) * VIEWPORT_SIZE.y);
		float wide = max(thick, pixel * z * 0.85);
		vec3 d = b - a;
		vec3 side = normalize(cross(length(d) > 1e-4 ? d : vec3(1.0, 0.0, 0.0), a));
		vec2 p = VERTEX.xy * 2.0;
		VERTEX = mix(a, b, p.x * 0.5 + 0.5) + side * p.y * wide;
		corner = p;
		float seed = INSTANCE_CUSTOM.y;
		glint = fract(seed * 17.3 + t * (9.0 + seed * 8.0));
		grain = water ? 1.0 : mix(0.45, 0.8, fract(seed * 7.7));
		opacity = COLOR.x * min(1.0, thick / wide * 1.35) * smoothstep(1.2, 3.0, z) * smoothstep(0.0, 0.04, u) * (1.0 - u * u);
		lamp = lamps(center, INSTANCE_CUSTOM.w);
		side_light = barrier_light(INSTANCE_CUSTOM.w);
		shown = VERTEX.z < -0.05;
		POSITION = PROJECTION_MATRIX * vec4(VERTEX, 1.0);
	}
	if (!shown) {
		VERTEX = vec3(0.0);
		POSITION = vec4(2.0, 2.0, 2.0, 1.0);
	}
}
void fragment() {
	float x = corner.x * 0.5 + 0.5;
	float a = (1.0 - corner.y * corner.y) * smoothstep(0.0, 0.12, x) * pow(max(0.0, 1.0 - x), 0.8) * opacity;
	vec3 sun = (VIEW_MATRIX * vec4(sun_direction, 0.0)).xyz;
	float shine = water ? pow(glint, 9.0) * 2.2 : 0.0;   // el agua centellea; los granos, no
	vec3 light = mix(ground_light, sky_light, 0.75) + sun_light * (0.55 + 2.2 * pow(max(dot(normalize(VERTEX), sun), 0.0), 9.0))
		+ side_light * (1.2 + shine * 1.6) + lamp * 1.6;
	ALBEDO = tint * grain * light * (1.0 + shine) / 0.8;
	ALPHA = clamp(a * 0.8, 0.0, 1.0);
}
";

	// Marcas pegadas a la pista: dos labios de espuma a cada lado, o un velo de polvo. 6 cm por encima y un poco hacia la
	// cámara, para ganarle la profundidad al suelo
	public const string Mark = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, skip_vertex_transform;
" + Common + @"
varying float opacity;
varying float worn;
varying vec2 metres;
varying float across;
varying float along;
varying flat int kind;                // WakeMarkKind
varying vec3 lamp;
varying vec3 side_light;
void vertex() {
	float y = VERTEX.y + 0.5;
	float life = COLOR.y;
	bool shown = life > 0.0 && now >= INSTANCE_CUSTOM.y && now - INSTANCE_CUSTOM.x < life * 1.2;
	if (shown) {
		float u = (now - mix(INSTANCE_CUSTOM.x, INSTANCE_CUSTOM.y, y)) / life;
		vec3 from = MODEL_MATRIX[3].xyz;
		vec3 to = MODEL_MATRIX[0].xyz;
		vec3 up = up_of(MODEL_MATRIX[1]);
		vec3 side = normalize(cross(to - from, up));
		kind = int(MODEL_MATRIX[2].z + 0.5);
		along = y * 2.0 - 1.0;
		float half_width = MODEL_MATRIX[1].z * (kind == 0 ? 1.0 + (water ? 0.35 : 0.9) * u : 1.0);
		across = clamp(VERTEX.x * 2.0 * half_width, -COLOR.z, COLOR.w) / half_width;   // sin pasar del muro
		vec3 world = mix(from, to, y) + side * across * half_width + up * 0.06;
		metres = vec2(across * half_width, MODEL_MATRIX[2].x + y * MODEL_MATRIX[2].y);
		worn = clamp(u, 0.0, 1.0);
		opacity = COLOR.x;
		lamp = lamps(world, INSTANCE_CUSTOM.w);
		side_light = barrier_light(INSTANCE_CUSTOM.w);
		vec3 to_eye = CAMERA_POSITION_WORLD - world;
		world += to_eye * min(0.1 / max(length(to_eye), 0.001), 0.5);
		VERTEX = (VIEW_MATRIX * vec4(world, 1.0)).xyz;
		POSITION = PROJECTION_MATRIX * vec4(VERTEX, 1.0);
	} else {
		VERTEX = vec3(0.0);
		POSITION = vec4(2.0, 2.0, 2.0, 1.0);
	}
}
float hash(vec2 p) {
	p = fract(p * vec2(0.1031, 0.1030));
	p += dot(p, p.yx + 33.33);
	return fract((p.x + p.y) * p.x);
}
float noise(vec2 p) {
	vec2 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0)), f.x), f.y);
}
void fragment() {
	float x = abs(across), k = 1.0 - worn, a;
	vec3 light = sky_light + sun_light * 0.8 + side_light * 1.3 + lamp;
	vec3 color = tint;
	if (kind == 1) {
		// Arañazo: de blanco cálido a rojo, con luz propia
		vec3 hot = worn < 0.25 ? mix(scratch_white, scratch_orange, worn / 0.25)
			: mix(scratch_orange, scratch_red, (worn - 0.25) / 0.75);
		color = vec3(1.0);
		light = hot * 3.75;
		a = (1.0 - x * x) * (0.6 + 0.7 * noise(metres * vec2(14.0, 5.0))) * pow(k, 2.2) * opacity / 0.75;
	} else if (kind == 2) {
		// Onda de charco: un anillo que se abre, con otro dentro
		float r = length(vec2(across, along));
		float ring = 0.2 + 0.72 * pow(worn, 0.6);
		float outer = (r - ring) / 0.07, inner = (r - ring * 0.66) / 0.06;
		a = (exp(-outer * outer) + 0.5 * exp(-inner * inner) + 0.22 * (1.0 - smoothstep(0.0, ring, r)) * k)
			* (0.55 + 0.75 * noise(metres * 3.1)) * k * k * opacity * (1.0 - smoothstep(0.97, 1.0, r));
		light *= 1.3;
	} else if (water) {
		vec2 q = metres + vec2(noise(metres * 1.3) - 0.5, 0.0) * 0.14;
		float n = noise(q * vec2(4.6, 0.9)) * 0.45 + noise(q * vec2(13.0, 2.6)) * 0.33 + noise(q * vec2(31.0, 7.0)) * 0.22;
		float outer = (x - 0.72) / 0.15, inner = (x - 0.42) / 0.2;
		float lips = exp(-outer * outer) + 0.5 * exp(-inner * inner);
		a = lips * smoothstep(0.34 + worn * 0.3, 0.78, n + lips * 0.16) * smoothstep(0.0, 0.1, worn) * k * k * opacity * 0.8;
		light *= 1.15;
	} else {
		float n = noise(metres * vec2(0.9, 0.32)) * 0.65 + noise(metres * vec2(2.7, 1.1)) * 0.35;
		a = (1.0 - smoothstep(0.2, 1.0, x)) * smoothstep(0.25, 0.85, n + 0.15) * smoothstep(0.0, 0.12, worn) * k * k * opacity;
	}
	ALBEDO = color * light / 0.75;
	ALPHA = clamp(a * 0.75, 0.0, 1.0);
}
";
}
