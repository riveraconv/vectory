using System.Collections.Generic;
using Godot;
using Vectory.Core;
using Vectory.Settings;

namespace Vectory.Circuit;

// Estrellas y lluvia de la ambientación (spec docs/circuito-luz-ambiente.md, 5.4). Lo crea RaceAmbience.Build solo si la
// ambientación lleva alguna de las dos, y monta lo que lleve:
//   Estrellas: StarField (puro) en un cuadrado por estrella, ambience_stars.gdshader; siguen a la cámara en el shader.
//   Lluvia: una malla fija de líneas con las semillas de RainField (puro) para la cantidad más alta de PARTICLES,
//   ambience_rain.gdshader; el shader las hace caer y las envuelve en la caja alrededor de la cámara.
// Todo se crea una vez al montar. En carrera (SetPlayer, cada frame desde Main) solo cambian uniformes de la lluvia y
// solo si cambian: el trazo con la velocidad de tu nave, la cantidad de PARTICLES (en vivo, sin tocar la malla) y
// amount = 1 − u del túnel; con amount 0 se oculta el nodo. Nunca se cambia de material.
// Van en su propia capa (Layer), que no ven las sondas de reflejo (Track); no proyectan sombra. Las cámaras de
// persecución y cabina ven todas las capas. Hijo de RaceAmbience.
public partial class RaceWeather : Node3D
{
	public const string StarsShaderPath = "res://shaders/ambience_stars.gdshader";
	public const string RainShaderPath = "res://shaders/ambience_rain.gdshader";
	// Capa visual de las estrellas y la lluvia (la 14): fuera de las sondas de reflejo
	public const uint Layer = 1u << 13;

	private static readonly StringName SnStarColor = "star_color";
	private static readonly StringName SnStarSize = "star_size";
	private static readonly StringName SnRainColor = "rain_color";
	private static readonly StringName SnOpacity = "opacity";
	private static readonly StringName SnAmount = "amount";
	private static readonly StringName SnCount = "count";
	private static readonly StringName SnStroke = "stroke";
	private static readonly StringName SnFallSpeed = "fall_speed";
	private static readonly StringName SnHalfWidth = "half_width";
	private static readonly StringName SnBottom = "bottom";
	private static readonly StringName SnTop = "top";

	// Caja que nunca se descarta: las dos mallas se mueven con la cámara en el shader
	private static readonly Aabb Unbounded = new(new Vector3(-1e6f, -1e6f, -1e6f), new Vector3(2e6f, 2e6f, 2e6f));

	// Lo pone RaceAmbience antes de añadirlo
	public bool Stars;
	public bool Rain;
	public int StarCount = StarField.DefaultCount;
	public float StarRadius = StarField.DefaultRadius;
	public float StarSize = 1.6f;
	public int RainLow = RainField.DefaultLowCount;
	public int RainMedium = RainField.DefaultMediumCount;
	public int RainHigh = RainField.DefaultHighCount;
	public float RainOpacity = 0.22f;
	public float RainFallSpeed = RainField.DefaultFallSpeed;
	public float RainStrokeLength = RainField.DefaultStrokeLength;
	public float RainDrag = RainField.DefaultDrag;

	// Tramos del túnel del kit (Track.KitTunnels): dentro no llueve. Vacío o null, nunca dentro
	public IReadOnlyList<TrackSpan> Tunnels;

	private MeshInstance3D _starsMesh;
	private MeshInstance3D _rainMesh;
	private ShaderMaterial _rainMaterial;
	private int _rainCount = -1;
	private float _amount = -1f;
	private Vector3 _stroke = new(float.NaN, 0f, 0f);

	public int StarsDrawn => _starsMesh != null ? System.Math.Max(0, StarCount) : 0;
	public bool HasRain => _rainMesh != null;
	public int RainCount => HasRain ? RainField.CountFor(ActiveSettings.ParticlesLevel, RainLow, RainMedium, RainHigh) : 0;

	public override void _Ready()
	{
		if (Stars)
			BuildStars();
		if (Rain)
			BuildRain();
	}

	// Tu nave, cada frame: su velocidad en el plano (x, z del mundo, m/s) y su s (hasS: si la tiene)
	public void SetPlayer(System.Numerics.Vector2 planVelocity, float s, bool hasS)
	{
		if (_rainMaterial == null)
			return;
		int count = RainField.CountFor(ActiveSettings.ParticlesLevel, RainLow, RainMedium, RainHigh);
		if (count != _rainCount)
		{
			_rainCount = count;
			_rainMaterial.SetShaderParameter(SnCount, (float)count);
		}
		float u = hasS ? TunnelAmbient.Inside(s, Tunnels) : 0f;
		float amount = RainField.Amount(u);
		if (amount != _amount)
		{
			_amount = amount;
			_rainMaterial.SetShaderParameter(SnAmount, amount);
		}
		bool visible = amount > 0f && count > 0;
		if (_rainMesh.Visible != visible)
			_rainMesh.Visible = visible;
		if (!visible)
			return;
		System.Numerics.Vector3 st = RainField.Stroke(planVelocity, RainStrokeLength, RainDrag);
		var stroke = new Vector3(st.X, st.Y, st.Z);
		if (stroke != _stroke)
		{
			_stroke = stroke;
			_rainMaterial.SetShaderParameter(SnStroke, stroke);
		}
	}

	// Un cuadrado por estrella: 4 vértices en su posición (relativa a la cámara) con la esquina en UV
	private void BuildStars()
	{
		System.Numerics.Vector3[] stars = StarField.Generate(StarCount, StarField.DefaultSeed, StarRadius);
		if (stars.Length == 0)
			return;
		var vertices = new Vector3[stars.Length * 4];
		var uvs = new Vector2[stars.Length * 4];
		var indices = new int[stars.Length * 6];
		for (int k = 0; k < stars.Length; k++)
		{
			var p = new Vector3(stars[k].X, stars[k].Y, stars[k].Z);
			int v = k * 4;
			vertices[v] = p;
			vertices[v + 1] = p;
			vertices[v + 2] = p;
			vertices[v + 3] = p;
			uvs[v] = new Vector2(-1f, -1f);
			uvs[v + 1] = new Vector2(1f, -1f);
			uvs[v + 2] = new Vector2(1f, 1f);
			uvs[v + 3] = new Vector2(-1f, 1f);
			int i = k * 6;
			indices[i] = v;
			indices[i + 1] = v + 1;
			indices[i + 2] = v + 2;
			indices[i + 3] = v;
			indices[i + 4] = v + 2;
			indices[i + 5] = v + 3;
		}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = vertices;
		arrays[(int)Mesh.ArrayType.TexUV] = uvs;
		arrays[(int)Mesh.ArrayType.Index] = indices;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

		var material = new ShaderMaterial { Shader = GD.Load<Shader>(StarsShaderPath) };
		material.SetShaderParameter(SnStarColor, Palette.AmbienceStar);
		material.SetShaderParameter(SnStarSize, StarSize);
		mesh.SurfaceSetMaterial(0, material);

		_starsMesh = NewInstance("Stars", mesh);
		AddChild(_starsMesh);
	}

	// Dos vértices por trazo con su semilla, el extremo en UV.x y el índice en UV.y; todas las de la cantidad más alta
	private void BuildRain()
	{
		int max = System.Math.Max(RainLow, System.Math.Max(RainMedium, RainHigh));
		System.Numerics.Vector3[] seeds = RainField.Seeds(max);
		if (seeds.Length == 0)
			return;
		var vertices = new Vector3[seeds.Length * 2];
		var uvs = new Vector2[seeds.Length * 2];
		for (int i = 0; i < seeds.Length; i++)
		{
			var p = new Vector3(seeds[i].X, seeds[i].Y, seeds[i].Z);
			vertices[2 * i] = p;
			vertices[2 * i + 1] = p;
			uvs[2 * i] = new Vector2(0f, i);
			uvs[2 * i + 1] = new Vector2(1f, i);
		}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = vertices;
		arrays[(int)Mesh.ArrayType.TexUV] = uvs;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);

		_rainMaterial = new ShaderMaterial { Shader = GD.Load<Shader>(RainShaderPath) };
		_rainMaterial.SetShaderParameter(SnRainColor, Palette.AmbienceRain);
		_rainMaterial.SetShaderParameter(SnOpacity, RainOpacity);
		_rainMaterial.SetShaderParameter(SnFallSpeed, RainFallSpeed);
		_rainMaterial.SetShaderParameter(SnHalfWidth, RainField.DefaultHalfWidth);
		_rainMaterial.SetShaderParameter(SnBottom, RainField.DefaultBottom);
		_rainMaterial.SetShaderParameter(SnTop, RainField.DefaultTop);
		_rainCount = RainField.CountFor(ActiveSettings.ParticlesLevel, RainLow, RainMedium, RainHigh);
		_rainMaterial.SetShaderParameter(SnCount, (float)_rainCount);
		_amount = 1f;
		_rainMaterial.SetShaderParameter(SnAmount, _amount);
		System.Numerics.Vector3 st = RainField.Stroke(System.Numerics.Vector2.Zero, RainStrokeLength, RainDrag);
		_stroke = new Vector3(st.X, st.Y, st.Z);
		_rainMaterial.SetShaderParameter(SnStroke, _stroke);
		mesh.SurfaceSetMaterial(0, _rainMaterial);

		_rainMesh = NewInstance("Rain", mesh);
		_rainMesh.Visible = _rainCount > 0;
		AddChild(_rainMesh);
	}

	private static MeshInstance3D NewInstance(string name, Mesh mesh) => new()
	{
		Name = name,
		Mesh = mesh,
		Layers = Layer,
		CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		GIMode = GeometryInstance3D.GIModeEnum.Disabled,
		CustomAabb = Unbounded
	};
}
