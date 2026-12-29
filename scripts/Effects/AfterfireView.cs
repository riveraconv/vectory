using Godot;
using Vectory.Core;
using Vectory.Ship;

namespace Vectory.Effects;

// Bola de fuego del petardeo de tu nave (spec docs/sonido-2b-petardeo-bola-fuego.md, 4; maqueta
// designs/petardeo-visual.html, fireball, glow y el reflejo de spawn): por cada golpe vivo de AfterfireFx, una esfera
// deformada por ruido, un destello de cara a la cámara y un plano en la pista. Sin reglas: dibuja lo que lleva AfterfireFx.
// No toca las toberas ni el retroempuje.
//
// Las 6 bolas, 6 destellos y 6 reflejos están montados desde el principio y siempre puestos (nada de cambiar de shader
// en carrera): con fuerza 0, el shader encoge la malla a un punto y no pinta nada. Bola y destello cuelgan del casco
// (ladeo y compresión incluidos); el reflejo, del cuerpo de la nave, a la altura de la pista. En cabina no se ve nada.
public partial class AfterfireView : Node
{
	private static readonly StringName SnStrength = "strength";
	private static readonly StringName SnAge = "age";
	private static readonly StringName SnTime = "time";
	private static readonly StringName SnSeed = "seed";
	private static readonly StringName SnDeform = "deform";
	private static readonly StringName SnGlow = "glow";
	private static readonly StringName SnHot = "hot_color";
	private static readonly StringName SnOrange = "orange_color";
	private static readonly StringName SnRed = "red_color";
	private static readonly StringName SnColor = "main_color";
	private static readonly StringName SnSide = "side";

	private static Shader _ballShader, _flashShader, _reflectionShader;
	private static SphereMesh _sphere;

	private readonly MeshInstance3D[] _balls = new MeshInstance3D[AfterfireFx.Max];
	private readonly ShaderMaterial[] _ballMaterials = new ShaderMaterial[AfterfireFx.Max];
	private readonly MeshInstance3D[] _flashes = new MeshInstance3D[AfterfireFx.Max];
	private readonly ShaderMaterial[] _flashMaterials = new ShaderMaterial[AfterfireFx.Max];
	private readonly MeshInstance3D[] _reflections = new MeshInstance3D[AfterfireFx.Max];
	private readonly ShaderMaterial[] _reflectionMaterials = new ShaderMaterial[AfterfireFx.Max];
	private readonly bool[] _shown = new bool[AfterfireFx.Max];
	private Vector3 _nozzle;   // boca derecha, en los ejes de la nave (la izquierda, con x cambiada de signo)

	// ship: el casco (Spaceship); body: el cuerpo de la nave (Player), alineado con la pista
	public void Setup(Node3D ship, Node3D body)
	{
		_ballShader ??= new Shader { Code = BallShader };
		_flashShader ??= new Shader { Code = FlashShader };
		_reflectionShader ??= new Shader { Code = ReflectionShader };
		_sphere ??= new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 64, Rings = 32 };   // ~2100 vértices
		var quad = new QuadMesh { Size = Vector2.One };
		var plane = new PlaneMesh { Size = Vector2.One };

		for (int i = 0; i < AfterfireFx.Max; i++)
		{
			var ball = new ShaderMaterial { Shader = _ballShader };
			ball.SetShaderParameter(SnHot, Linear(Palette.AfterfireHot));
			ball.SetShaderParameter(SnOrange, Linear(Palette.AfterfireOrange));
			ball.SetShaderParameter(SnRed, Linear(Palette.AfterfireRed));
			_ballMaterials[i] = ball;
			_balls[i] = Instance("AfterfireBall", _sphere, ball, 3f);
			ship.AddChild(_balls[i]);

			var flash = new ShaderMaterial { Shader = _flashShader };
			flash.SetShaderParameter(SnColor, Linear(Palette.AfterfireFlash));
			_flashMaterials[i] = flash;
			_flashes[i] = Instance("AfterfireFlash", quad, flash, 3f);
			ship.AddChild(_flashes[i]);

			var reflection = new ShaderMaterial { Shader = _reflectionShader };
			reflection.SetShaderParameter(SnColor, Linear(Palette.AfterfireReflection));
			_reflectionMaterials[i] = reflection;
			_reflections[i] = Instance("AfterfireReflection", plane, reflection, 1f);
			body.AddChild(_reflections[i]);
		}
	}

	// Los colores de la maqueta ya son lineales: van tal cual al shader
	private static Vector3 Linear(Color c) => new(c.R, c.G, c.B);

	private static MeshInstance3D Instance(string name, Mesh mesh, Material material, float cullMargin) => new()
	{
		Name = name,
		Mesh = mesh,
		MaterialOverride = material,
		CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		ExtraCullMargin = cullMargin
	};

	// Bocas de la nave (en depuración puede cambiar en carrera)
	public void SetShip(ShipVisualProfile visual)
	{
		System.Numerics.Vector3 p = visual.Thrusters.Nozzle;
		_nozzle = new Vector3(p.X, p.Y, p.Z);
	}

	// Lo de este frame. chase: cámara de persecución (en cabina no se ve nada); floorY: la pista bajo la nave, en los ejes
	// del cuerpo (también en las crestas); idle: lo que flota el casco dentro de la nave (spec docs/naves-7-idle.md, 4)
	public void Show(AfterfireFx fx, bool chase, float floorY, in Transform3D idle)
	{
		AfterfireSettings s = fx.Settings;
		for (int i = 0; i < AfterfireFx.Max; i++)
		{
			AfterfireBurst b = fx.Burst(i);
			bool on = chase && b.Alive;
			if (!on && !_shown[i])
				continue;
			_shown[i] = on;
			float x = b.Nozzle == 0 ? -_nozzle.X : _nozzle.X;

			float ball = on ? AfterfireFx.BallStrength(b, s) : 0f;
			ShaderMaterial bm = _ballMaterials[i];
			bm.SetShaderParameter(SnStrength, ball);
			if (ball > 0f)
			{
				bm.SetShaderParameter(SnAge, AfterfireFx.BallK(b, s));
				bm.SetShaderParameter(SnTime, b.Age);
				bm.SetShaderParameter(SnSeed, b.Seed);
				bm.SetShaderParameter(SnDeform, s.BallDeform);
				bm.SetShaderParameter(SnGlow, new Vector2(s.BallGlow, s.BallGlowBase));
				float r = AfterfireFx.BallRadius(b, s);
				_balls[i].Position = idle * new Vector3(x, _nozzle.Y, _nozzle.Z + s.BallBehind);
				_balls[i].Scale = new Vector3(r, r, r);
			}

			float flash = on ? AfterfireFx.FlashIntensity(b, s) : 0f;
			_flashMaterials[i].SetShaderParameter(SnStrength, flash);
			if (flash > 0f)
			{
				_flashMaterials[i].SetShaderParameter(SnSide, AfterfireFx.FlashSide(b, s));
				_flashes[i].Position = idle * new Vector3(x, _nozzle.Y, _nozzle.Z + s.FlashBehind);
			}

			float reflection = on ? AfterfireFx.ReflectionIntensity(b, s) : 0f;
			_reflectionMaterials[i].SetShaderParameter(SnStrength, reflection);
			if (reflection > 0f)
			{
				_reflections[i].Position = new Vector3(x, floorY + s.ReflectionLift, _nozzle.Z + s.ReflectionBehind);
				_reflections[i].Scale = new Vector3(s.ReflectionWidth * s.Size, 1f, s.ReflectionLength * s.Size);
			}
		}
	}

	// Ruido de la maqueta (NOISE): ruido de valor 3D y fbm de 4 octavas
	private const string Noise = @"
float hash(vec3 p) {
	p = fract(p * 0.3183099 + 0.1);
	p *= 17.0;
	return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float noise(vec3 x) {
	vec3 i = floor(x);
	vec3 f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(mix(hash(i), hash(i + vec3(1.0, 0.0, 0.0)), f.x), mix(hash(i + vec3(0.0, 1.0, 0.0)), hash(i + vec3(1.0, 1.0, 0.0)), f.x), f.y),
		mix(mix(hash(i + vec3(0.0, 0.0, 1.0)), hash(i + vec3(1.0, 0.0, 1.0)), f.x), mix(hash(i + vec3(0.0, 1.0, 1.0)), hash(i + vec3(1.0, 1.0, 1.0)), f.x), f.y), f.z);
}
float fbm(vec3 p) {
	float v = 0.0;
	float a = 0.5;
	for (int i = 0; i < 4; i++) {
		v += a * noise(p);
		p *= 2.02;
		a *= 0.5;
	}
	return v;
}
";

	// Bola (4.3): esfera de radio 1 (el radio, con la escala del nodo) abultada por el ruido, que se va comiendo desde lo
	// más flojo del ruido y pasa de blanco a naranja y a rojo. age = k (0–1); time = τ en s.
	private const string BallShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_back, shadows_disabled, fog_disabled;
uniform float strength = 0.0;
uniform float age = 0.0;
uniform float time = 0.0;
uniform float seed = 0.0;
uniform float deform = 0.7;
uniform vec2 glow = vec2(1.8, 0.3);
uniform vec3 hot_color;
uniform vec3 orange_color;
uniform vec3 red_color;
varying vec3 vP;
" + Noise + @"
void vertex() {
	vP = VERTEX;
	if (strength <= 0.0) {
		VERTEX = vec3(0.0);
	} else {
		float n = fbm(VERTEX * 2.2 + vec3(seed) + vec3(0.0, 0.0, time * 3.0));
		VERTEX += NORMAL * (n - 0.5) * deform;
	}
}
void fragment() {
	float n = fbm(vP * 3.0 + vec3(seed * 1.7) + vec3(0.0, 0.0, time * 4.0));
	float th = age * 0.95;
	float al = smoothstep(th, th + 0.18, n);
	float rim = pow(abs(dot(normalize(NORMAL), VIEW)), 1.2);
	float kk = clamp(age * 1.2 + (0.6 - n) * 0.8, 0.0, 1.0);
	vec3 c = mix(hot_color, orange_color, smoothstep(0.0, 0.5, kk));
	c = mix(c, red_color, smoothstep(0.5, 1.0, kk));
	ALBEDO = c * (glow.x * (1.0 - age) + glow.y) * strength * al * rim;
}
";

	// Destello (4.4): sprite redondo de cara a la cámara; side: lado en m
	private const string FlashShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
uniform vec3 main_color;
uniform float strength = 0.0;
uniform float side = 0.0;
void vertex() {
	float s = strength > 0.0 ? side : 0.0;
	vec3 center = MODEL_MATRIX[3].xyz;
	vec3 world = center + INV_VIEW_MATRIX[0].xyz * VERTEX.x * s + INV_VIEW_MATRIX[1].xyz * VERTEX.y * s;
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
}
void fragment() {
	float d = length(UV - 0.5) * 2.0;
	float a = d < 0.25 ? mix(1.0, 0.55, d / 0.25) : d < 1.0 ? mix(0.55, 0.0, (d - 0.25) / 0.75) : 0.0;
	ALBEDO = main_color * strength * a;
}
";

	// Reflejo (4.5): plano horizontal (el tamaño, con la escala del nodo) con una mancha suave, sin centro marcado (la del
	// destello parecía un foco; decisión del usuario): (1 − d²)², por debajo del umbral del glow
	private const string ReflectionShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
uniform vec3 main_color;
uniform float strength = 0.0;
void vertex() {
	if (strength <= 0.0) {
		VERTEX = vec3(0.0);
	}
}
void fragment() {
	float d = length(UV - 0.5) * 2.0;
	float q = max(1.0 - d * d, 0.0);
	ALBEDO = main_color * strength * q * q;
}
";
}
