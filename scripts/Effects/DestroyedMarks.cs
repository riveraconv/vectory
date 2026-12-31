using System;
using Godot;
using Vectory.Circuit;
using Vectory.Core;
using Vectory.Ship;
using NVector3 = System.Numerics.Vector3;

namespace Vectory.Effects;

// Lo que deja en el suelo una nave destruida (spec docs/naves-13-destruccion.md, 7), hijo de CollisionEffects: los surcos, en un
// MultiMesh de cuadrados, y la mancha quemada, una malla fija que se amolda a la pista con una textura de alturas. Las reglas son
// de DestroyedGrooves y DestroyedScorch. Uno por nave, creado al cargar; el primero está puesto hasta que se compila, y
// los demás, ocultos hasta que hay algo que enseñar. Con la chatarra parada, su caja es la de lo que ocupa: lejos o detrás no cuesta.
public partial class DestroyedMarks : Node3D
{
	private const int Stride = 16;            // transformación (12) e INSTANCE_CUSTOM (4): cuándo nació
	private const int MaxPieces = 2000;       // 2 surcos de más de 200 m
	private const int WarmFrames = 10;
	// Detrás de los charcos y las sombras de contacto, y delante del humo, el fuego y las chispas
	private const float ScorchSorting = -149000f, GrooveSorting = -148000f;

	private static readonly StringName SnNow = "now";
	private static readonly StringName SnRamp = "ramp";
	private static readonly StringName SnScar = "scar_color";
	private static readonly StringName SnLife = "scar_life";
	private static readonly StringName SnOpacity = "scar_opacity";
	private static readonly StringName SnHotLife = "hot_life";
	private static readonly StringName SnHeights = "heights";
	private static readonly StringName SnShown = "shown";
	private static readonly StringName SnColor = "burnt_color";
	private static readonly StringName SnSize = "size";
	private static readonly Aabb Everywhere = new(new Vector3(-1e5f, -1e5f, -1e5f), new Vector3(2e5f, 2e5f, 2e5f));

	private readonly DestroyedGrooves _field = new(MaxPieces, new Random());
	private readonly float[] _buffer = new float[MaxPieces * Stride];
	private readonly float[] _points = new float[DestroyedScorch.Points * DestroyedScorch.Points * 4];
	private readonly byte[] _pointBytes = new byte[DestroyedScorch.Points * DestroyedScorch.Points * 16];
	private TrackFrame _frame;
	private TrackVisualSurface _visual;
	private float _barrierOffset;
	private MultiMeshInstance3D _grooves;
	private MultiMesh _multi;
	private MeshInstance3D _scorch;
	private ShaderMaterial _grooveMaterial, _scorchMaterial;
	private Image _heights;
	private ImageTexture _heightsTexture;
	private float _now, _shown;
	private int _drawn, _warm;
	private bool _placed, _boxed;
	private Aabb _box;
	private static Shader _grooveShader, _scorchShader;

	// Con alfa premultiplicado: a la vez oscurece (la cicatriz) y suma (el rojo). Se acerca un poco a la cámara para ganarle la
	// profundidad al suelo
	private const string GrooveShader = @"
shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;
uniform sampler2D ramp : filter_linear, repeat_disable;
uniform vec3 scar_color;
uniform float now = 0.0;
uniform float hot_life = 6.0;
uniform float scar_life = 90.0;
uniform float scar_opacity = 0.8;
varying flat float age;
void vertex() {
	age = now - INSTANCE_CUSTOM.x;
	vec3 world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 to_eye = CAMERA_POSITION_WORLD - world;
	world += to_eye * min(0.12 / max(length(to_eye), 0.001), 0.5);
	POSITION = age < scar_life ? PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0) : vec4(0.0, 0.0, 0.0, 1.0);
}
void fragment() {
	float edge = smoothstep(0.5, 0.3, abs(UV.x - 0.5));
	float a = scar_opacity * (1.0 - age / scar_life) * edge;
	vec3 hot = age < hot_life ? texture(ramp, vec2(age / hot_life, 0.5)).rgb : vec3(0.0);
	ALBEDO = scar_color * a + hot * edge;
	ALPHA = a;
}
";

	// Cada vértice está donde dice la textura: x, y y z desde el centro, y m hasta la barrera (por detrás no se pinta)
	private const string ScorchShader = @"
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform sampler2D heights : filter_nearest, repeat_disable;
uniform vec3 burnt_color;
uniform float size = 11.0;
uniform float shown = 0.0;
varying vec4 spot;
float hash(vec2 p) {
	uvec2 q = uvec2(ivec2(p)) * uvec2(1597334673u, 3812015801u);
	uint n = (q.x ^ q.y) * 1597334673u;
	n ^= n >> 15u;
	return float(n >> 8u) / 16777215.0;
}
float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
void vertex() {
	ivec2 last = textureSize(heights, 0) - 1;
	spot = texelFetch(heights, ivec2(round(UV * vec2(last))), 0);
	vec3 world = MODEL_MATRIX[3].xyz + spot.xyz;
	vec3 to_eye = CAMERA_POSITION_WORLD - world;
	world += to_eye * min(0.1 / max(length(to_eye), 0.001), 0.5);
	POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(world, 1.0);
}
void fragment() {
	float r = length(spot.xyz) / (0.5 * size);
	vec2 p = UV * 9.0 + 40.0;
	float n = noise(p) * 0.55 + noise(p * 2.3 + 3.0) * 0.28 + noise(p * 5.1 + 9.0) * 0.17;
	ALBEDO = burnt_color;
	ALPHA = 0.96 * shown * (1.0 - smoothstep(0.15, 0.85, r + (n - 0.5) * 0.7)) * smoothstep(0.0, 0.05, spot.w);
}
";

	// warm: compila sus shaders, que son los mismos para todas
	public void Setup(TrackFrame frame, TrackVisualSurface visual, float barrierOffset, bool warm)
	{
		_warm = warm ? 0 : WarmFrames;
		_frame = frame;
		_visual = visual;
		_barrierOffset = barrierOffset;

		_multi = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseCustomData = true,
			Mesh = new PlaneMesh { Size = Vector2.One },
			InstanceCount = MaxPieces,
			VisibleInstanceCount = 1,
			CustomAabb = Everywhere
		};
		RenderingServer.MultimeshSetBuffer(_multi.GetRid(), new ReadOnlySpan<float>(_buffer));
		_grooveMaterial = new ShaderMaterial { Shader = _grooveShader ??= new Shader { Code = GrooveShader } };
		_grooveMaterial.SetShaderParameter(SnRamp, SpinMarks.Ramp());
		_grooveMaterial.SetShaderParameter(SnScar, Raw(Palette.DestroyedScar));
		_grooveMaterial.SetShaderParameter(SnHotLife, SpinMarkField.Life);
		_grooveMaterial.SetShaderParameter(SnLife, DestroyedGrooves.Life);
		_grooveMaterial.SetShaderParameter(SnOpacity, DestroyedGrooves.ScarOpacity);
		_grooves = new MultiMeshInstance3D { Name = "Grooves", Multimesh = _multi, MaterialOverride = _grooveMaterial, SortingOffset = GrooveSorting };
		Add(_grooves);

		_heights = Image.CreateFromData(DestroyedScorch.Points, DestroyedScorch.Points, false, Image.Format.Rgbaf, _pointBytes);
		_heightsTexture = ImageTexture.CreateFromImage(_heights);
		_scorchMaterial = new ShaderMaterial { Shader = _scorchShader ??= new Shader { Code = ScorchShader } };
		_scorchMaterial.SetShaderParameter(SnHeights, _heightsTexture);
		_scorchMaterial.SetShaderParameter(SnColor, Raw(Palette.DestroyedScorch));
		_scorchMaterial.SetShaderParameter(SnSize, DestroyedScorch.Size);
		_scorchMaterial.SetShaderParameter(SnShown, 0f);
		_scorch = new MeshInstance3D
		{
			Name = "Scorch",
			Mesh = new PlaneMesh
			{
				Size = Vector2.One,
				SubdivideWidth = DestroyedScorch.Cells - 1,
				SubdivideDepth = DestroyedScorch.Cells - 1
			},
			MaterialOverride = _scorchMaterial,
			SortingOffset = ScorchSorting
		};
		Add(_scorch);
	}

	private void Add(GeometryInstance3D node)
	{
		node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		node.Layers = RaceWeather.Layer;   // fuera de las sondas de reflejo
		node.CustomAabb = Everywhere;
		node.Visible = _warm < WarmFrames;
		AddChild(node);
	}

	// Un paso de física de la chatarra, después de DestroyedBody.Step
	public void Step(DestroyedBody body)
	{
		if (_multi == null)
			return;
		_field.Step(body, _now);
		if (!body.Stopped)
			return;
		if (!_placed)
			Place(body);
		_shown = DestroyedScorch.Shown(body.StoppedTime);
	}

	private void Place(DestroyedBody body)
	{
		_placed = true;
		NVector3 origin = body.Ground.Origin;
		DestroyedScorch.Fill(_frame, _visual, _barrierOffset, body.Ground, origin, _points);
		Buffer.BlockCopy(_points, 0, _pointBytes, 0, _pointBytes.Length);
		_heights.SetData(DestroyedScorch.Points, DestroyedScorch.Points, false, Image.Format.Rgbaf, _pointBytes);
		_heightsTexture.Update(_heights);
		_scorch.GlobalPosition = new Vector3(origin.X, origin.Y, origin.Z);
		_scorch.CustomAabb = new Aabb(Vector3.One * -DestroyedScorch.Size, Vector3.One * (2f * DestroyedScorch.Size));
	}

	public override void _Process(double delta)
	{
		if (_multi == null)
			return;
		if (_warm < WarmFrames)
			_warm++;
		if (_field.Added != _drawn)
		{
			for (int n = Math.Max(_drawn, _field.Added - MaxPieces); n < _field.Added; n++)
				Write(n % MaxPieces);
			_drawn = _field.Added;
			RenderingServer.MultimeshSetBuffer(_multi.GetRid(), new ReadOnlySpan<float>(_buffer));
			_multi.VisibleInstanceCount = Math.Min(_drawn, MaxPieces);
		}
		else if (_placed && !_boxed)
		{
			_boxed = true;   // ya no crece
			_grooves.CustomAabb = _box.Grow(0.5f);
		}
		_now += (float)delta;
		bool grooves = _drawn > 0 && _now - _field[(_drawn - 1) % MaxPieces].Time < DestroyedGrooves.Life;
		Show(_grooves, grooves);
		Show(_scorch, _shown > 0f);
		if (grooves)
			_grooveMaterial.SetShaderParameter(SnNow, _now);
		if (_shown > 0f)
			_scorchMaterial.SetShaderParameter(SnShown, _shown);
	}

	private void Show(Node3D node, bool on)
	{
		on |= _warm < WarmFrames;
		if (node.Visible != on)
			node.Visible = on;
	}

	// El cuadrado de 1 × 1 en el suelo: a lo ancho, a lo alto (sin uso) y a lo largo
	private void Write(int slot)
	{
		Groove g = _field[slot];
		NVector3 along = g.To - g.From;
		NVector3 across = NVector3.Normalize(NVector3.Cross(along, g.Up)) * (2f * g.HalfWidth);
		NVector3 center = (g.From + g.To) * 0.5f;
		var at = new Vector3(center.X, center.Y, center.Z);
		_box = slot == 0 && _drawn == 0 ? new Aabb(at, Vector3.Zero) : _box.Expand(at);
		int o = slot * Stride;
		Row(o, across.X, g.Up.X, along.X, center.X);
		Row(o + 4, across.Y, g.Up.Y, along.Y, center.Y);
		Row(o + 8, across.Z, g.Up.Z, along.Z, center.Z);
		_buffer[o + 12] = g.Time;
	}

	private void Row(int o, float x, float y, float z, float w)
	{
		_buffer[o] = x;
		_buffer[o + 1] = y;
		_buffer[o + 2] = z;
		_buffer[o + 3] = w;
	}

	private static Vector3 Raw(Color c) => new(c.R, c.G, c.B);
}
