using System;
using System.Collections.Generic;
using System.Linq;

namespace Vectory.Ship;

// Nombres de las piezas del casco 3D de BLADE, variante ASALTO: el contrato con art/blender/hull_blade.py (spec
// docs/cascos-3d-2-blade.md, 3.8). Godot las busca así.
public static class MilitaryHullPieces
{
	public const string Root = "HullBlade";
	public const string Probe = "Nose_Pitot";

	public static readonly string[] Painted = { "Fuselage_Upper", "Prong_L_Base", "Prong_R_Base", "Pod_L_Hump", "Pod_R_Hump", "Fairing" };
	public static readonly string[] Tips = { "Prong_L_Tip", "Prong_R_Tip" };
	public static readonly string[] Armor =
	{
		"Armor_0_L_Plate", "Armor_0_R_Plate", "Armor_1_L_Plate", "Armor_1_R_Plate",
		"Armor_2_L_Plate", "Armor_2_R_Plate", "Armor_3_L_Plate", "Armor_3_R_Plate"
	};
	public static readonly string[] Bottom = { "Fuselage_Lower" };
	public static readonly string[] Accents = { "Accent_FormNose_L", "Accent_FormNose_R", "Accent_FormProng_L", "Accent_FormProng_R" };
	public static readonly string[] NavLights = { "Light_Nav_L", "Light_Nav_R", "Light_Tip_L", "Light_Tip_R" };
	public static readonly string[] TailLights = { "Light_Tail" };
	public static readonly string[] Strobes = { "Light_Strobe_Top", "Light_Strobe_Bottom" };
	public static readonly string[] NozzleLights = { "Nozzle_Glow_L", "Nozzle_Glow_R", "Nozzle_Core_L", "Nozzle_Core_R" };
	public static readonly string[] Glass = { "Canopy_Glass", "Sensor_Ball" };
	public static readonly string[] Decals = { "Decal_Number_L", "Decal_Number_R", "Decal_Insignia_L", "Decal_Insignia_R" };
	// Suelo de la cabina: el color base de la pintura, liso, para que el camuflaje no se vea a través del cristal
	public static readonly string[] Floor = { "Canopy_Floor" };

	// Las 9 luces que titilan con el daño (spec 6.5): la anticolisión y las toberas no
	public static readonly IReadOnlyList<string> FlickerLights = Accents.Concat(NavLights).Concat(TailLights).ToList();

	// Freno en «=» debajo de la cola, rendijas de los faros y ranuras del retro con su trampilla (spec
	// docs/efectos-8-luces.md, 3.1, 3.2 y 3.4). La trampilla lleva el origen en su bisagra
	public static readonly string[] BrakeLights = { "Light_Brake" };
	public static readonly string[] Headlights = { "Light_Head_L_Top", "Light_Head_R_Top", "Light_Head_L_Bottom", "Light_Head_R_Bottom" };
	public static readonly string[] RetroFlaps = { "Retro_L_Flap", "Retro_R_Flap" };
	public static readonly string[] Retro = { "Retro_L_Slot", "Retro_L_Glow", "Retro_L_Flap", "Retro_R_Slot", "Retro_R_Glow", "Retro_R_Flap" };
	public static readonly string[] FlapHinges = { "Retro_L_FlapHinge", "Retro_R_FlapHinge" };
	public static readonly IReadOnlyList<string> LampEmpties = LampPieces.Empties.Concat(FlapHinges).ToList();

	public static readonly IReadOnlyList<string> Contract = Painted.Concat(Tips).Concat(Armor).Concat(Bottom).Concat(Accents)
		.Concat(NavLights).Concat(TailLights).Concat(Strobes).Concat(NozzleLights).Concat(Glass).Concat(Decals).Append(Probe).Concat(Floor)
		.Concat(BrakeLights).Concat(Headlights).Concat(Retro).ToList();
}

// Una pintura de camuflaje de tres tonos (base, claro y oscuro) en 0xRRGGBB. Las lisas llevan los tres iguales.
// Satin: acabado SATINADO; si no, MATE. Name es el nombre interno y ScreenName, el que se ve en pantalla.
public sealed record MilitaryPaint(string Id, string Name, string ScreenName, uint Base, uint Light, uint Dark, TrailPaint Trail,
	bool Satin = false)
{
	public bool IsCamo => Base != Light || Base != Dark;
}

// Una de las 40 combinaciones: una pintura, sin marcas o con marcas (número, distintivo y franjas en las puntas)
public readonly record struct MilitaryPaintChoice(MilitaryPaint Paint, bool WithMarkings)
{
	public string DisplayName => WithMarkings ? $"{Paint.ScreenName} · MARKINGS" : Paint.ScreenName;
}

// Catálogo de pinturas del casco 3D de BLADE (PAINTS del prototipo, spec docs/cascos-3d-2-blade.md, 6.1): 10
// camuflajes y 10 lisas, cada una sin y con marcas. Datos puros, con su paleta propia como las cabinas, que no sale de
// Palette. Por ahora no se elige en ningún menú ni se guarda.
public static class MilitaryPaintCatalog
{
	private static uint C(int r, int g, int b) => (uint)((r << 16) | (g << 8) | b);

	// Color de la estela y, si es cálido, boost azul (spec docs/naves-11-estela-color.md, 3)
	private static TrailPaint T(uint color, bool blueBoost = false) => new(color, blueBoost);

	private static MilitaryPaint Camo(string id, string name, string screenName, (int, int, int) c0, (int, int, int) c1, (int, int, int) c2,
		TrailPaint trail) =>
		new(id, name, screenName, C(c0.Item1, c0.Item2, c0.Item3), C(c1.Item1, c1.Item2, c1.Item3), C(c2.Item1, c2.Item2, c2.Item3), trail);

	private static MilitaryPaint Plain(string id, string name, string screenName, (int, int, int) c, TrailPaint trail, bool satin = false)
	{
		uint color = C(c.Item1, c.Item2, c.Item3);
		return new MilitaryPaint(id, name, screenName, color, color, color, trail, satin);
	}

	public static readonly IReadOnlyList<MilitaryPaint> Paints = new[]
	{
		Camo("woodland", "BOSQUE", "WOODLAND", (86, 96, 64), (118, 122, 96), (44, 51, 38), T(0x8CFF4A)),
		Camo("desert", "DESIERTO", "DESERT", (196, 170, 122), (160, 128, 88), (112, 92, 64), T(0xFFB84D, blueBoost: true)),
		Camo("arctic", "ÁRTICO", "ARCTIC", (222, 224, 222), (176, 182, 186), (96, 102, 108), T(0xDCEBFF)),
		Camo("urban", "URBANO", "URBAN", (128, 130, 132), (92, 94, 98), (52, 54, 58), T(0xFF3A2A)),
		Camo("night", "NOCHE", "NIGHT", (40, 44, 52), (62, 66, 76), (24, 26, 30), T(0x3D7BFF)),
		Camo("jungle", "SELVA", "JUNGLE", (58, 82, 46), (92, 104, 60), (32, 48, 30), T(0x3DFF5A)),
		Camo("tundra", "TUNDRA", "TUNDRA", (150, 148, 128), (184, 182, 166), (74, 78, 68), T(0xE6F2E6)),
		Camo("naval_split", "MARINO", "NAVAL", (92, 110, 130), (150, 160, 170), (56, 70, 88), T(0x4FA3FF)),
		Camo("autumn", "OTOÑO", "AUTUMN", (120, 92, 56), (146, 132, 90), (56, 46, 34), T(0xFF8A1F, blueBoost: true)),
		Camo("ash", "CENIZA", "ASH", (100, 96, 90), (140, 136, 128), (62, 60, 58), T(0xFF3A2A)),
		Plain("olive", "OLIVA", "OLIVE", (86, 94, 62), T(0xA8FF3D)),
		Plain("sand", "ARENA", "SAND", (194, 170, 124), T(0xFFC561, blueBoost: true)),
		Plain("field_grey", "GRIS CAMPAÑA", "FIELD GREY", (104, 110, 104), T(0x7DFFA0)),
		Plain("ops_black", "NEGRO OPERACIONES", "OPS BLACK", (30, 32, 34), T(0xFF2020), true),
		Plain("nato_green", "VERDE OTAN", "NATO GREEN", (64, 74, 56), T(0x5BFF5B)),
		Plain("earth", "MARRÓN TIERRA", "EARTH BROWN", (110, 86, 60), T(0xFF9A3D, blueBoost: true)),
		Plain("navy_grey", "GRIS NAVAL", "NAVY GREY", (118, 126, 134), T(0x58A0FF), true),
		Plain("winter_white", "BLANCO INVIERNO", "WINTER WHITE", (214, 216, 212), T(0xE2EEFF)),
		Plain("slate_blue", "AZUL PIZARRA", "SLATE BLUE", (58, 70, 84), T(0x4F86FF)),
		Plain("khaki", "CAQUI", "KHAKI", (150, 138, 100), T(0xFFD36A, blueBoost: true))
	};

	// Las 20 sin marcas y luego las 20 con marcas
	public static readonly IReadOnlyList<MilitaryPaintChoice> Combinations =
		Paints.Select(p => new MilitaryPaintChoice(p, false)).Concat(Paints.Select(p => new MilitaryPaintChoice(p, true))).ToList();

	// BOSQUE con marcas (la 21), la que sale al abrir el prototipo
	public static int DefaultIndex => Paints.Count;
	public static MilitaryPaintChoice Default => Combinations[DefaultIndex];

	public static MilitaryPaint Find(string id) => Paints.FirstOrDefault(p => p.Id == id);
}

// Acabado de una pintura militar (spec 6.2): metal, factor sobre la textura de rugosidad y barniz
public readonly record struct MilitaryFinish(string Name, string ScreenName, float Metal, float RoughnessFactor, float Coat, float CoatRoughness)
{
	public static readonly MilitaryFinish Matte = new("MATE", "MATTE", 0.10f, 1.00f, 0f, 0f);
	public static readonly MilitaryFinish Satin = new("SATINADO", "SATIN", 0.20f, 0.75f, 0.25f, 0.35f);
	// El blindaje lleva 0,05 más de metal
	public const float ArmorExtraMetal = 0.05f;
}

// Lo que hay que poner en cada grupo de piezas del casco de BLADE con una pintura (spec 6.2 y 6.3). Lógica pura: el casco
// 3D lo recibe y lo pinta. Antirreflejos, metal, titanio, cristal, sensores y luces no cambian con la pintura.
public sealed record MilitaryHullLook
{
	public const uint MarkDark = 0x141612;
	public const uint MarkLight = 0xDEDECE;
	// Suma R + G + B de la media de la pintura a partir de la cual las marcas van oscuras
	public const double LightPaintSum = 360;

	public required uint[] Tones { get; init; }
	public required uint[] ArmorTones { get; init; }
	public required MilitaryFinish Finish { get; init; }
	public required uint Bottom { get; init; }
	public required uint Floor { get; init; }
	public required bool MarkingsVisible { get; init; }
	// Puntas traseras: franjas de aviso con marcas; la pintura sin ellas
	public required bool TipsHazard { get; init; }
	public required uint MarkColor { get; init; }

	public float ArmorMetal => Finish.Metal + MilitaryFinish.ArmorExtraMetal;

	public static MilitaryHullLook For(MilitaryPaintChoice choice)
	{
		MilitaryPaint p = choice.Paint;
		return new MilitaryHullLook
		{
			Tones = MilitaryHullPaint.Tones(p),
			ArmorTones = MilitaryHullPaint.ArmorTones(p),
			Finish = p.Satin ? MilitaryFinish.Satin : MilitaryFinish.Matte,
			Bottom = MilitaryHullPaint.Bottom(p),
			Floor = p.Base,
			MarkingsVisible = choice.WithMarkings,
			TipsHazard = choice.WithMarkings,
			MarkColor = MarkColorFor(p)
		};
	}

	// markCol: oscuras sobre pintura clara, claras sobre oscura
	public static uint MarkColorFor(MilitaryPaint p) => MilitaryHullPaint.Average(p).Sum() > LightPaintSum ? MarkDark : MarkLight;
}

// Cómo se aplica una pintura militar (spec 6.2), sin Godot: los tonos del blindaje (× 0,85), el color de la panza
// (botOf) y el color del camuflaje a partir de su máscara (camoSet). Lógica pura.
public static class MilitaryHullPaint
{
	// Pintura de por defecto: BOSQUE, la que sale al abrir el prototipo
	public static MilitaryPaint Woodland => MilitaryPaintCatalog.Paints[0];

	// Imprimación metálica que asoma en los desconchones
	public const uint ChipMetal = 0x767874;
	public const float ArmorDarkening = 0.85f;
	// Tono neutro hacia el que se aclara la panza, y cuánto
	public const uint BottomNeutral = 0x969691;
	public const float BottomMix = 0.35f;
	// Rugosidad de la panza: la textura (≈ 0,25 de media) × 2,6 del prototipo; Godot no admite factores mayores que 1
	public const float BottomRoughness = 0.65f;

	private static int R(uint c) => (int)((c >> 16) & 0xFF);
	private static int G(uint c) => (int)((c >> 8) & 0xFF);
	private static int B(uint c) => (int)(c & 0xFF);
	private static uint Rgb(int r, int g, int b) => (uint)((r << 16) | (g << 8) | b);

	// Math.round de JavaScript: la mitad hacia arriba
	private static int JsRound(double v) => (int)Math.Floor(v + 0.5);

	public static uint[] Tones(MilitaryPaint p) => new[] { p.Base, p.Light, p.Dark };

	// Los tres tonos × 0,85, redondeados
	public static uint[] ArmorTones(MilitaryPaint p) =>
		Tones(p).Select(c => Rgb(JsRound(R(c) * 0.85), JsRound(G(c) * 0.85), JsRound(B(c) * 0.85))).ToArray();

	// Media (2·base + claro + oscuro) / 4, por canal
	public static double[] Average(MilitaryPaint p)
	{
		Func<uint, int>[] ch = { R, G, B };
		return ch.Select(f => (f(p.Base) * 2.0 + f(p.Light) + f(p.Dark)) / 4.0).ToArray();
	}

	// botOf: la media aclarada un 35 % hacia el gris neutro
	public static uint Bottom(MilitaryPaint p)
	{
		double[] avg = Average(p);
		int[] neutral = { R(BottomNeutral), G(BottomNeutral), B(BottomNeutral) };
		int[] c = avg.Select((v, i) => JsRound(v + (neutral[i] - v) * BottomMix)).ToArray();
		return Rgb(c[0], c[1], c[2]);
	}

	// Color del camuflaje desde su máscara RGB8 (R tono: 0 base, 128 claro, 255 oscuro · G desconchón · B grano):
	// (desconchón ? metal : tono) × (0,9 + 0,2 × B), como camoSet del prototipo. Devuelve RGB8 del mismo tamaño.
	public static byte[] BakeCamo(byte[] mask, uint[] tones)
	{
		var out_ = new byte[mask.Length];
		for (int i = 0; i + 2 < mask.Length; i += 3)
		{
			byte tone = mask[i];
			uint c = mask[i + 1] > 127 ? ChipMetal : tones[tone < 64 ? 0 : tone < 192 ? 1 : 2];
			double k = 0.9 + 0.2 * mask[i + 2] / 255.0;
			out_[i] = Channel(R(c) * k);
			out_[i + 1] = Channel(G(c) * k);
			out_[i + 2] = Channel(B(c) * k);
		}
		return out_;
	}

	// Como Uint8ClampedArray: recorta a 0–255 y redondea a par
	private static byte Channel(double v) => (byte)Math.Round(Math.Clamp(v, 0.0, 255.0), MidpointRounding.ToEven);
}

// Dibujo de las calcomanías del casco de BLADE (spec 6.3): numberTex e insigniaTex del prototipo, con sus mismas
// medidas, en el color de las marcas. El distintivo es inventado: no es de ningún país ni organización. Lógica pura.
public static class MilitaryDecalDrawing
{
	public const string Number = "B-02";

	// Número en Black Ops One de 230 px, centrado en (512, 168) con la línea base en el medio; se estrecha si no cabe
	public static DecalCanvas NumberTex(uint color)
	{
		const int W = 1024, H = 320;
		return new DecalCanvas(W, H, new[]
		{
			new DecalPrimitive(DecalShape.Text, W / 2f, H / 2f + 8, 0, 0, 0, color, Number, 230, false, DecalBaseline.Middle, W - 40, DecalFont.BlackOps)
		});
	}

	// Anillo de radio 228 y 26 px de grueso; dentro, la hoja en punta de flecha y una barra. Sin relleno.
	public static DecalCanvas InsigniaTex(uint color)
	{
		const int W = 512, H = 512;
		const float C = W / 2f;
		return new DecalCanvas(W, H, new[]
		{
			new DecalPrimitive(DecalShape.Ring, C, C, 26, 0, 228, color),
			new DecalPrimitive(DecalShape.Polygon, 0, 0, 0, 0, 0, color, Points: new System.Numerics.Vector2[]
			{
				new(C, 70), new(C + 120, 330), new(C, 270), new(C - 120, 330)
			}),
			new DecalPrimitive(DecalShape.Rect, C - 150, 360, 300, 34, 0, color)
		});
	}

	// El dibujo de cada calcomanía del contrato (solo se ven con marcas); las de los dos lados comparten lienzo
	public static IReadOnlyDictionary<string, DecalCanvas> For(MilitaryHullLook look)
	{
		DecalCanvas number = NumberTex(look.MarkColor);
		DecalCanvas insignia = InsigniaTex(look.MarkColor);
		return new Dictionary<string, DecalCanvas>
		{
			["Decal_Number_L"] = number,
			["Decal_Number_R"] = number,
			["Decal_Insignia_L"] = insignia,
			["Decal_Insignia_R"] = insignia
		};
	}
}

// Anticolisión de BLADE (spec 6.4): destellos cortos y rojos; la de abajo, desfasada, así se alternan. No titila con
// el daño y la pausa la congela (el tiempo lo lleva la nave). Lógica pura.
public sealed record StrobeSettings
{
	public float Period { get; init; } = 1.2f;
	public float Duration { get; init; } = 0.06f;
	public float Offset { get; init; } = 0.6f;
	public float Intensity { get; init; } = 9f;
}

public static class StrobeLights
{
	// Intensidad de la luz número index (0 arriba, 1 abajo) en el tiempo t (s)
	public static float Intensity(float time, int index, StrobeSettings settings)
	{
		if (settings.Period <= 0f)
			return 0f;
		float phase = (time + index * settings.Offset) % settings.Period;
		if (phase < 0f)
			phase += settings.Period;
		return phase < settings.Duration ? settings.Intensity : 0f;
	}
}

// Las pinturas de los cascos 3D por estilo, como índices de sus 40 combinaciones (spec 6.2, depuración con F5)
public static class HullPaints
{
	public static int Count(HullStyle style) => style switch
	{
		HullStyle.Military => MilitaryPaintCatalog.Combinations.Count,
		HullStyle.Industrial => IndustrialPaintCatalog.Combinations.Count,
		_ => HullPaintCatalog.Combinations.Count
	};

	// VECTOR: GRAFITO lisa; BLADE: BOSQUE con marcas; HAMMER: AMARILLO OBRA con marcas
	public static int DefaultIndex(HullStyle style) => style switch
	{
		HullStyle.Military => MilitaryPaintCatalog.DefaultIndex,
		HullStyle.Industrial => IndustrialPaintCatalog.DefaultIndex,
		_ => HullPaintCatalog.IndexOf(HullPaintCatalog.Default)
	};

	public static string DisplayName(HullStyle style, int index) => style switch
	{
		HullStyle.Military => MilitaryPaintCatalog.Combinations[Wrap(style, index)].DisplayName,
		HullStyle.Industrial => IndustrialPaintCatalog.Combinations[Wrap(style, index)].DisplayName,
		_ => HullPaintCatalog.Combinations[Wrap(style, index)].DisplayName
	};

	// Siguiente o anterior combinación, con vuelta
	public static int Step(HullStyle style, int index, int delta) => Wrap(style, index + delta);

	// Ids de las 20 pinturas del catálogo de un estilo, en su orden
	public static IReadOnlyList<string> PaintIds(HullStyle style) => style switch
	{
		HullStyle.Military => MilitaryPaintCatalog.Paints.Select(p => p.Id).ToList(),
		HullStyle.Industrial => IndustrialPaintCatalog.Paints.Select(p => p.Id).ToList(),
		_ => HullPaintCatalog.Paints.Select(p => p.Id).ToList()
	};

	public static bool HasPaint(HullStyle style, string paintId) => paintId != null && PaintIds(style).Contains(paintId);

	// Elección de una de las 40 combinaciones (con vuelta)
	public static PaintChoice ChoiceAt(HullStyle style, int index)
	{
		IReadOnlyList<string> ids = PaintIds(style);
		int i = Wrap(style, index);
		return new PaintChoice(ids[i % ids.Count], i >= ids.Count);
	}

	// Posición (0–39) de una elección; -1 si la pintura no es de ese catálogo
	public static int IndexOf(HullStyle style, PaintChoice choice)
	{
		int paint = choice.PaintId == null ? -1 : PaintIds(style).ToList().IndexOf(choice.PaintId);
		return paint < 0 ? -1 : paint + (choice.Marks ? PaintIds(style).Count : 0);
	}

	public static PaintChoice Default(HullStyle style) => ChoiceAt(style, DefaultIndex(style));

	// Estela de una de las 40 combinaciones (con vuelta), la misma con marcas y sin ellas; con -1, la de la pintura por defecto
	public static TrailPaint TrailOf(HullStyle style, int index)
	{
		int i = index < 0 ? DefaultIndex(style) : Wrap(style, index);
		return style switch
		{
			HullStyle.Military => MilitaryPaintCatalog.Combinations[i].Paint.Trail,
			HullStyle.Industrial => IndustrialPaintCatalog.Combinations[i].Paint.Trail,
			_ => HullPaintCatalog.Combinations[i].Paint.Trail
		};
	}

	// Estilo del casco 3D de una nave; null si la nave no existe o no tiene casco 3D
	public static HullStyle? StyleOf(string shipId) => ShipDefinitions.Find(shipId)?.Visual.Hull3D?.Style;

	private static int Wrap(HullStyle style, int index)
	{
		int n = Count(style);
		return (index % n + n) % n;
	}
}
