using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Vectory.Circuit;

public sealed class KitManifestSurface
{
	[JsonPropertyName("material")] public string Material { get; set; } = "";
	[JsonPropertyName("triangles")] public int Triangles { get; set; }
}

public sealed class KitManifestBox
{
	[JsonPropertyName("min")] public float[] Min { get; set; } = System.Array.Empty<float>();
	[JsonPropertyName("max")] public float[] Max { get; set; } = System.Array.Empty<float>();
}

// Un objeto del .glb: su papel (module, capIn, capOut, point), su tipo y sus superficies
public sealed class KitManifestObject
{
	public const string Module = "module";
	public const string CapIn = "capIn";
	public const string CapOut = "capOut";
	public const string Point = "point";

	[JsonPropertyName("name")] public string Name { get; set; } = "";
	[JsonPropertyName("role")] public string Role { get; set; } = "";
	[JsonPropertyName("kind")] public string Kind { get; set; } = "";
	[JsonPropertyName("triangles")] public int Triangles { get; set; }
	[JsonPropertyName("length")] public float Length { get; set; }   // tapas: su largo en z
	[JsonPropertyName("surfaces")] public List<KitManifestSurface> Surfaces { get; set; } = new();
	[JsonPropertyName("box")] public KitManifestBox Box { get; set; } = new();
}

// Punto de luz L_* (spec 3.3 y 4.4): en coordenadas de la pieza, color por nombre de Palette
public sealed class KitManifestLight
{
	[JsonPropertyName("name")] public string Name { get; set; } = "";
	[JsonPropertyName("object")] public string Object { get; set; } = "";
	[JsonPropertyName("position")] public float[] Position { get; set; } = System.Array.Empty<float>();
	[JsonPropertyName("color")] public string Color { get; set; } = "";
	[JsonPropertyName("energy")] public float Energy { get; set; }
	[JsonPropertyName("range")] public float Range { get; set; }
	// Solo en uno de cada "every" módulos (spec docs/circuito-suelo-pianos-barrera.md, 4.5); 1 = en todos
	[JsonPropertyName("every")] public int Every { get; set; } = 1;
	// Foco (spec docs/circuito-postes.md, 3.8), opcionales: medio ángulo en grados y dirección en coordenadas de la pieza,
	// sin normalizar. Sin ellos (0 y null), el punto es como siempre
	[JsonPropertyName("spot_angle")] public float SpotAngle { get; set; }
	[JsonPropertyName("direction")] public float[] Direction { get; set; }

	public bool IsSpot => SpotAngle > 0f && Direction is { Length: >= 3 };
}

public sealed class KitManifestFx
{
	[JsonPropertyName("name")] public string Name { get; set; } = "";
	[JsonPropertyName("object")] public string Object { get; set; } = "";
	[JsonPropertyName("position")] public float[] Position { get; set; } = System.Array.Empty<float>();
}

// Sección de una pieza que envuelve la pista (el túnel, spec docs/circuito-tunel-wipeout.md, 2.2 y 3.8): la mitad
// derecha del perfil en (x, y), su perímetro entero, las aristas (m por el perfil desde el suelo derecho) y el alto en
// el centro. Whole: el .glb trae la sección entera (las dos mitades), así que se dobla una sola vez, como lado derecho
public sealed class KitManifestSection
{
	[JsonPropertyName("whole")] public bool Whole { get; set; }
	[JsonPropertyName("profileRightHalf")] public List<float[]> ProfileRightHalf { get; set; } = new();
	[JsonPropertyName("perimeter")] public float Perimeter { get; set; }
	[JsonPropertyName("edges")] public float[] Edges { get; set; } = System.Array.Empty<float>();
	[JsonPropertyName("apex")] public float Apex { get; set; }
	[JsonPropertyName("innerWidth")] public float InnerWidth { get; set; }
}

// Manifiesto de una pieza del kit (assets/track_kit/<pieza>/<pieza>.manifest.json, spec docs/circuito-kit-base.md, 3.5),
// lo que escribe art/blender/kit/kit_lib.py. Puro.
public sealed class KitManifest
{
	[JsonPropertyName("blender")] public string Blender { get; set; } = "";
	[JsonPropertyName("exported")] public string Exported { get; set; } = "";
	[JsonPropertyName("piece")] public string Piece { get; set; } = "";
	[JsonPropertyName("anchor")] public string Anchor { get; set; } = "";
	[JsonPropertyName("referenceHalfWidth")] public float ReferenceHalfWidth { get; set; } = 20f;
	[JsonPropertyName("margin")] public float Margin { get; set; }
	[JsonPropertyName("surfaceAnchors")] public Dictionary<string, string> SurfaceAnchors { get; set; } = new();
	[JsonPropertyName("moduleLength")] public float? ModuleLength { get; set; }
	[JsonPropertyName("materials")] public List<string> Materials { get; set; } = new();
	[JsonPropertyName("objects")] public List<KitManifestObject> Objects { get; set; } = new();
	[JsonPropertyName("lights")] public List<KitManifestLight> Lights { get; set; } = new();
	[JsonPropertyName("fx")] public List<KitManifestFx> Fx { get; set; } = new();
	// Solo las piezas que envuelven la pista (el túnel); null en las demás
	[JsonPropertyName("section")] public KitManifestSection Section { get; set; }

	// Una pieza de sección entera se dobla una sola vez, como lado derecho, sea cual sea el lado de la colocación
	public bool IsWholeSection => Section != null && Section.Whole;

	// Null si el texto no se puede leer
	public static KitManifest Parse(string json)
	{
		try
		{
			return JsonSerializer.Deserialize<KitManifest>(json);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	// "axis" / "edge" → anclaje; null si no es ninguno
	public static KitAnchor? ParseAnchor(string value) => value switch
	{
		"axis" => KitAnchor.Axis,
		"edge" => KitAnchor.Edge,
		_ => null
	};

	public KitManifestObject Object(string name) => Objects.Find(o => o.Name == name);

	// El primer objeto con ese papel (module, capIn, capOut, point)
	public KitManifestObject ByRole(string role) => Objects.Find(o => o.Role == role);

	// Anclaje de una superficie: el suyo si lo tiene (surfaceAnchors), si no el de la pieza
	public KitAnchor AnchorOf(string material)
	{
		if (material != null && SurfaceAnchors.TryGetValue(material, out string a) && ParseAnchor(a) is KitAnchor own)
			return own;
		return ParseAnchor(Anchor) ?? KitAnchor.Axis;
	}

	// Lo que no cuadra (vacío si está bien): anclajes desconocidos y objetos sin papel o sin superficies
	public List<string> Problems()
	{
		var bad = new List<string>();
		if (ParseAnchor(Anchor) == null)
			bad.Add($"anchor '{Anchor}'");
		foreach (KeyValuePair<string, string> pair in SurfaceAnchors)
		{
			if (ParseAnchor(pair.Value) == null)
				bad.Add($"surface anchor {pair.Key} '{pair.Value}'");
		}
		foreach (KitManifestObject o in Objects)
		{
			if (o.Role != KitManifestObject.Module && o.Role != KitManifestObject.CapIn
				&& o.Role != KitManifestObject.CapOut && o.Role != KitManifestObject.Point)
				bad.Add($"{o.Name}: role '{o.Role}'");
			if (o.Surfaces.Count == 0)
				bad.Add($"{o.Name}: no surfaces");
		}
		if (ByRole(KitManifestObject.Module) != null && !(ModuleLength > 0f))
			bad.Add("moduleLength");
		return bad;
	}
}
