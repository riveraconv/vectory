using System.Collections.Generic;
using Godot;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Postes de luz de un circuito (spec docs/circuito-postes.md, 4.5 y 7), hijo de Track: los del tipo elegido, con
// MultiMesh por lado y trozo de ChunkLength m de s, uno para el poste y otro para su base; y con BuildPaint, su luz
// pintada (6.1, una malla con todos los charcos) y sus haces (6.2, un MultiMesh de conos por trozo). Se monta una vez; nada
// por frame: el paso de luz pintada a real lo hace post_pool con la s de tu nave. El reparto y la colocación salen de
// LightPostLayout; los charcos y los conos, de LightPostPaint.
public partial class LightPosts : Node3D
{
	// Capa propia de los postes (la alumbran sus focos, LightPostPool), además de la de las luces reales y las sondas (TrackKitBuilder.RealLitLayer): no
	// comparten la 1 ni la 2 con el resto del kit para poder quitarlos de la sombra de sus propios focos (5.3)
	public const uint PostLayer = 1u << 15;   // la 16

	public const string PoolShaderPath = "res://shaders/track_kit/post_pool.gdshader";
	public const string BeamShaderPath = "res://shaders/track_kit/post_beam.gdshader";

	private const float ChunkLength = 400f;
	private const int BeamSides = 40;
	// Orden entre los transparentes de prioridad 0: primero los charcos, luego los haces y después todo lo demás (marcas,
	// chispas, humo, llamas), que así los tapa o se suma encima siempre igual. Con prioridad menor que la calima de las
	// toberas (−1) no se verían a través de ella
	private const float PoolSorting = -200000f;
	private const float BeamSorting = -100000f;

	private static readonly StringName SnPostColor = "post_color";
	private static readonly StringName SnStrength = "strength";
	private static readonly StringName SnWindow = "window";
	private static readonly StringName SnCap = "cap";

	private readonly List<GeometryInstance3D> _beams = new();

	// def: la ficha del tipo. False si su pieza no se puede cargar (TrackKitBuilder ya avisa)
	public bool Build(Track track, TrackPieceDef def, PostStyle style, IReadOnlyList<LightPostSpot> spots)
	{
		bool hasBase = !string.IsNullOrEmpty(def.BaseObject);
		// Las mallas de la derecha y la izquierda, primero las del poste. El pórtico cruza la pista: una sola
		var wanted = new List<(string Object, bool Left)> { (def.Object, false) };
		if (style != PostStyle.Gantry)
			wanted.Add((def.Object, true));
		if (hasBase)
		{
			wanted.Add((def.BaseObject, false));
			wanted.Add((def.BaseObject, true));
		}
		ArrayMesh[] meshes = TrackKitBuilder.PointMeshes(track, def, wanted);
		if (meshes == null)
			return false;

		var groups = new SortedDictionary<(int Chunk, bool Left), List<LightPostSpot>>();
		foreach (LightPostSpot spot in spots)
		{
			(int, bool) key = (TrackChunker.ChunkOf(spot.S, track.LapLength, ChunkLength), spot.Side == KitSide.Left);
			if (!groups.TryGetValue(key, out List<LightPostSpot> list))
				groups[key] = list = new List<LightPostSpot>();
			list.Add(spot);
		}

		float halfWidth = track.TrackWidth * 0.5f;
		foreach (KeyValuePair<(int Chunk, bool Left), List<LightPostSpot>> group in groups)
		{
			int mesh = group.Key.Left ? 1 : 0;
			string suffix = $"{group.Key.Chunk}_{(group.Key.Left ? "L" : "R")}";
			AddGroup($"Posts_{suffix}", meshes[mesh], group.Value,
				spot => LightPostLayout.PostFrame(track.Frame.At(spot.S), style, spot.Side, halfWidth));
			if (hasBase)
			{
				AddGroup($"Bases_{suffix}", meshes[mesh + 2], group.Value,
					spot => LightPostLayout.BaseFrame(track.Frame.At(spot.S), spot.Side, halfWidth));
			}
		}
		return true;
	}

	private void AddGroup(string name, ArrayMesh mesh, List<LightPostSpot> spots, System.Func<LightPostSpot, LightPostFrame> frame)
	{
		var transforms = new List<Transform3D>();
		foreach (LightPostSpot spot in spots)
		{
			LightPostFrame f = frame(spot);
			transforms.Add(new Transform3D(new Basis(G(f.X), G(f.Y), G(f.Z)), G(f.Origin)));
		}
		AddChild(new MultiMeshInstance3D { Name = name, Multimesh = Multi(mesh, transforms), Layers = PostLayer | TrackKitBuilder.RealLitLayer });
	}

	private static MultiMesh Multi(ArrayMesh mesh, List<Transform3D> transforms)
	{
		var multi = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = mesh,
			InstanceCount = transforms.Count
		};
		Aabb box = mesh.GetAabb();
		Aabb bounds = default;
		for (int i = 0; i < transforms.Count; i++)
		{
			multi.SetInstanceTransform(i, transforms[i]);
			bounds = i == 0 ? transforms[i] * box : bounds.Merge(transforms[i] * box);
		}
		// La caja de todos, para el descarte por cámara y por la sombra del sol
		multi.CustomAabb = bounds;
		return multi;
	}

	// Luz pintada y haces (6). lights y color: los del manifiesto del tipo; strength: la fuerza del charco; beamCap: el tope
	// de un haz; window: la ventana de las luces reales. Va después de Build
	public void BuildPaint(Track track, string obj, PostStyle style, IReadOnlyList<LightPostSpot> spots,
		IReadOnlyList<KitManifestLight> lights, Color color, float strength, float beamCap, LightPostLightSettings window)
	{
		var settings = new LightPostPaintSettings();
		List<LightPostPoint> points = LightPostPaint.Points(lights, obj, style, spots, track.Frame.At, track.TrackWidth * 0.5f);
		if (points.Count == 0)
			return;

		var pool = new ShaderMaterial { Shader = GD.Load<Shader>(PoolShaderPath) };
		pool.SetShaderParameter(SnPostColor, color);
		pool.SetShaderParameter(SnStrength, strength);
		pool.SetShaderParameter(SnWindow, new Vector4(window.Window.X, window.Window.Y, window.Window.Z, window.Window.W));
		AddPaint(new MeshInstance3D
		{
			Name = "LightPostPools",
			Mesh = PoolMesh(LightPostPaint.PoolMesh(points, style, track.Frame, track.VisualSurface, settings)),
			MaterialOverride = pool
		}, PoolSorting);

		var beam = new ShaderMaterial { Shader = GD.Load<Shader>(BeamShaderPath) };
		beam.SetShaderParameter(SnPostColor, color);
		beam.SetShaderParameter(SnCap, beamCap);
		ArrayMesh cone = ConeMesh();
		var groups = new SortedDictionary<int, List<LightPostBeam>>();
		foreach (LightPostBeam b in LightPostPaint.Beams(points, track.Frame, settings))
		{
			int chunk = TrackChunker.ChunkOf(b.S, track.LapLength, ChunkLength);
			if (!groups.TryGetValue(chunk, out List<LightPostBeam> list))
				groups[chunk] = list = new List<LightPostBeam>();
			list.Add(b);
		}
		foreach (KeyValuePair<int, List<LightPostBeam>> group in groups)
		{
			var transforms = new List<Transform3D>();
			foreach (LightPostBeam b in group.Value)
				transforms.Add(new Transform3D(new Basis(G(b.X), G(b.Y), G(b.Z)), G(b.Origin)));
			var node = new MultiMeshInstance3D { Name = $"Beams_{group.Key}", Multimesh = Multi(cone, transforms), MaterialOverride = beam };
			AddPaint(node, BeamSorting);
			_beams.Add(node);
		}
	}

	// Los haces, solo si la ambientación los lleva (PostBeam > 0). Al montar o con el ajuste en vivo, nunca en carrera
	public void SetBeamsVisible(bool visible)
	{
		foreach (GeometryInstance3D beam in _beams)
			beam.Visible = visible;
	}

	// En la capa de la lluvia, que las sondas de reflejo no ven
	private void AddPaint(GeometryInstance3D node, float sorting)
	{
		node.Layers = RaceWeather.Layer;
		node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
		node.SortingOffset = sorting;
		AddChild(node);
	}

	private static ArrayMesh PoolMesh(LightPostPoolMesh data)
	{
		var vertices = new Vector3[data.Vertices.Count];
		var uv = new Vector2[vertices.Length];
		var uv2 = new Vector2[vertices.Length];
		for (int i = 0; i < vertices.Length; i++)
		{
			vertices[i] = G(data.Vertices[i]);
			uv[i] = new Vector2(data.Uv[i].X, data.Uv[i].Y);
			uv2[i] = new Vector2(data.Uv2[i].X, data.Uv2[i].Y);
		}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = vertices;
		arrays[(int)Mesh.ArrayType.TexUV] = uv;
		arrays[(int)Mesh.ArrayType.TexUV2] = uv2;
		arrays[(int)Mesh.ArrayType.Index] = data.Indices.ToArray();
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		return mesh;
	}

	// Cono abierto unidad: el vértice en el origen y la base, de radio 1, en y = −1. UV.y: 1 arriba, 0 abajo. El vértice se
	// repite por lado, con su normal
	private static ArrayMesh ConeMesh()
	{
		var vertices = new Vector3[(BeamSides + 1) * 2];
		var normals = new Vector3[vertices.Length];
		var uv = new Vector2[vertices.Length];
		var indices = new int[BeamSides * 3];
		for (int i = 0; i <= BeamSides; i++)
		{
			float angle = Mathf.Tau * i / BeamSides;
			var side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
			vertices[i * 2] = Vector3.Zero;
			vertices[i * 2 + 1] = side + Vector3.Down;
			normals[i * 2] = normals[i * 2 + 1] = (side + Vector3.Up).Normalized();
			uv[i * 2] = new Vector2(0f, 1f);
			uv[i * 2 + 1] = Vector2.Zero;
			if (i == BeamSides)
				break;
			indices[i * 3] = i * 2;
			indices[i * 3 + 1] = i * 2 + 1;
			indices[i * 3 + 2] = i * 2 + 3;
		}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = vertices;
		arrays[(int)Mesh.ArrayType.Normal] = normals;
		arrays[(int)Mesh.ArrayType.TexUV] = uv;
		arrays[(int)Mesh.ArrayType.Index] = indices;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		return mesh;
	}

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);
}
