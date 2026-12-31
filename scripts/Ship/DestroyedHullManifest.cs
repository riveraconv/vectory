using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vectory.Ship;

// Qué es cada malla de un casco roto: de ello sale su shader. Skin, Livery, Decal y Overlay llevan los agujeros
public enum DestroyedPieceKind
{
	Unknown,
	Skin,       // chapa exterior
	Part,       // mecánica
	Glass,
	Lights,     // apagadas
	Livery,     // librea sólida
	Decal,      // calcas, con transparencia
	Overlay,    // capas sobre la chapa (antideslizante)
	Skeleton,   // rejilla bajo la chapa
	Guts        // tripas
}

// Una malla del casco roto: su material se llama como el del casco sano, o M_Wreck… si es propio
public sealed class DestroyedHullMesh
{
	[JsonPropertyName("name")] public string Name { get; set; } = "";
	[JsonPropertyName("material")] public string Material { get; set; } = "";
	[JsonPropertyName("kind")] public string KindName { get; set; } = "";
	[JsonPropertyName("triangles")] public int Triangles { get; set; }

	public DestroyedPieceKind Kind => Enum.TryParse(KindName, true, out DestroyedPieceKind kind) && Enum.IsDefined(kind)
		? kind : DestroyedPieceKind.Unknown;

	// Su material viene en el .glb roto: no sale del casco sano
	public bool HasOwnMaterial => Material.StartsWith(DestroyedHullManifest.OwnMaterialPrefix, StringComparison.Ordinal);
}

// Lo que el script de Blender apunta de un casco roto (spec docs/naves-13-destruccion.md, 4.3). Lógica pura.
public sealed class DestroyedHullManifest
{
	public const string OwnMaterialPrefix = "M_Wreck";

	[JsonPropertyName("root")] public string Root { get; set; } = "";
	[JsonPropertyName("triangles")] public int Triangles { get; set; }
	[JsonPropertyName("meshes")] public List<DestroyedHullMesh> Meshes { get; set; } = new();
	[JsonPropertyName("fire")] public List<float[]> FireRaw { get; set; } = new();
	[JsonPropertyName("extremes")] public List<float[]> ExtremesRaw { get; set; } = new();

	// Mallas que dependen de la pintura: solo se ven con librea o marcas (franjas, filetes, calcas y avisos)...
	[JsonPropertyName("stripes")] public List<string> Stripes { get; set; } = new();
	[JsonPropertyName("pins")] public List<string> Pins { get; set; } = new();
	[JsonPropertyName("decals")] public List<string> Decals { get; set; } = new();
	[JsonPropertyName("hazards")] public List<string> Hazards { get; set; } = new();
	// ...o cambian de material con ellas (puntas de BLADE y bordes del canard de HAMMER)
	[JsonPropertyName("tips")] public List<string> Tips { get; set; } = new();
	[JsonPropertyName("leadingEdges")] public List<string> LeadingEdges { get; set; } = new();

	// Focos del fuego y puntos extremos, en los ejes de la nave y ya doblados
	[JsonIgnore] public IReadOnlyList<Vector3> Fire => Points(FireRaw);
	[JsonIgnore] public IReadOnlyList<Vector3> Extremes => Points(ExtremesRaw);

	// Null si el texto no se puede leer
	public static DestroyedHullManifest Parse(string json)
	{
		try
		{
			var manifest = JsonSerializer.Deserialize<DestroyedHullManifest>(json);
			return manifest?.Meshes == null ? null : manifest;
		}
		catch (JsonException)
		{
			return null;
		}
	}

	public bool NeedsLivery(string mesh) =>
		Stripes.Contains(mesh) || Pins.Contains(mesh) || Decals.Contains(mesh) || Hazards.Contains(mesh);

	// La pieza del casco sano de la que sale el material de una malla; null si sale por el nombre del material. healthy: las
	// piezas del casco sano (sus calcas pueden ir partidas en izquierda y derecha, con el mismo dibujo)
	public string SourcePiece(string mesh, HullManifest healthy)
	{
		if (Tips.Contains(mesh))
			return healthy.Tips.FirstOrDefault();
		if (LeadingEdges.Contains(mesh))
			return healthy.LeadingEdges.Pieces.FirstOrDefault();
		if (!Decals.Contains(mesh))
			return null;
		return healthy.Decals.FirstOrDefault(d => d == mesh) ?? healthy.Decals.FirstOrDefault(d => d == mesh + "_L");
	}

	private static IReadOnlyList<Vector3> Points(List<float[]> raw) =>
		raw.Where(p => p is { Length: 3 }).Select(p => new Vector3(p[0], p[1], p[2])).ToList();
}
