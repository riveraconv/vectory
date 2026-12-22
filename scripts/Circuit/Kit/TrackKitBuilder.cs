using System.Collections.Generic;
using Godot;
using Vectory.Core;
using NVec2 = System.Numerics.Vector2;
using NVec3 = System.Numerics.Vector3;
using NVec4 = System.Numerics.Vector4;

namespace Vectory.Circuit;

// Monta las piezas del kit de circuito colocadas en un Track (spec docs/circuito-kit-base.md, 2 y 7): carga el .glb de
// cada ficha, saca sus superficies por material, las dobla con TrackBender (continuas y por tramos, con el reparto de
// TrackKitLayout) y las corta con TrackChunker en trozos de s, una ArrayMesh por trozo con una superficie por material.
// Las puntuales van enteras, con el marco en su s. Sin reglas: todo eso es lógica pura. Lo llama Track al montar el
// circuito; nada por frame.
public static class TrackKitBuilder
{
	private const string ProvisionalShaderPath = "res://shaders/track_kit/kit_provisional.gdshader";

	private static readonly StringName SnSurfaceColor = "surface_color";
	private static readonly StringName SnLightColor = "light_color";
	private static readonly StringName SnCrestColor = "crest_color";
	private static readonly StringName SnPattern = "pattern";
	private static readonly StringName SnBeatSpeed = "beat_speed";
	private static readonly StringName SnBeatFrequency = "beat_frequency";

	// Lo cargado de una ficha: su manifiesto y las superficies de cada objeto del .glb
	private sealed class Loaded
	{
		public TrackPieceDef Def;
		public KitManifest Manifest;
		public Dictionary<(string Object, string Material), KitSurface> Surfaces;
	}

	// Las piezas van en la capa 1 (la de las luces del kit y las sondas de reflejo) y en la de pista, la que iluminan las
	// luces de las naves (spec circuito-suelo-pianos-barrera, 8.6)
	public const uint KitLayers = 1u | Vectory.Ship.ShipWorldLights.TrackLightLayer;
	// Capa que iluminan las luces reales de la barrera (TrackLightPool). La llevan todas las piezas menos las de
	// TrackPieceDef.PaintedLightsOnly (la barrera: sus luces, solo pintadas, alargadas en horizontal)
	public const uint RealLitLayer = 1u << 12;

	private static uint LayersOf(TrackPieceDef def) => def != null && def.PaintedLightsOnly ? KitLayers : KitLayers | RealLitLayer;

	// Devuelve los puntos de luz (L_*) de las piezas colocadas, ya en el mundo, para TrackLightPool, y en row la fila de
	// luces de la primera pieza continua que las lleva (la barrera), para el brillo pintado de los shaders. Los de las
	// piezas con TrackPieceDef.TunnelLights (el túnel, spec circuito-tunel-wipeout 5.3) van aparte, en tunnelLights
	public static List<KitLightPoint> Build(Node3D parent, Track track, IReadOnlyList<KitPlacement> placements,
		TrackKitRegistry registry, float chunkLength, out KitLightRow row, out List<KitLightPoint> tunnelLights)
	{
		var lights = new List<KitLightPoint>();
		tunnelLights = new List<KitLightPoint>();
		row = default;
		if (placements.Count == 0)
			return lights;

		var loaded = new Dictionary<string, Loaded>();
		var materials = new Dictionary<string, Material>();
		// Lo doblado de todas las colocaciones, por ficha y material, antes de cortarlo en trozos
		var bent = new Dictionary<string, Dictionary<string, KitMeshData>>();
		int points = 0;

		foreach (KitPlacement placement in placements)
		{
			Loaded piece = Load(registry.Find(placement.PieceId), loaded);
			if (piece == null)
				continue;
			if (placement.Kind == KitPieceKind.Point)
			{
				AddPoint(parent, track, piece, placement, materials, points++, lights);
				continue;
			}
			if (!bent.TryGetValue(piece.Def.Id, out Dictionary<string, KitMeshData> byMaterial))
				bent[piece.Def.Id] = byMaterial = new Dictionary<string, KitMeshData>();
			BendPlacement(track, piece, placement, byMaterial, piece.Def.TunnelLights ? tunnelLights : lights);
			if (!row.IsValid && placement.Kind == KitPieceKind.Continuous)
				row = LightRow(track, piece);
		}

		foreach (KeyValuePair<string, Dictionary<string, KitMeshData>> pair in bent)
		{
			Loaded piece = loaded[pair.Key];
			// Trozo → (material, malla)
			var chunks = new SortedDictionary<int, List<(string Material, KitMeshData Mesh)>>();
			foreach (KeyValuePair<string, KitMeshData> m in pair.Value)
			{
				foreach (KitChunk chunk in TrackChunker.Split(m.Value, track.LapLength, chunkLength))
				{
					if (!chunks.TryGetValue(chunk.Index, out List<(string, KitMeshData)> list))
						chunks[chunk.Index] = list = new List<(string, KitMeshData)>();
					list.Add((m.Key, chunk.Mesh));
				}
			}
			foreach (KeyValuePair<int, List<(string Material, KitMeshData Mesh)>> chunk in chunks)
			{
				var mesh = new ArrayMesh();
				foreach ((string material, KitMeshData data) in chunk.Value)
				{
					mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, WithTangents(Arrays(data)));
					mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, MaterialFor(piece.Def, material, materials, track));
				}
				parent.AddChild(new MeshInstance3D { Name = $"Kit_{pair.Key}_{chunk.Key}", Mesh = mesh, Layers = LayersOf(piece.Def) });
			}
		}
		return lights;
	}

	// ---------- Continuas y por tramos ----------

	// La fila de una pieza continua con un punto de luz: cada "every" módulos, en su z escalada
	private static KitLightRow LightRow(Track track, Loaded piece)
	{
		foreach (KitManifestLight l in piece.Manifest.Lights)
		{
			if (l.Object != piece.Def.Object || l.Position.Length < 3)
				continue;
			KitRun run = TrackKitLayout.Continuous(track.LapLength, piece.Manifest.ModuleLength ?? 0f);
			int every = System.Math.Max(1, l.Every);
			return new KitLightRow(every * run.ModuleLength, run.Start + l.Position[2] * run.Scale,
				(run.Count + every - 1) / every);
		}
		return default;
	}

	private static void BendPlacement(Track track, Loaded piece, KitPlacement placement,
		Dictionary<string, KitMeshData> byMaterial, List<KitLightPoint> lights)
	{
		KitManifest manifest = piece.Manifest;
		float nominal = manifest.ModuleLength ?? 0f;
		float halfWidth = track.TrackWidth * 0.5f;
		float xScale = TrackBender.AxisScale(halfWidth, manifest.ReferenceHalfWidth, manifest.Margin);
		System.Func<float, FramePoint> frame = track.Frame.At;
		KitManifestObject capIn = manifest.ByRole(KitManifestObject.CapIn);
		KitManifestObject capOut = manifest.ByRole(KitManifestObject.CapOut);

		// Sección entera (el túnel): las dos mitades ya están en el .glb, se dobla una vez como lado derecho
		foreach (float side in manifest.IsWholeSection ? RightOnly : Sides(placement.Side))
		{
			if (placement.Kind == KitPieceKind.Continuous)
			{
				KitRun run = TrackKitLayout.Continuous(track.LapLength, nominal);
				BendRun(track, piece, piece.Def.Object, run, halfWidth, xScale, side, frame, byMaterial, lights);
				continue;
			}
			foreach (TrackSpan span in placement.Spans)
			{
				KitRun run = TrackKitLayout.Span(span, nominal);
				BendRun(track, piece, piece.Def.Object, run, halfWidth, xScale, side, frame, byMaterial, lights);
				if (capIn != null)
					BendOne(track, piece, capIn.Name, TrackKitLayout.CapInStart(span, capIn.Length), 1f, 0, halfWidth, xScale, side, frame, byMaterial, lights);
				if (capOut != null)
					BendOne(track, piece, capOut.Name, TrackKitLayout.CapOutStart(span), 1f, 0, halfWidth, xScale, side, frame, byMaterial, lights);
			}
		}
	}

	private static readonly float[] RightOnly = { 1f };
	private static readonly List<KitManifestLight> NoLights = new();

	private static float[] Sides(KitSide side) => side switch
	{
		KitSide.Right => new[] { 1f },
		KitSide.Left => new[] { -1f },
		_ => new[] { 1f, -1f }
	};

	private static void BendRun(Track track, Loaded piece, string obj, KitRun run, float halfWidth, float xScale, float side,
		System.Func<float, FramePoint> frame, Dictionary<string, KitMeshData> byMaterial, List<KitLightPoint> lights)
	{
		for (int k = 0; k < run.Count; k++)
			BendOne(track, piece, obj, run.ModuleStart(k), run.Scale, k, halfWidth, xScale, side, frame, byMaterial, lights);
	}

	// module: el número del módulo en su tramo (los puntos de luz con every = n solo van en uno de cada n)
	private static void BendOne(Track track, Loaded piece, string obj, float s0, float zScale, int module, float halfWidth,
		float xScale, float side, System.Func<float, FramePoint> frame, Dictionary<string, KitMeshData> byMaterial,
		List<KitLightPoint> lights)
	{
		// Sus luces, con el mismo doblado que sus vértices y el anclaje de la pieza; su lado, el de su x ya doblada (en una
		// sección entera cada mitad tiene el suyo). Sin RealLights ni TunnelLights, ninguna
		foreach (KitManifestLight l in piece.Def.RealLights || piece.Def.TunnelLights ? piece.Manifest.Lights : NoLights)
		{
			if (l.Object != obj || l.Position.Length < 3 || module % System.Math.Max(1, l.Every) != 0)
				continue;
			var local = new NVec3(l.Position[0], l.Position[1], l.Position[2]);
			KitBend lb = KitBend.Kit(s0, zScale, piece.Manifest.AnchorOf(null), halfWidth, xScale, side);
			NVec3 world = TrackBender.BendPoint(local, lb, frame, out float ls);
			lights.Add(new KitLightPoint(world, ls, l.Energy, l.Range, l.Color, TrackBender.LightSide(local.X, lb)));
		}
		foreach (KeyValuePair<(string Object, string Material), KitSurface> s in piece.Surfaces)
		{
			if (s.Key.Object != obj)
				continue;
			if (!byMaterial.TryGetValue(s.Key.Material, out KitMeshData data))
				byMaterial[s.Key.Material] = data = new KitMeshData();
			KitAnchor anchor = piece.Manifest.AnchorOf(s.Key.Material);
			int first = data.Positions.Count;
			TrackBender.Bend(s.Value, KitBend.Kit(s0, zScale, anchor, halfWidth, xScale, side), frame, data);
			// Tramo de cresta (spec circuito-suelo-pianos-barrera, 4.4): en la máscara A del material que lo lleva
			if (s.Key.Material == piece.Def.CrestMaterial && track.CrestWarnings.Count > 0)
			{
				for (int i = first; i < data.Positions.Count; i++)
				{
					NVec4 c = data.Colors[i];
					float w = CrestStripe.Weight(data.S[i], track.CrestWarnings, track.LapLength, track.CrestBarrierHalfLength,
						track.CrestStripeFade);
					data.Colors[i] = new NVec4(c.X, c.Y, c.Z, w);
				}
			}
		}
	}

	// ---------- Puntuales ----------

	private static void AddPoint(Node3D parent, Track track, Loaded piece, KitPlacement placement,
		Dictionary<string, Material> materials, int index, List<KitLightPoint> lights)
	{
		// Colocada a la izquierda, la pieza va reflejada (+x hacia fuera por la izquierda); a la derecha o en Ambos, como
		// siempre
		bool left = placement.Side == KitSide.Left;
		ArrayMesh mesh = PointMesh(piece, piece.Def.Object, left, new NVec2(placement.At, placement.Lateral), materials, track);
		if (mesh.GetSurfaceCount() == 0)
			return;

		FramePoint f = track.Frame.At(placement.At);
		TrackBender.PointFrame(f, placement.Lateral, placement.Height, placement.Vertical, out NVec3 origin,
			out NVec3 x, out NVec3 y, out NVec3 z);
		parent.AddChild(new MeshInstance3D
		{
			Name = $"Kit_{piece.Def.Id}_point{index}",
			Mesh = mesh,
			Transform = new Transform3D(new Basis(G(x), G(y), G(z)), G(origin)),
			Layers = LayersOf(piece.Def)
		});

		// Sus luces: un punto (px, py, pz) de la pieza sin reflejar queda en origen − x·px + y·py + z·pz (a la izquierda,
		// + x·px)
		if (!piece.Def.RealLights)
			return;
		foreach (KitManifestLight l in piece.Manifest.Lights)
		{
			if (l.Object != piece.Def.Object || l.Position.Length < 3)
				continue;
			NVec3 world = TrackBender.PointLocal(new NVec3(l.Position[0], l.Position[1], l.Position[2]), origin, x, y, z, left);
			lights.Add(new KitLightPoint(world, placement.At, l.Energy, l.Range, l.Color, placement.Lateral >= 0f ? 1 : -1));
		}
	}

	// La malla de un objeto puntual, para colocarla con TrackBender.PointFrame; left: la del lado izquierdo (PointSurface)
	private static ArrayMesh PointMesh(Loaded piece, string obj, bool left, NVec2 uv2, Dictionary<string, Material> materials,
		Track track)
	{
		var mesh = new ArrayMesh();
		foreach (KeyValuePair<(string Object, string Material), KitSurface> s in piece.Surfaces)
		{
			if (s.Key.Object != obj)
				continue;
			// Reflejada una vez: así se coloca con una rotación sin reflejo (TrackBender.PointFrame)
			KitSurface m = TrackBender.PointSurface(s.Value, left);
			var data = new KitMeshData();
			for (int i = 0; i < m.Positions.Length; i++)
			{
				data.Positions.Add(m.Positions[i]);
				data.Normals.Add(i < m.Normals.Length ? m.Normals[i] : NVec3.UnitY);
				data.Uvs.Add(i < m.Uvs.Length ? m.Uvs[i] : NVec2.Zero);
				data.Uvs2.Add(uv2);
				data.Colors.Add(i < m.Colors.Length ? m.Colors[i] : NVec4.Zero);
			}
			data.Indices.AddRange(m.Indices);
			mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, WithTangents(Arrays(data)));
			mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, MaterialFor(piece.Def, s.Key.Material, materials, track));
		}
		return mesh;
	}

	// Mallas de varios objetos de una ficha puntual, para quien las coloca por su cuenta (LightPosts, con MultiMesh): en el
	// orden de wanted, cada una para su lado. Null, con aviso, si la pieza no se puede cargar o le falta un objeto
	public static ArrayMesh[] PointMeshes(Track track, TrackPieceDef def, IReadOnlyList<(string Object, bool Left)> wanted)
	{
		Loaded piece = Load(def, new Dictionary<string, Loaded>());
		if (piece == null)
			return null;
		var materials = new Dictionary<string, Material>();
		var meshes = new ArrayMesh[wanted.Count];
		for (int i = 0; i < meshes.Length; i++)
		{
			meshes[i] = PointMesh(piece, wanted[i].Object, wanted[i].Left, NVec2.Zero, materials, track);
			if (meshes[i].GetSurfaceCount() > 0)
				continue;
			GD.PushWarning($"TrackKit: piece '{def.Id}': object '{wanted[i].Object}' not in {def.Glb}; not placed");
			return null;
		}
		return meshes;
	}

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);

	// ---------- Carga ----------

	private static Loaded Load(TrackPieceDef def, Dictionary<string, Loaded> cache)
	{
		if (def == null)
			return null;
		if (cache.TryGetValue(def.Id, out Loaded hit))
			return hit;
		cache[def.Id] = null;
		// Las piezas con escena propia las monta su nodo (TrackPieceDef.Scene)
		if (def.IsScenePiece)
			return null;

		KitManifest manifest = KitManifest.Parse(FileAccess.GetFileAsString(def.Manifest) ?? "");
		if (manifest == null)
		{
			GD.PushWarning($"TrackKit: piece '{def.Id}': cannot read {def.Manifest}; not placed");
			return null;
		}
		var problems = manifest.Problems();
		KitManifestObject obj = manifest.Object(def.Object);
		if (obj == null)
			problems.Add($"object '{def.Object}' not in the manifest");
		else if ((def.Kind == KitPieceKind.Point) != (obj.Role == KitManifestObject.Point))
			problems.Add($"object '{def.Object}' is a {obj.Role}, the piece is {def.Kind}");
		var surfaces = new Dictionary<(string, string), KitSurface>();
		var scene = GD.Load<PackedScene>(def.Glb);
		if (scene != null)
		{
			Node root = scene.Instantiate();
			Collect(root, Transform3D.Identity, surfaces);
			root.Free();
		}
		if (obj != null)
		{
			foreach (KitManifestSurface s in obj.Surfaces)
			{
				if (!surfaces.ContainsKey((obj.Name, s.Material)))
					problems.Add($"{obj.Name}/{s.Material} not in {def.Glb}");
			}
		}
		if (problems.Count > 0)
		{
			GD.PushWarning($"TrackKit: piece '{def.Id}': {string.Join("; ", problems)}; not placed");
			return null;
		}
		return cache[def.Id] = new Loaded { Def = def, Manifest = manifest, Surfaces = surfaces };
	}

	// Superficies de los objetos del .glb con la transformación de sus nodos (la raíz va girada +90° en X): así quedan
	// en las coordenadas de la pieza
	private static void Collect(Node node, Transform3D parent, Dictionary<(string, string), KitSurface> result)
	{
		Transform3D xf = node is Node3D n3 ? parent * n3.Transform : parent;
		if (node is MeshInstance3D instance && instance.Mesh != null)
		{
			Mesh mesh = instance.Mesh;
			for (int i = 0; i < mesh.GetSurfaceCount(); i++)
			{
				string material = mesh.SurfaceGetMaterial(i)?.ResourceName ?? "";
				result[(instance.Name, material)] = Surface(mesh.SurfaceGetArrays(i), xf);
			}
		}
		foreach (Node child in node.GetChildren())
			Collect(child, xf, result);
	}

	private static KitSurface Surface(Godot.Collections.Array arrays, Transform3D xf)
	{
		Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		Vector3[] normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
		Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
		Variant colorArray = arrays[(int)Mesh.ArrayType.Color];
		Color[] colors = colorArray.VariantType == Variant.Type.Nil ? System.Array.Empty<Color>() : colorArray.AsColorArray();
		Variant index = arrays[(int)Mesh.ArrayType.Index];
		int[] indices = index.VariantType == Variant.Type.Nil ? null : index.AsInt32Array();

		var s = new KitSurface
		{
			Positions = new NVec3[vertices.Length],
			Normals = new NVec3[normals.Length],
			Uvs = new NVec2[uvs.Length],
			Colors = new NVec4[colors.Length]
		};
		for (int i = 0; i < vertices.Length; i++)
		{
			Vector3 p = xf * vertices[i];
			s.Positions[i] = new NVec3(p.X, p.Y, p.Z);
		}
		for (int i = 0; i < normals.Length; i++)
		{
			Vector3 n = (xf.Basis * normals[i]).Normalized();
			s.Normals[i] = new NVec3(n.X, n.Y, n.Z);
		}
		for (int i = 0; i < uvs.Length; i++)
			s.Uvs[i] = new NVec2(uvs[i].X, uvs[i].Y);
		for (int i = 0; i < colors.Length; i++)
			s.Colors[i] = new NVec4(colors[i].R, colors[i].G, colors[i].B, colors[i].A);
		if (indices == null)
		{
			indices = new int[vertices.Length];
			for (int i = 0; i < indices.Length; i++)
				indices[i] = i;
		}
		s.Indices = indices;
		return s;
	}

	// ---------- Mallas y materiales ----------

	private static Godot.Collections.Array Arrays(KitMeshData data)
	{
		int count = data.Positions.Count;
		var positions = new Vector3[count];
		var normals = new Vector3[count];
		var uvs = new Vector2[count];
		var uvs2 = new Vector2[count];
		var colors = new Color[count];
		for (int i = 0; i < count; i++)
		{
			NVec3 p = data.Positions[i];
			NVec3 n = data.Normals[i];
			NVec4 c = data.Colors[i];
			positions[i] = new Vector3(p.X, p.Y, p.Z);
			normals[i] = new Vector3(n.X, n.Y, n.Z);
			uvs[i] = new Vector2(data.Uvs[i].X, data.Uvs[i].Y);
			uvs2[i] = new Vector2(data.Uvs2[i].X, data.Uvs2[i].Y);
			colors[i] = new Color(c.X, c.Y, c.Z, c.W);
		}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = positions;
		arrays[(int)Mesh.ArrayType.Normal] = normals;
		arrays[(int)Mesh.ArrayType.TexUV] = uvs;
		arrays[(int)Mesh.ArrayType.TexUV2] = uvs2;
		arrays[(int)Mesh.ArrayType.Color] = colors;
		arrays[(int)Mesh.ArrayType.Index] = data.Indices.ToArray();
		return arrays;
	}

	// Tangentes tras doblar (2.3), para los mapas de normales de los materiales del kit: las de Godot (MikkTSpace)
	// SurfaceTool pierde la UV2 (la devuelve vacía): de lo que devuelve solo se toman las tangentes, si casan vértice a
	// vértice; lo demás se queda como estaba
	private static Godot.Collections.Array WithTangents(Godot.Collections.Array arrays)
	{
		var st = new SurfaceTool();
		st.CreateFromArrays(arrays);
		st.GenerateTangents();
		Godot.Collections.Array committed = st.CommitToArrays();
		float[] tangents = committed[(int)Mesh.ArrayType.Tangent].AsFloat32Array();
		int vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length;
		if (tangents.Length == vertices * 4)
			arrays[(int)Mesh.ArrayType.Tangent] = tangents;
		else
			GD.PushWarning($"TrackKit: tangents do not match the vertices ({tangents.Length / 4} vs {vertices}); none");
		return arrays;
	}

	private static Material MaterialFor(TrackPieceDef def, string name, Dictionary<string, Material> cache, Track track)
	{
		if (def.Materials != null && def.Materials.TryGetValue(name, out Material own) && own != null)
		{
			ApplyPalette(own);
			ApplyBeat(own, track);
			return own;
		}
		if (cache.TryGetValue(name, out Material hit))
			return hit;
		var m = new ShaderMaterial { Shader = GD.Load<Shader>(ProvisionalShaderPath), ResourceName = name };
		m.SetShaderParameter(SnSurfaceColor, Rgb(Palette.KitProvisionalSurface));
		m.SetShaderParameter(SnLightColor, Rgb(Palette.KitProvisionalLight));
		// En los postes la máscara A va libre, a 1, y no es el tramo de cresta: sus luces se quedan en el color de la luz
		m.SetShaderParameter(SnCrestColor, Rgb(def.AutoPlace == KitAutoPlace.LightPosts ? Palette.KitProvisionalLight : Palette.CrestBarrier));
		return cache[name] = m;
	}

	// Los colores de un material del kit salen de Palette (regla del proyecto): su metadato "palette" dice, por parámetro,
	// el nombre del color. Los vec3 (luces) van tal cual, como las líneas; los vec4 source_color, como Color.
	private static readonly StringName SnPaletteMeta = "palette";
	private static readonly HashSet<ulong> Painted = new();

	private static void ApplyPalette(Material material)
	{
		if (material is not ShaderMaterial sm || sm.Shader == null || !sm.HasMeta(SnPaletteMeta))
			return;
		if (!Painted.Add(sm.GetInstanceId()))
			return;
		var types = new Dictionary<string, Variant.Type>();
		foreach (Godot.Collections.Dictionary u in sm.Shader.GetShaderUniformList())
			types[(string)u["name"]] = (Variant.Type)(int)u["type"];
		var map = sm.GetMeta(SnPaletteMeta).AsGodotDictionary();
		foreach (Variant key in map.Keys)
		{
			string param = (string)key;
			string colorName = (string)map[key];
			if (!Palette.TryGet(colorName, out Color c))
			{
				GD.PushWarning($"TrackKit: material {sm.ResourcePath}: color '{colorName}' not in Palette");
				continue;
			}
			if (!types.TryGetValue(param, out Variant.Type type))
			{
				GD.PushWarning($"TrackKit: material {sm.ResourcePath}: no parameter '{param}'");
				continue;
			}
			if (type == Variant.Type.Vector3)
				sm.SetShaderParameter(param, Rgb(c));
			else
				sm.SetShaderParameter(param, c);
		}
	}

	// El latido del túnel (KitEmissive, patrón 9) con la velocidad y la frecuencia de Track, las mismas que usan sus luces
	// reales (TunnelLightLayout): así van a la par
	private static void ApplyBeat(Material material, Track track)
	{
		if (material is not ShaderMaterial sm || track == null)
			return;
		Variant pattern = sm.GetShaderParameter(SnPattern);
		if (pattern.VariantType != Variant.Type.Int || (int)pattern != TunnelLightPatterns.BeatPattern)
			return;
		sm.SetShaderParameter(SnBeatSpeed, track.TunnelBeatSpeed);
		sm.SetShaderParameter(SnBeatFrequency, track.TunnelBeatFrequency);
	}

	private static Vector3 Rgb(Color c) => new(c.R, c.G, c.B);
}
