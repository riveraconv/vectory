using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vectory.Circuit;

// Una superficie de una pieza: su material y sus triángulos
public sealed class TunnelManifestSurface
{
	[JsonPropertyName("material")] public string Material { get; set; } = "";
	[JsonPropertyName("triangles")] public int Triangles { get; set; }
}

public sealed class TunnelManifestBox
{
	[JsonPropertyName("min")] public float[] Min { get; set; } = System.Array.Empty<float>();
	[JsonPropertyName("max")] public float[] Max { get; set; } = System.Array.Empty<float>();
}

public sealed class TunnelManifestPiece
{
	[JsonPropertyName("name")] public string Name { get; set; } = "";
	[JsonPropertyName("triangles")] public int Triangles { get; set; }
	[JsonPropertyName("surfaces")] public List<TunnelManifestSurface> Surfaces { get; set; } = new();
	[JsonPropertyName("box")] public TunnelManifestBox Box { get; set; } = new();
}

// Manifiesto del túnel de paneles (assets/tunnels/tunnel_panels.manifest.json, spec docs/circuito-tunel.md, 3.6),
// lo que escribe art/blender/tunnel_panels.py. Puro.
public sealed class TunnelManifest
{
	public const string ModulePiece = "TunnelModule";
	public const string MouthInPiece = "TunnelMouthIn";
	public const string MouthOutPiece = "TunnelMouthOut";
	public static readonly string[] PieceNames = { ModulePiece, MouthInPiece, MouthOutPiece };
	public static readonly string[] MaterialNames =
		{ "M_TunnelShell", "M_TunnelSeam", "M_TunnelStrip", "M_TunnelOuter", "M_TunnelFrame", "M_TunnelEdge" };

	[JsonPropertyName("blender")] public string Blender { get; set; } = "";
	[JsonPropertyName("exported")] public string Exported { get; set; } = "";
	[JsonPropertyName("width")] public float Width { get; set; }
	[JsonPropertyName("height")] public float Height { get; set; }
	[JsonPropertyName("perimeter")] public float Perimeter { get; set; }
	[JsonPropertyName("profilePoints")] public int ProfilePoints { get; set; }
	[JsonPropertyName("moduleLength")] public float ModuleLength { get; set; }
	[JsonPropertyName("mouthLength")] public float MouthLength { get; set; }
	[JsonPropertyName("materials")] public List<string> Materials { get; set; } = new();
	[JsonPropertyName("pieces")] public List<TunnelManifestPiece> Pieces { get; set; } = new();

	// Null si el texto no se puede leer
	public static TunnelManifest Parse(string json)
	{
		try
		{
			return JsonSerializer.Deserialize<TunnelManifest>(json);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public TunnelManifestPiece Piece(string name) => Pieces.FirstOrDefault(p => p.Name == name);

	// Lo que falta del contrato con Godot (piezas y materiales); vacío si está todo
	public List<string> Missing()
	{
		var missing = new List<string>();
		foreach (string name in PieceNames)
		{
			if (Piece(name) == null)
				missing.Add(name);
		}
		foreach (string material in MaterialNames)
		{
			if (!Materials.Contains(material))
				missing.Add(material);
		}
		return missing;
	}
}
