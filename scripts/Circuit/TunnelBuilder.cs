using System.Collections.Generic;
using Godot;
using Vectory.Core;
using NVec2 = System.Numerics.Vector2;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Túneles de paneles (spec docs/circuito-tunel.md, 4): carga las piezas del .glb de Blender, saca sus superficies por
// material, las dobla con TunnelBender por el marco de la pista y monta una ArrayMesh por túnel y material con el
// sombreado de tunnel_panels.gdshader. Sin reglas: el reparto es TunnelData y el doblado, TunnelBender. Lo llama
// TrackElements al montar el circuito; nada por frame salvo el tiempo de los materiales.
public static class TunnelBuilder
{
	private const string ScenePath = "res://assets/tunnels/tunnel_panels.glb";
	private const string ManifestPath = "res://assets/tunnels/tunnel_panels.manifest.json";
	private const string ShaderPath = "res://assets/tunnels/tunnel_panels.gdshader";

	private static readonly StringName SnKind = "kind";
	private static readonly StringName SnPerimeter = "perimeter";
	private static readonly StringName SnModuleLen = "module_len";
	private static readonly StringName SnBeatSpeed = "beat_speed";
	private static readonly StringName SnBeatFrequency = "beat_frequency";
	private static readonly StringName SnTubeGlow = "tube_glow";
	private static readonly StringName SnStripMax = "strip_max";
	private static readonly StringName SnCyan = "cyan_color";
	private static readonly StringName SnBlue = "blue_color";
	private static readonly StringName SnWhite = "white_color";
	private static readonly StringName SnEdge = "edge_color";
	private static readonly StringName SnShell = "shell_color";
	private static readonly StringName SnFrame = "frame_color";
	private static readonly StringName SnOuter = "outer_color";
	public static readonly StringName SnTime = "time";

	// kind del shader de cada material (las constantes KIND_* de tunnel_panels.gdshader)
	private static readonly Dictionary<string, int> Kinds = new()
	{
		{ "M_TunnelShell", 0 },
		{ "M_TunnelStrip", 1 },
		{ "M_TunnelSeam", 2 },
		{ "M_TunnelEdge", 3 },
		{ "M_TunnelOuter", 4 },
		{ "M_TunnelFrame", 5 }
	};

	// Monta los túneles del Track como hijos de "parent". Devuelve sus materiales, para pasarles el tiempo cada frame;
	// vacío si no hay túneles o si faltan las piezas (con error en consola)
	public static List<ShaderMaterial> Build(Node3D parent, Track track)
	{
		var materials = new List<ShaderMaterial>();
		if (track.Tunnels.Count == 0)
			return materials;

		TunnelManifest manifest = TunnelManifest.Parse(FileAccess.GetFileAsString(ManifestPath) ?? "");
		if (manifest == null)
		{
			GD.PushError($"Tunnels: cannot read {ManifestPath}; tunnels not built");
			return materials;
		}
		List<string> missing = manifest.Missing();
		Dictionary<(string Piece, string Material), TunnelSurface> surfaces = LoadSurfaces();
		foreach (string piece in TunnelManifest.PieceNames)
		{
			TunnelManifestPiece entry = manifest.Piece(piece);
			if (entry == null)
				continue;
			foreach (TunnelManifestSurface s in entry.Surfaces)
			{
				if (!surfaces.ContainsKey((piece, s.Material)))
					missing.Add($"{piece}/{s.Material}");
			}
		}
		if (missing.Count > 0)
		{
			GD.PushError($"Tunnels: missing in {ScenePath}: {string.Join(", ", missing)}; tunnels not built");
			return materials;
		}

		var shader = GD.Load<Shader>(ShaderPath);
		float xScale = TunnelData.LateralScale(track.TrackWidth * 0.5f);
		TrackFrame frame = track.Frame;
		System.Func<float, FramePoint> sampler = frame.At;

		for (int t = 0; t < track.Tunnels.Count; t++)
		{
			TunnelLayout layout = TunnelData.Layout(track.Tunnels[t]);
			foreach (KeyValuePair<string, int> kind in Kinds)
			{
				surfaces.TryGetValue((TunnelManifest.ModulePiece, kind.Key), out TunnelSurface module);
				surfaces.TryGetValue((TunnelManifest.MouthInPiece, kind.Key), out TunnelSurface mouthIn);
				surfaces.TryGetValue((TunnelManifest.MouthOutPiece, kind.Key), out TunnelSurface mouthOut);
				var data = new TunnelMeshData();
				TunnelBender.BendTunnel(layout, xScale, module, mouthIn, mouthOut, sampler, data);
				if (data.Indices.Count == 0)
					continue;

				ShaderMaterial material = Material(shader, kind.Value, manifest.Perimeter, layout.ModuleLength, track);
				materials.Add(material);
				// En trozos de s (spec docs/circuito-kit-base.md, 2.4), cada uno con su caja, para que Godot descarte
				// lo que no se ve. Todos con el mismo material: el tiempo se pasa una vez
				foreach (KitChunk chunk in TrackChunker.Split(data, track.LapLength, track.KitChunkLength))
				{
					var mesh = new ArrayMesh();
					mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, Arrays(chunk.Mesh));
					mesh.SurfaceSetMaterial(0, material);
					parent.AddChild(new MeshInstance3D
					{
						Name = $"Tunnel{t}_{kind.Key}_{chunk.Index}",
						Mesh = mesh,
						CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
					});
				}
			}
		}
		return materials;
	}

	private static ShaderMaterial Material(Shader shader, int kind, float perimeter, float moduleLength, Track track)
	{
		var m = new ShaderMaterial { Shader = shader };
		m.SetShaderParameter(SnKind, kind);
		m.SetShaderParameter(SnPerimeter, perimeter);
		m.SetShaderParameter(SnModuleLen, moduleLength);
		m.SetShaderParameter(SnBeatSpeed, track.TunnelBeatSpeed);
		m.SetShaderParameter(SnBeatFrequency, track.TunnelBeatFrequency);
		m.SetShaderParameter(SnTubeGlow, track.TunnelGlow);
		m.SetShaderParameter(SnStripMax, track.TunnelStripMax);
		m.SetShaderParameter(SnCyan, Rgb(Palette.TunnelCyan));
		m.SetShaderParameter(SnBlue, Rgb(Palette.TunnelBlue));
		m.SetShaderParameter(SnWhite, Rgb(Palette.TunnelWhite));
		m.SetShaderParameter(SnEdge, Rgb(Palette.TunnelEdge));
		m.SetShaderParameter(SnShell, Rgb(Palette.TunnelShell));
		m.SetShaderParameter(SnFrame, Rgb(Palette.TunnelFrame));
		m.SetShaderParameter(SnOuter, Rgb(Palette.TunnelOuter));
		return m;
	}

	private static Vector3 Rgb(Color c) => new(c.R, c.G, c.B);

	// Superficies de las piezas del .glb, con la transformación de sus nodos (la raíz va girada +90° en X): así quedan
	// en las coordenadas de la maqueta
	private static Dictionary<(string, string), TunnelSurface> LoadSurfaces()
	{
		var result = new Dictionary<(string, string), TunnelSurface>();
		var scene = GD.Load<PackedScene>(ScenePath);
		if (scene == null)
			return result;
		Node root = scene.Instantiate();
		Collect(root, Transform3D.Identity, result);
		root.Free();
		return result;
	}

	private static void Collect(Node node, Transform3D parent, Dictionary<(string, string), TunnelSurface> result)
	{
		Transform3D xf = node is Node3D n3 ? parent * n3.Transform : parent;
		if (node is MeshInstance3D instance && instance.Mesh != null)
		{
			Mesh mesh = instance.Mesh;
			string piece = instance.Name;
			for (int i = 0; i < mesh.GetSurfaceCount(); i++)
			{
				string material = mesh.SurfaceGetMaterial(i)?.ResourceName ?? "";
				result[(piece, material)] = Surface(mesh.SurfaceGetArrays(i), xf);
			}
		}
		foreach (Node child in node.GetChildren())
			Collect(child, xf, result);
	}

	private static TunnelSurface Surface(Godot.Collections.Array arrays, Transform3D xf)
	{
		Vector3[] vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		Vector3[] normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
		Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
		Variant index = arrays[(int)Mesh.ArrayType.Index];
		int[] indices = index.VariantType == Variant.Type.Nil ? null : index.AsInt32Array();

		var s = new TunnelSurface
		{
			Positions = new NVec3[vertices.Length],
			Normals = new NVec3[normals.Length],
			Uvs = new NVec2[uvs.Length]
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
		if (indices == null)
		{
			indices = new int[vertices.Length];
			for (int i = 0; i < indices.Length; i++)
				indices[i] = i;
		}
		s.Indices = indices;
		return s;
	}

	private static Godot.Collections.Array Arrays(KitMeshData data)
	{
		int count = data.Positions.Count;
		var positions = new Vector3[count];
		var normals = new Vector3[count];
		var uvs = new Vector2[count];
		var uvs2 = new Vector2[count];
		for (int i = 0; i < count; i++)
		{
			NVec3 p = data.Positions[i];
			NVec3 n = data.Normals[i];
			positions[i] = new Vector3(p.X, p.Y, p.Z);
			normals[i] = new Vector3(n.X, n.Y, n.Z);
			uvs[i] = new Vector2(data.Uvs[i].X, data.Uvs[i].Y);
			uvs2[i] = new Vector2(data.Uvs2[i].X, data.Uvs2[i].Y);
		}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = positions;
		arrays[(int)Mesh.ArrayType.Normal] = normals;
		arrays[(int)Mesh.ArrayType.TexUV] = uvs;
		arrays[(int)Mesh.ArrayType.TexUV2] = uvs2;
		arrays[(int)Mesh.ArrayType.Index] = data.Indices.ToArray();
		return arrays;
	}
}
