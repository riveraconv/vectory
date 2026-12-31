using System;
using Godot;
using Vectory.Circuit;
using Vectory.Core;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace Vectory.Effects;

// Las marcas del trompo de todas las naves (spec docs/naves-12-choques.md, 10.1), hijo de CollisionEffects: un MultiMesh con
// un cuadrado por trozo, en suma. Las reglas son de SpinMarkField. El shader las enfría y las apaga con su edad, así que solo se
// suben cuando hay trozos nuevos. Siempre está puesto, aunque no haya marcas, para que se compile al cargar. Con la pausa no avanza.
public partial class SpinMarks : MultiMeshInstance3D
{
	private const int Stride = 16;            // transformación (12) e INSTANCE_CUSTOM (4): cuándo nació
	private const int MaxMarks = 1400;        // como la maqueta: dos naves en trompo sin parar durante lo que duran
	private const int RampSteps = 256;
	private const float LongAgo = -1000f;

	private static readonly StringName SnNow = "now";
	private static readonly StringName SnLife = "life";
	private static readonly StringName SnRamp = "ramp";
	private static readonly Aabb Everywhere = new(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f));

	private readonly SpinMarkField _field = new(MaxMarks);
	private readonly float[] _buffer = new float[MaxMarks * Stride];
	private TrackFrame _frame;
	private TrackVisualSurface _visual;
	private float _barrierOffset;
	private MultiMesh _multi;
	private ShaderMaterial _material;
	private float _now;
	private float _lastMark = LongAgo;
	private int _drawn;

	// ramp: el color según la edad (SpinMarkField.Glow). Se acercan un poco a la cámara para ganarle la profundidad al suelo
	private const string MarkShader = @"
shader_type spatial;
render_mode unshaded, blend_add, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
uniform sampler2D ramp : filter_linear, repeat_disable;
uniform float now = 0.0;
uniform float life = 6.0;
varying flat float age;
void vertex() {
	age = (now - INSTANCE_CUSTOM.x) / life;
	vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 to_eye = CAMERA_POSITION_WORLD - world;
	world += to_eye * min(0.1 / max(length(to_eye), 0.001), 0.5);
	// Apagada: el cuadrado se queda en un punto
	POSITION = age < 1.0 ? PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0) : vec4(0.0, 0.0, 0.0, 1.0);
}
void fragment() {
	ALBEDO = texture(ramp, vec2(age, 0.5)).rgb;
}
";

	public void Setup(TrackFrame frame, TrackVisualSurface visual, float barrierOffset)
	{
		_frame = frame;
		_visual = visual;
		_barrierOffset = barrierOffset;
		_multi = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseCustomData = true,
			Mesh = new PlaneMesh { Size = Vector2.One },
			InstanceCount = MaxMarks,
			CustomAabb = Everywhere
		};
		_material = new ShaderMaterial { Shader = new Shader { Code = MarkShader } };
		_material.SetShaderParameter(SnRamp, Ramp());
		_material.SetShaderParameter(SnLife, SpinMarkField.Life);
		_material.SetShaderParameter(SnNow, 0f);
		Multimesh = _multi;
		MaterialOverride = _material;
		CastShadow = ShadowCastingSetting.Off;
		Layers = RaceWeather.Layer;   // fuera de las sondas de reflejo
		CustomAabb = Everywhere;
		for (int i = 0; i < MaxMarks; i++)
			_buffer[i * Stride + 12] = LongAgo;
		RenderingServer.MultimeshSetBuffer(_multi.GetRid(), new ReadOnlySpan<float>(_buffer));
	}

	// Una nave en este paso de física. grip: el agarre que le queda (SpinState); forward y velocity, en planta
	public void Step(int ship, bool spinning, float grip, bool airborne, NVector3 position, NVector2 forward, NVector2 velocity,
		float halfWidth)
	{
		if (_multi == null)
			return;
		float sideSpeed = NVector2.Dot(velocity, new NVector2(-forward.Y, forward.X));
		_field.Step(ship, SpinMarkField.Leaves(spinning, grip, sideSpeed, airborne), _frame, _visual, _barrierOffset, position, forward,
			halfWidth, _now);
	}

	public override void _Process(double delta)
	{
		if (_multi == null)
			return;
		if (_field.Added != _drawn)
		{
			for (int n = Math.Max(_drawn, _field.Added - MaxMarks); n < _field.Added; n++)
				Write(n % MaxMarks);
			_drawn = _field.Added;
			_lastMark = _now;
			RenderingServer.MultimeshSetBuffer(_multi.GetRid(), new ReadOnlySpan<float>(_buffer));
		}
		_now += (float)delta;
		if (_now - _lastMark < SpinMarkField.Life + 1f)
			_material.SetShaderParameter(SnNow, _now);
	}

	// El cuadrado de 1 × 1 en el suelo: a lo ancho, a lo alto (sin uso) y a lo largo
	private void Write(int slot)
	{
		SpinMark mark = _field[slot];
		NVector3 along = mark.To - mark.From;
		NVector3 across = NVector3.Normalize(NVector3.Cross(along, mark.Up)) * SpinMarkField.Width;
		NVector3 center = (mark.From + mark.To) * 0.5f;
		int o = slot * Stride;
		Row(o, across.X, mark.Up.X, along.X, center.X);
		Row(o + 4, across.Y, mark.Up.Y, along.Y, center.Y);
		Row(o + 8, across.Z, mark.Up.Z, along.Z, center.Z);
		_buffer[o + 12] = mark.Time;
	}

	private void Row(int o, float x, float y, float z, float w)
	{
		_buffer[o] = x;
		_buffer[o + 1] = y;
		_buffer[o + 2] = z;
		_buffer[o + 3] = w;
	}

	// Lo que suma la marca según su edad, de 0 a Life. En coma flotante: al nacer pasa de 1
	internal static ImageTexture Ramp()
	{
		Image image = Image.CreateEmpty(RampSteps, 1, false, Image.Format.Rgbah);
		for (int i = 0; i < RampSteps; i++)
		{
			(float heat, float brightness) = SpinMarkField.Glow(SpinMarkField.Life * i / (RampSteps - 1));
			image.SetPixel(i, 0, Palette.SpinMarkCold.Lerp(Palette.SpinMarkHot, heat) * brightness);
		}
		return ImageTexture.CreateFromImage(image);
	}
}
