using System.Collections.Generic;
using Godot;
using Vectory.Core;
using Vectory.Settings;

namespace Vectory.Circuit;

// Escenografía de la ambientación (spec docs/circuito-luz-ambiente.md, 5.1 a 5.3). La crea RaceAmbience.BuildScenery
// con el circuito ya montado:
//   Megaciudad B · Sólida: CityGenerator (puro) en un disco alrededor de la caja en planta del trazado. Cuerpos en una
//   MultiMesh de cajas por porción del disco (Sectors), con el tono de su edificio y city_facade.gdshader (con luz, recibe
//   sombras, no las proyecta); máquinas de azotea y antenas en otra por porción (StandardMaterial3D); neones en una
//   MultiMesh de carteles (city_neon.gdshader); balizas como motas de cara a la cámara que parpadean
//   (ambience_sprite.gdshader).
//   Haces de anclaje: AnchorField (puro), una malla de líneas (ambience_anchor.gdshader).
//   Polvo de luz: DustField (puro), una malla de motas (ambience_sprite.gdshader) con el color y la opacidad de la
//   ambientación; PARTICLES recorta por rango, en vivo, sin tocar la malla.
// Todo se crea una vez al montar. En carrera solo cambia, y solo cuando cambia PARTICLES, la fracción del polvo; el
// parpadeo va en el shader con vectory_time. Nunca se cambia de material. Va en su propia capa (Layer), que no ven las
// sondas de reflejo (Track); no proyecta sombras. Lo aditivo se apaga con vectory_fog; lo opaco, con la niebla de Godot.
// Hijo de RaceAmbience.
public partial class RaceScenery : Node3D
{
	public const string FacadeShaderPath = "res://shaders/city_facade.gdshader";
	public const string NeonShaderPath = "res://shaders/city_neon.gdshader";
	public const string SpriteShaderPath = "res://shaders/ambience_sprite.gdshader";
	public const string AnchorShaderPath = "res://shaders/ambience_anchor.gdshader";
	// Capa visual de la escenografía (la 15): fuera de las sondas de reflejo
	public const uint Layer = 1u << 14;

	private static readonly StringName SnGlassColor = "glass_color";
	private static readonly StringName SnGlassMix = "glass_mix";
	private static readonly StringName SnGlassRoughness = "glass_roughness";
	private static readonly StringName SnGlassMetallic = "glass_metallic";
	private static readonly StringName SnConcreteRoughness = "concrete_roughness";
	private static readonly StringName SnConcreteMetallic = "concrete_metallic";
	private static readonly StringName SnCell = "cell";
	private static readonly StringName SnLitShare = "lit_share";
	private static readonly StringName SnToneCold = "tone_cold";
	private static readonly StringName SnToneCyan = "tone_cyan";
	private static readonly StringName SnToneWarm = "tone_warm";
	private static readonly StringName SnWindows = "windows";
	private static readonly StringName SnConcrete = "concrete";
	private static readonly StringName SnGlow = "glow";
	private static readonly StringName SnGlowTone = "glow_tone";
	private static readonly StringName SnAaRange = "aa_range";
	private static readonly StringName SnMeanGlass = "mean_glass";
	private static readonly StringName SnMeanLight = "mean_light";
	private static readonly StringName SnGroundY = "ground_y";
	private static readonly StringName SnNeonCyan = "neon_cyan";
	private static readonly StringName SnNeonMagenta = "neon_magenta";
	private static readonly StringName SnGain = "gain";
	private static readonly StringName SnSpriteColor = "sprite_color";
	private static readonly StringName SnOpacity = "opacity";
	private static readonly StringName SnSize = "size";
	private static readonly StringName SnFraction = "fraction";
	private static readonly StringName SnBlink = "blink";
	private static readonly StringName SnBlinkSpeed = "blink_speed";
	private static readonly StringName SnBlinkFloor = "blink_floor";
	private static readonly StringName SnBlinkPower = "blink_power";
	private static readonly StringName SnAnchorBase = "anchor_base";
	private static readonly StringName SnAnchorGlow = "anchor_glow";
	private static readonly StringName SnPeak = "peak";

	// Lo pone RaceAmbience antes de añadirlo
	public TrackAmbience Ambience;
	public TrackFrame Frame;
	public float SlabEdge = 21.6f;            // m del eje: canto de la losa (Track.SlabEdge)
	public float LowestY;                     // cota más baja del trazado
	public int Seed = 1;                      // semilla de la ciudad (CityGenerator.SeedFor)
	public CitySettings City = new();

	// Ciudad: materiales
	public float GlassMix = 0.85f;
	public float GlassRoughness = 0.12f;
	public float GlassMetallic = 0.6f;
	public float ConcreteRoughness = 0.82f;
	public float ConcreteMetallic = 0.1f;
	public Vector2 WindowCell = new(3.4f, 3.8f);
	public float WindowLitShare = 0.16f;
	public float WindowGain = 1.5f;
	public Vector2 WindowAaRange = new(0.3f, 0.9f);
	public float WindowMeanGlass = 0.42f;
	public float WindowMeanLight = 0.05f;
	public float MachineRoughness = 0.6f;
	public float MachineMetallic = 0.5f;
	public float NeonGain = 1.6f;
	public float BeaconSize = 7f;
	public float BeaconGain = 3f;
	public float BeaconBlinkSpeed = 3.2f;
	public float BeaconBlinkFloor = 0.15f;
	public float BeaconBlinkPower = 6f;

	// Anclajes
	public float AnchorSpacing = AnchorField.DefaultSpacing;
	public float AnchorLength = AnchorField.DefaultLength;
	public int AnchorSegments = AnchorField.DefaultSegments;
	public float AnchorTop = AnchorField.DefaultTop;
	public float AnchorFadePower = AnchorField.DefaultFadePower;
	public float AnchorPeak = 0.7f;

	// Polvo
	public float DustSpacing = DustField.DefaultSpacing;
	public float DustLateralMin = DustField.DefaultLateralMin;
	public float DustLateralMax = DustField.DefaultLateralMin + DustField.DefaultLateralRange;
	public float DustHeightMin = DustField.DefaultHeightMin;
	public float DustHeightMax = DustField.DefaultHeightMin + DustField.DefaultHeightRange;
	public float DustSize = 1.1f;
	public float DustLow = DustField.DefaultLow;
	public float DustMedium = DustField.DefaultMedium;
	public float DustHigh = DustField.DefaultHigh;

	private ShaderMaterial _dustMaterial;
	private int _dustLevel = -1;

	public CityPlan Plan { get; private set; }
	public int AnchorLines { get; private set; }
	public int DustCount { get; private set; }

	public override void _Ready()
	{
		if (Frame == null || Ambience == null)
			return;
		BuildCity();
		BuildAnchors();
		BuildDust();
	}

	public override void _Process(double delta)
	{
		if (_dustMaterial == null)
			return;
		int level = ActiveSettings.ParticlesLevel;
		if (level != _dustLevel)
		{
			_dustLevel = level;
			_dustMaterial.SetShaderParameter(SnFraction, DustField.Fraction(level, DustLow, DustMedium, DustHigh));
		}
	}

	// Motas dibujadas con el PARTICLES de ahora
	public int DustDrawn => DustField.Drawn(DustCount, DustField.Fraction(ActiveSettings.ParticlesLevel, DustLow, DustMedium, DustHigh));

	// ---------- Ciudad ----------

	private void BuildCity()
	{
		CityGenerator.PlanBox(Frame.Plan, out System.Numerics.Vector2 min, out System.Numerics.Vector2 max);
		Plan = CityGenerator.Generate(min, max, LowestY, Seed, City);

		var facade = new ShaderMaterial { Shader = GD.Load<Shader>(FacadeShaderPath) };
		facade.SetShaderParameter(SnGlassColor, Palette.CityGlass);
		facade.SetShaderParameter(SnGlassMix, GlassMix);
		facade.SetShaderParameter(SnGlassRoughness, GlassRoughness);
		facade.SetShaderParameter(SnGlassMetallic, GlassMetallic);
		facade.SetShaderParameter(SnConcreteRoughness, ConcreteRoughness);
		facade.SetShaderParameter(SnConcreteMetallic, ConcreteMetallic);
		facade.SetShaderParameter(SnCell, WindowCell);
		facade.SetShaderParameter(SnLitShare, WindowLitShare);
		// Los tonos van tal cual (sin source_color): en la maqueta son números lineales del shader
		facade.SetShaderParameter(SnToneCold, Rgb(Palette.CityWindowCold));
		facade.SetShaderParameter(SnToneCyan, Rgb(Palette.CityWindowCyan));
		facade.SetShaderParameter(SnToneWarm, Rgb(Palette.CityWindowWarm));
		facade.SetShaderParameter(SnWindows, Ambience.CityWindows * WindowGain);
		facade.SetShaderParameter(SnConcrete, Ambience.CityConcrete);
		// Resplandor de noche con el tono medio de las ventanas, en el reparto de la maqueta (45 / 30 / 25 %)
		facade.SetShaderParameter(SnGlow, Ambience.CityGlow);
		facade.SetShaderParameter(SnGlowTone, Rgb(Palette.CityWindowCold) * 0.45f + Rgb(Palette.CityWindowCyan) * 0.30f
			+ Rgb(Palette.CityWindowWarm) * 0.25f);
		facade.SetShaderParameter(SnAaRange, WindowAaRange);
		facade.SetShaderParameter(SnMeanGlass, WindowMeanGlass);
		facade.SetShaderParameter(SnMeanLight, WindowMeanLight);
		facade.SetShaderParameter(SnGroundY, Plan.GroundY);

		var machine = new StandardMaterial3D
		{
			AlbedoColor = Palette.CityMachine,
			Roughness = MachineRoughness,
			Metallic = MachineMetallic
		};

		var box = new BoxMesh { Size = Vector3.One };
		int sectors = System.Math.Max(1, City.Sectors);
		for (int k = 0; k < sectors; k++)
		{
			AddBoxes($"CityTiers{k}", box, facade, Plan.Tiers, k, true);
			AddBoxes($"CityRoofs{k}", box, machine, Plan.Roofs, k, false, Plan.Antennas);
		}
		BuildNeons();
		BuildBeacons();
	}

	// Una MultiMesh con las cajas de esa porción (de una o dos listas); con colors, el tono de cada una en COLOR
	private void AddBoxes(string name, Mesh mesh, Material material, List<CityBox> boxes, int sector, bool colors,
		List<CityBox> more = null)
	{
		int count = CountIn(boxes, sector) + (more != null ? CountIn(more, sector) : 0);
		if (count == 0)
			return;
		var mm = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = colors,
			Mesh = mesh
		};
		mm.InstanceCount = count;
		int i = 0;
		i = FillBoxes(mm, boxes, sector, colors, i);
		if (more != null)
			FillBoxes(mm, more, sector, colors, i);
		AddChild(NewMultiMesh(name, mm, material));
	}

	private static int CountIn(List<CityBox> boxes, int sector)
	{
		int n = 0;
		foreach (CityBox b in boxes)
		{
			if (b.Sector == sector)
				n++;
		}
		return n;
	}

	private static int FillBoxes(MultiMesh mm, List<CityBox> boxes, int sector, bool colors, int i)
	{
		foreach (CityBox b in boxes)
		{
			if (b.Sector != sector)
				continue;
			var basis = Basis.FromScale(new Vector3(b.Size.X, b.Size.Y, b.Size.Z));
			var origin = new Vector3(b.Base.X, b.Base.Y + b.Size.Y * 0.5f, b.Base.Z);
			mm.SetInstanceTransform(i, new Transform3D(basis, origin));
			if (colors)
				mm.SetInstanceColor(i, new Color(b.Color.X, b.Color.Y, b.Color.Z));
			i++;
		}
		return i;
	}

	private void BuildNeons()
	{
		if (Plan.Neons.Count == 0)
			return;
		var mm = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			UseColors = true,
			Mesh = new QuadMesh { Size = new Vector2(City.NeonWidth, 1f) }
		};
		mm.InstanceCount = Plan.Neons.Count;
		for (int i = 0; i < Plan.Neons.Count; i++)
		{
			CityNeon n = Plan.Neons[i];
			Basis basis = Basis.FromEuler(new Vector3(0f, n.Turned ? Mathf.Pi * 0.5f : 0f, 0f)).Scaled(new Vector3(1f, n.Height, 1f));
			mm.SetInstanceTransform(i, new Transform3D(basis, new Vector3(n.Center.X, n.Center.Y, n.Center.Z)));
			mm.SetInstanceColor(i, n.Magenta ? new Color(1f, 1f, 1f) : new Color(0f, 0f, 0f));
		}
		var material = new ShaderMaterial { Shader = GD.Load<Shader>(NeonShaderPath) };
		material.SetShaderParameter(SnNeonCyan, Palette.CityNeonCyan);
		material.SetShaderParameter(SnNeonMagenta, Palette.CityNeonMagenta);
		material.SetShaderParameter(SnGain, NeonGain * Ambience.CityNeons);
		AddChild(NewMultiMesh("CityNeons", mm, material));
	}

	private void BuildBeacons()
	{
		if (Plan.Beacons.Count == 0)
			return;
		var material = SpriteMaterial(Palette.CityBeacon, BeaconGain, 1f, BeaconSize);
		material.SetShaderParameter(SnBlink, 1f);
		material.SetShaderParameter(SnBlinkSpeed, BeaconBlinkSpeed);
		material.SetShaderParameter(SnBlinkFloor, BeaconBlinkFloor);
		material.SetShaderParameter(SnBlinkPower, BeaconBlinkPower);
		AddChild(NewSprites("CityBeacons", Plan.Beacons, null, material, BeaconSize));
	}

	// ---------- Anclajes ----------

	private void BuildAnchors()
	{
		System.Numerics.Vector3[] tops = AnchorField.Tops(Frame.At, Frame.LapLength, SlabEdge, AnchorTop, AnchorSpacing);
		tops = AnchorField.WithoutCrossings(tops, Frame, SlabEdge, AnchorLength, AnchorSpacing);
		AnchorLines = tops.Length;
		if (tops.Length == 0 || AnchorSegments <= 0)
			return;
		AnchorField.Segments(tops, out System.Numerics.Vector3[] positions, out float[] weights, AnchorLength,
			AnchorSegments, AnchorFadePower);
		var vertices = new Vector3[positions.Length];
		var uvs = new Vector2[positions.Length];
		for (int i = 0; i < positions.Length; i++)
		{
			vertices[i] = new Vector3(positions[i].X, positions[i].Y, positions[i].Z);
			uvs[i] = new Vector2(weights[i], 0f);
		}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = vertices;
		arrays[(int)Mesh.ArrayType.TexUV] = uvs;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);

		var material = new ShaderMaterial { Shader = GD.Load<Shader>(AnchorShaderPath) };
		material.SetShaderParameter(SnAnchorBase, Palette.AnchorBase);
		material.SetShaderParameter(SnAnchorGlow, Palette.AnchorGlow);
		material.SetShaderParameter(SnPeak, AnchorPeak);
		mesh.SurfaceSetMaterial(0, material);
		AddChild(NewInstance("Anchors", mesh));
	}

	// ---------- Polvo ----------

	private void BuildDust()
	{
		System.Numerics.Vector3[] motes = DustField.Generate(Frame.At, Frame.LapLength, DustSpacing, DustLateralMin,
			DustLateralMax - DustLateralMin, DustHeightMin, DustHeightMax - DustHeightMin);
		DustCount = motes.Length;
		if (motes.Length == 0)
			return;
		var points = new List<System.Numerics.Vector3>(motes);
		var ranks = new float[motes.Length];
		for (int i = 0; i < ranks.Length; i++)
			ranks[i] = DustField.Rank(i);
		_dustMaterial = SpriteMaterial(Ambience.DustColor, 1f, Ambience.DustOpacity, DustSize);
		_dustLevel = ActiveSettings.ParticlesLevel;
		_dustMaterial.SetShaderParameter(SnFraction, DustField.Fraction(_dustLevel, DustLow, DustMedium, DustHigh));
		AddChild(NewSprites("Dust", points, ranks, _dustMaterial, DustSize));
	}

	// ---------- Comunes ----------

	private static ShaderMaterial SpriteMaterial(Color color, float gain, float opacity, float size)
	{
		var material = new ShaderMaterial { Shader = GD.Load<Shader>(SpriteShaderPath) };
		material.SetShaderParameter(SnSpriteColor, color);
		material.SetShaderParameter(SnGain, gain);
		material.SetShaderParameter(SnOpacity, opacity);
		material.SetShaderParameter(SnSize, size);
		material.SetShaderParameter(SnFraction, 1f);
		material.SetShaderParameter(SnBlink, 0f);
		return material;
	}

	// Un cuadrado por mota: 4 vértices en su posición con la esquina en UV y su rango en UV2.x (null, 0)
	private static MeshInstance3D NewSprites(string name, List<System.Numerics.Vector3> points, float[] ranks,
		Material material, float size)
	{
		var vertices = new Vector3[points.Count * 4];
		var uvs = new Vector2[points.Count * 4];
		var uv2s = new Vector2[points.Count * 4];
		var indices = new int[points.Count * 6];
		for (int k = 0; k < points.Count; k++)
		{
			var p = new Vector3(points[k].X, points[k].Y, points[k].Z);
			var rank = new Vector2(ranks != null ? ranks[k] : 0f, 0f);
			int v = k * 4;
			for (int c = 0; c < 4; c++)
			{
				vertices[v + c] = p;
				uv2s[v + c] = rank;
			}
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
		arrays[(int)Mesh.ArrayType.TexUV2] = uv2s;
		arrays[(int)Mesh.ArrayType.Index] = indices;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		mesh.SurfaceSetMaterial(0, material);
		MeshInstance3D instance = NewInstance(name, mesh);
		// Los cuadrados se abren en el shader: la caja de la malla, más medio lado
		instance.CustomAabb = mesh.GetAabb().Grow(size);
		return instance;
	}

	private static Vector3 Rgb(Color c) => new(c.R, c.G, c.B);

	private static MeshInstance3D NewInstance(string name, Mesh mesh) => new()
	{
		Name = name,
		Mesh = mesh,
		Layers = Layer,
		CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		GIMode = GeometryInstance3D.GIModeEnum.Disabled
	};

	private static MultiMeshInstance3D NewMultiMesh(string name, MultiMesh mm, Material material) => new()
	{
		Name = name,
		Multimesh = mm,
		MaterialOverride = material,
		Layers = Layer,
		CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		GIMode = GeometryInstance3D.GIModeEnum.Disabled
	};
}
