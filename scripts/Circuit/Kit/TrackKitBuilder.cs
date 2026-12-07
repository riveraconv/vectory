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

	// Lo cargado de una ficha: su manifiesto y las superficies de cada objeto del .glb
	private sealed class Loaded
	{
		public TrackPieceDef Def;
		public KitManifest Manifest;
		public Dictionary<(string Object, string Material), KitSurface> Surfaces;
	}

	public static void Build(Node3D parent, Track track, IReadOnlyList<KitPlacement> placements,
		TrackKitRegistry registry, float chunkLength)
	{
		if (placements.Count == 0)
			return;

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
				AddPoint(parent, track, piece, placement, materials, points++);
				continue;
			}
			if (!bent.TryGetValue(piece.Def.Id, out Dictionary<string, KitMeshData> byMaterial))
				bent[piece.Def.Id] = byMaterial = new Dictionary<string, KitMeshData>();
			BendPlacement(track, piece, placement, byMaterial);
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
					mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, MaterialFor(piece.Def, material, materials));
				}
				parent.AddChild(new MeshInstance3D { Name = $"Kit_{pair.Key}_{chunk.Key}", Mesh = mesh });
			}
		}
	}

	// ---------- Continuas y por tramos ----------

	private static void BendPlacement(Track track, Loaded piece, KitPlacement placement,
		Dictionary<string, KitMeshData> byMaterial)
	{
		KitManifest manifest = piece.Manifest;
		float nominal = manifest.ModuleLength ?? 0f;
		float halfWidth = track.TrackWidth * 0.5f;
		float xScale = TrackBender.AxisScale(halfWidth, manifest.ReferenceHalfWidth, manifest.Margin);
		System.Func<float, FramePoint> frame = track.Frame.At;
		KitManifestObject capIn = manifest.ByRole(KitManifestObject.CapIn);
		KitManifestObject capOut = manifest.ByRole(KitManifestObject.CapOut);

		foreach (float side in Sides(placement.Side))
		{
			if (placement.Kind == KitPieceKind.Continuous)
			{
				KitRun run = TrackKitLayout.Continuous(track.LapLength, nominal);
				BendRun(piece, piece.Def.Object, run, halfWidth, xScale, side, frame, byMaterial);
				continue;
			}
			foreach (TrackSpan span in placement.Spans)
			{
				KitRun run = TrackKitLayout.Span(span, nominal);
				BendRun(piece, piece.Def.Object, run, halfWidth, xScale, side, frame, byMaterial);
				if (capIn != null)
					BendOne(piece, capIn.Name, TrackKitLayout.CapInStart(span, capIn.Length), 1f, halfWidth, xScale, side, frame, byMaterial);
				if (capOut != null)
					BendOne(piece, capOut.Name, TrackKitLayout.CapOutStart(span), 1f, halfWidth, xScale, side, frame, byMaterial);
			}
		}
	}

	private static float[] Sides(KitSide side) => side switch
	{
		KitSide.Right => new[] { 1f },
		KitSide.Left => new[] { -1f },
		_ => new[] { 1f, -1f }
	};

	private static void BendRun(Loaded piece, string obj, KitRun run, float halfWidth, float xScale, float side,
		System.Func<float, FramePoint> frame, Dictionary<string, KitMeshData> byMaterial)
	{
		for (int k = 0; k < run.Count; k++)
			BendOne(piece, obj, run.ModuleStart(k), run.Scale, halfWidth, xScale, side, frame, byMaterial);
	}

	private static void BendOne(Loaded piece, string obj, float s0, float zScale, float halfWidth, float xScale,
		float side, System.Func<float, FramePoint> frame, Dictionary<string, KitMeshData> byMaterial)
	{
		foreach (KeyValuePair<(string Object, string Material), KitSurface> s in piece.Surfaces)
		{
			if (s.Key.Object != obj)
				continue;
			if (!byMaterial.TryGetValue(s.Key.Material, out KitMeshData data))
				byMaterial[s.Key.Material] = data = new KitMeshData();
			KitAnchor anchor = piece.Manifest.AnchorOf(s.Key.Material);
			TrackBender.Bend(s.Value, KitBend.Kit(s0, zScale, anchor, halfWidth, xScale, side), frame, data);
		}
	}

	// ---------- Puntuales ----------

	private static void AddPoint(Node3D parent, Track track, Loaded piece, KitPlacement placement,
		Dictionary<string, Material> materials, int index)
	{
		var mesh = new ArrayMesh();
		foreach (KeyValuePair<(string Object, string Material), KitSurface> s in piece.Surfaces)
		{
			if (s.Key.Object != piece.Def.Object)
				continue;
			// Reflejada una vez: así se coloca con una rotación sin reflejo (TrackBender.PointFrame)
			KitSurface m = s.Value.MirrorX();
			var data = new KitMeshData();
			for (int i = 0; i < m.Positions.Length; i++)
			{
				data.Positions.Add(m.Positions[i]);
				data.Normals.Add(i < m.Normals.Length ? m.Normals[i] : NVec3.UnitY);
				data.Uvs.Add(i < m.Uvs.Length ? m.Uvs[i] : NVec2.Zero);
				data.Uvs2.Add(new NVec2(placement.At, placement.Lateral));
				data.Colors.Add(i < m.Colors.Length ? m.Colors[i] : NVec4.Zero);
				data.S.Add(placement.At);
			}
			data.Indices.AddRange(m.Indices);
			mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, WithTangents(Arrays(data)));
			mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, MaterialFor(piece.Def, s.Key.Material, materials));
		}
		if (mesh.GetSurfaceCount() == 0)
			return;

		FramePoint f = track.Frame.At(placement.At);
		TrackBender.PointFrame(f, placement.Lateral, placement.Height, placement.Vertical, out NVec3 origin,
			out NVec3 x, out NVec3 y, out NVec3 z);
		parent.AddChild(new MeshInstance3D
		{
			Name = $"Kit_{piece.Def.Id}_point{index}",
			Mesh = mesh,
			Transform = new Transform3D(new Basis(G(x), G(y), G(z)), G(origin))
		});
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
	private static Godot.Collections.Array WithTangents(Godot.Collections.Array arrays)
	{
		var st = new SurfaceTool();
		st.CreateFromArrays(arrays);
		st.GenerateTangents();
		return st.CommitToArrays();
	}

	private static Material MaterialFor(TrackPieceDef def, string name, Dictionary<string, Material> cache)
	{
		if (def.Materials != null && def.Materials.TryGetValue(name, out Material own) && own != null)
			return own;
		if (cache.TryGetValue(name, out Material hit))
			return hit;
		var m = new ShaderMaterial { Shader = GD.Load<Shader>(ProvisionalShaderPath), ResourceName = name };
		m.SetShaderParameter(SnSurfaceColor, Rgb(Palette.KitProvisionalSurface));
		m.SetShaderParameter(SnLightColor, Rgb(Palette.KitProvisionalLight));
		return cache[name] = m;
	}

	private static Vector3 Rgb(Color c) => new(c.R, c.G, c.B);
}
