using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Ajustes de la megaciudad B · Sólida (spec docs/circuito-luz-ambiente.md, 5.1), con los números de la spec y de la
// maqueta (designs/circuito-luz-ambiente.html). Medidas en m. Los pone RaceAmbience desde el Inspector. Sin Godot.
public sealed class CitySettings
{
	// Reparto
	public float Radius = 2600f;              // disco alrededor del centro de la caja del circuito
	public int Count = 900;                   // edificios que se buscan
	public int MaxTries = 20000;              // intentos de colocación
	public float DensityPower = 0.75f;        // radio = Radius · r^esto: más densos cerca
	public float BoxMargin = 80f;             // la caja en planta del trazado más esto
	public float GroundDrop = 260f;           // suelo de la ciudad bajo la cota más baja del trazado (CityGroundY = −260)
	public float Clearance = 100f;            // bajo la caja, ningún volumen sube a menos de esto de la cota más baja
	public float MinWidth = 30f;              // ancho y fondo: MinWidth + r · WidthRange
	public float WidthRange = 50f;
	public float Gap = 6f;                    // hueco mínimo entre edificios
	public float UnderMinHeight = 30f;        // bajo la caja: de esto al techo (Clearance) menos la máquina más alta
	public float TowerShare = 0.05f;          // fuera de la caja, torres
	public float TowerMinHeight = 380f;
	public float TowerHeightRange = 180f;
	public float MinHeight = 60f;             // fuera de la caja, el resto
	public float HeightRange = 240f;
	public float FarRadius = 1600f;           // a partir de aquí, la altura × FarScale
	public float FarScale = 1.4f;
	public int Sectors = 8;                   // porciones del disco (una MultiMesh por porción)

	// Cuerpos con retranqueos: de más de ThreeTierHeight, 3 (55 / 30 / 15 %); de más de TwoTierHeight, 2 (72 / 28 %)
	public float ThreeTierHeight = 220f;
	public float TwoTierHeight = 120f;
	public float SetbackMin = 0.74f;          // cada cuerpo, entre el 74 y el 82 % del de abajo
	public float SetbackRange = 0.08f;

	// Hormigón por edificio (lineal, el de la maqueta): gris de GrayMin a GrayMin + GrayRange con un tinte suave
	public float GrayMin = 0.26f;
	public float GrayRange = 0.24f;

	// Máquinas de azotea: de 1 a 3, de 3–9 × 2–6 × 3–9 m, repartidas en la mitad del ancho de arriba
	public int RoofMin = 1;
	public int RoofMax = 3;
	public float MachineMinWidth = 3f;
	public float MachineWidthRange = 6f;
	public float MachineMinHeight = 2f;
	public float MachineHeightRange = 4f;
	public float RoofSpread = 0.5f;

	// Antenas con baliza: las torres y el 35 % de los de más de 200 m; de 20–65 m, baliza 1 m por encima
	public float AntennaShare = 0.35f;
	public float AntennaFromHeight = 200f;
	public float AntennaMinHeight = 20f;
	public float AntennaHeightRange = 45f;
	public float AntennaWidth = 0.9f;
	public float BeaconLift = 1f;

	// Neones: el 18 % de los de más de 150 m, cartel de 12 × 25–60 m en una fachada, a 0,5 m de ella
	public float NeonFromHeight = 150f;
	public float NeonShare = 0.18f;
	public float NeonWidth = 12f;
	public float NeonMinHeight = 25f;
	public float NeonHeightRange = 35f;
	public float NeonMinAt = 0.18f;           // centro a (NeonMinAt + r · NeonAtRange) de la altura
	public float NeonAtRange = 0.3f;
	public float NeonOffset = 0.5f;
	public float NeonCyanShare = 0.6f;

	public float MaxWidth => MinWidth + WidthRange;
	public float MaxMachineHeight => MachineMinHeight + MachineHeightRange;
}

// Un edificio: centro en planta, base (ancho en x, fondo en z), altura total de sus cuerpos y dónde acaba
public readonly struct CityBuilding
{
	public readonly float X, Z, Width, Depth, Height;
	public readonly bool Tower;
	public readonly bool Under;       // su planta toca la caja del circuito + margen
	public readonly int Sector;

	public CityBuilding(float x, float z, float width, float depth, float height, bool tower, bool under, int sector)
	{
		X = x;
		Z = z;
		Width = width;
		Depth = depth;
		Height = height;
		Tower = tower;
		Under = under;
		Sector = sector;
	}
}

// Una caja alineada a los ejes: centro de la base (x, y abajo, z), tamaño (ancho x, alto, fondo z) y color lineal
public readonly struct CityBox
{
	public readonly Vector3 Base;
	public readonly Vector3 Size;
	public readonly Vector3 Color;
	public readonly int Sector;

	public CityBox(Vector3 baseCenter, Vector3 size, Vector3 color, int sector)
	{
		Base = baseCenter;
		Size = size;
		Color = color;
		Sector = sector;
	}

	public float Top => Base.Y + Size.Y;
}

// Un cartel de neón vertical: centro, alto, girado 90° (en una fachada ±x) o no (±z), y su color
public readonly struct CityNeon
{
	public readonly Vector3 Center;
	public readonly float Height;
	public readonly bool Turned;
	public readonly bool Magenta;

	public CityNeon(Vector3 center, float height, bool turned, bool magenta)
	{
		Center = center;
		Height = height;
		Turned = turned;
		Magenta = magenta;
	}

	public float Top => Center.Y + Height * 0.5f;
}

// Lo que sale del generador
public sealed class CityPlan
{
	public readonly List<CityBuilding> Buildings = new();
	public readonly List<CityBox> Tiers = new();
	public readonly List<CityBox> Roofs = new();
	public readonly List<CityBox> Antennas = new();
	public readonly List<Vector3> Beacons = new();
	public readonly List<CityNeon> Neons = new();

	public Vector2 Center;        // centro del disco (x, z)
	public Vector2 ZoneMin;       // caja del circuito + margen (x, z)
	public Vector2 ZoneMax;
	public float GroundY;         // suelo de la ciudad
	public float Ceiling;         // techo bajo la caja: cota más baja − Clearance

	public int Towers
	{
		get
		{
			int n = 0;
			for (int i = 0; i < Buildings.Count; i++)
			{
				if (Buildings[i].Tower)
					n++;
			}
			return n;
		}
	}
}

// Megaciudad B · Sólida (spec docs/circuito-luz-ambiente.md, 5.1), la de la maqueta con los números de la spec:
//   Reparto (rng de colocación): radio = Radius · r^0,75 y ángulo al azar alrededor del centro de la caja en planta del
//   trazado; ancho y fondo de 30 a 80 m; bajo la caja + 80 m, bajos (de 30 m al techo de cota más baja − 100 m, con la
//   máquina de azotea más alta dentro); fuera, el 5 % torres de 380–560 m y el resto de 60 a 300 m (× 1,4 desde 1,6 km).
//   Se descarta el que no deja 6 m de hueco con otro. Hasta 900 edificios o 20.000 intentos.
//   Cuerpos, azoteas y antenas (rng de cuerpos), neones (rng de neones), en el mismo orden de tiradas que la maqueta.
// Un edificio está «bajo la caja» si su planta (más lo que sobresale un neón) toca la caja + margen: así ningún volumen
// de dentro sube por encima del techo. Tres series de MockupRandom, sacadas de la semilla del circuito. Sin Godot.
public static class CityGenerator
{
	private const uint ParkMillerModulus = 2147483647u;
	private static readonly float[] ThreeTiers = { 0.55f, 0.3f, 0.15f };
	private static readonly float[] TwoTiers = { 0.72f, 0.28f };
	private static readonly float[] OneTier = { 1f };

	// Semilla de un circuito: la suya (TrackDefinition.CitySeed) o, con 0, el FNV-1a de su id (estable entre ejecuciones)
	public static int SeedFor(string circuitId, int citySeed) =>
		citySeed != 0 ? citySeed : unchecked((int)Fnv1a(circuitId ?? ""));

	// FNV-1a de 32 bits sobre los bytes UTF-8 del texto
	public static uint Fnv1a(string text)
	{
		uint h = 2166136261u;
		foreach (byte b in System.Text.Encoding.UTF8.GetBytes(text ?? ""))
		{
			h ^= b;
			h = unchecked(h * 16777619u);
		}
		return h;
	}

	// Semilla de una de las series (1 colocación, 9 cuerpos, 13 neones, como en la maqueta) en [1, 2³¹ − 2], la que
	// admite Park–Miller sin quedarse en 0
	public static int StreamSeed(int seed, int stream)
	{
		uint h = 2166136261u;
		uint s = unchecked((uint)seed);
		uint t = unchecked((uint)stream);
		for (int k = 0; k < 4; k++)
		{
			h = unchecked((h ^ ((s >> (8 * k)) & 0xFFu)) * 16777619u);
			h = unchecked((h ^ ((t >> (8 * k)) & 0xFFu)) * 16777619u);
		}
		return (int)(1u + h % (ParkMillerModulus - 1u));
	}

	// Caja en planta (x, z) de unos puntos
	public static void PlanBox(IReadOnlyList<Vector3> points, out Vector2 min, out Vector2 max)
	{
		min = new Vector2(float.MaxValue, float.MaxValue);
		max = new Vector2(float.MinValue, float.MinValue);
		if (points == null || points.Count == 0)
		{
			min = max = Vector2.Zero;
			return;
		}
		for (int i = 0; i < points.Count; i++)
		{
			min = Vector2.Min(min, new Vector2(points[i].X, points[i].Z));
			max = Vector2.Max(max, new Vector2(points[i].X, points[i].Z));
		}
	}

	// Porción del disco (0..sectors − 1) de un punto respecto al centro
	public static int SectorOf(float x, float z, Vector2 center, int sectors)
	{
		if (sectors <= 1)
			return 0;
		float angle = MathF.Atan2(z - center.Y, x - center.X);
		int k = (int)MathF.Floor((angle + MathF.PI) / (2f * MathF.PI) * sectors);
		return Math.Clamp(k, 0, sectors - 1);
	}

	public static CityPlan Generate(Vector2 boxMin, Vector2 boxMax, float lowestY, int seed, CitySettings s = null)
	{
		s ??= new CitySettings();
		var plan = new CityPlan
		{
			Center = (boxMin + boxMax) * 0.5f,
			ZoneMin = boxMin - new Vector2(s.BoxMargin),
			ZoneMax = boxMax + new Vector2(s.BoxMargin),
			GroundY = lowestY - s.GroundDrop,
			Ceiling = lowestY - s.Clearance
		};
		Place(plan, seed, s);
		BuildBodies(plan, seed, s);
		BuildNeons(plan, seed, s);
		return plan;
	}

	// ¿La planta (centro, medio ancho y medio fondo) toca la caja + margen?
	public static bool TouchesZone(CityPlan plan, float x, float z, float halfWidth, float halfDepth) =>
		x + halfWidth > plan.ZoneMin.X && x - halfWidth < plan.ZoneMax.X
		&& z + halfDepth > plan.ZoneMin.Y && z - halfDepth < plan.ZoneMax.Y;

	private static void Place(CityPlan plan, int seed, CitySettings s)
	{
		var r = new MockupRandom(StreamSeed(seed, 1));
		float cell = Math.Max(1f, s.MaxWidth + s.Gap);
		var grid = new Dictionary<(int, int), List<int>>();
		// Más alto bajo la caja: que la máquina de azotea más alta llegue como mucho al techo
		float underMax = Math.Max(s.UnderMinHeight, s.GroundDrop - s.Clearance - s.MaxMachineHeight);

		for (int tries = 0; plan.Buildings.Count < s.Count && tries < s.MaxTries; tries++)
		{
			float rad = s.Radius * (float)Math.Pow(r.Next(), s.DensityPower);
			float an = (float)(r.Next() * Math.PI * 2.0);
			float x = plan.Center.X + MathF.Cos(an) * rad;
			float z = plan.Center.Y + MathF.Sin(an) * rad;
			float w = s.MinWidth + (float)r.Next() * s.WidthRange;
			float d = s.MinWidth + (float)r.Next() * s.WidthRange;
			bool under = TouchesZone(plan, x, z, w * 0.5f + s.NeonOffset, d * 0.5f + s.NeonOffset);
			float h;
			bool tower = false;
			if (under)
				h = s.UnderMinHeight + (float)r.Next() * (underMax - s.UnderMinHeight);
			else if (r.Next() < s.TowerShare)
			{
				h = s.TowerMinHeight + (float)r.Next() * s.TowerHeightRange;
				tower = true;
			}
			else
				h = (s.MinHeight + (float)r.Next() * s.HeightRange) * (rad > s.FarRadius ? s.FarScale : 1f);

			int cx = (int)MathF.Floor(x / cell);
			int cz = (int)MathF.Floor(z / cell);
			if (Collides(plan, grid, cx, cz, x, z, w, d, s.Gap))
				continue;
			int index = plan.Buildings.Count;
			plan.Buildings.Add(new CityBuilding(x, z, w, d, h, tower, under, SectorOf(x, z, plan.Center, s.Sectors)));
			if (!grid.TryGetValue((cx, cz), out List<int> list))
				grid[(cx, cz)] = list = new List<int>();
			list.Add(index);
		}
	}

	private static bool Collides(CityPlan plan, Dictionary<(int, int), List<int>> grid, int cx, int cz, float x, float z,
		float w, float d, float gap)
	{
		for (int i = cx - 1; i <= cx + 1; i++)
		{
			for (int k = cz - 1; k <= cz + 1; k++)
			{
				if (!grid.TryGetValue((i, k), out List<int> list))
					continue;
				foreach (int j in list)
				{
					CityBuilding b = plan.Buildings[j];
					if (MathF.Abs(b.X - x) < (b.Width + w) * 0.5f + gap && MathF.Abs(b.Z - z) < (b.Depth + d) * 0.5f + gap)
						return true;
				}
			}
		}
		return false;
	}

	private static void BuildBodies(CityPlan plan, int seed, CitySettings s)
	{
		var r = new MockupRandom(StreamSeed(seed, 9));
		foreach (CityBuilding b in plan.Buildings)
		{
			float g = s.GrayMin + (float)r.Next() * s.GrayRange;
			float cr = g * (0.95f + (float)r.Next() * 0.1f);
			float cg = g * (0.97f + (float)r.Next() * 0.06f);
			float cb = g * (1.02f + (float)r.Next() * 0.08f);
			var color = new Vector3(cr, cg, cb);

			float[] parts = b.Height > s.ThreeTierHeight ? ThreeTiers : b.Height > s.TwoTierHeight ? TwoTiers : OneTier;
			float y = plan.GroundY;
			float w = b.Width;
			float d = b.Depth;
			foreach (float f in parts)
			{
				float hh = b.Height * f;
				plan.Tiers.Add(new CityBox(new Vector3(b.X, y, b.Z), new Vector3(w, hh, d), color, b.Sector));
				y += hh;
				w *= s.SetbackMin + (float)r.Next() * s.SetbackRange;
				d *= s.SetbackMin + (float)r.Next() * s.SetbackRange;
			}
			float mid = s.SetbackMin + s.SetbackRange * 0.5f;
			float tw = w / mid;
			float td = d / mid;

			int roofs = s.RoofMin + (int)MathF.Floor((float)r.Next() * (s.RoofMax - s.RoofMin + 1));
			for (int k = 0; k < roofs; k++)
			{
				float mx = b.X + ((float)r.Next() - 0.5f) * tw * s.RoofSpread;
				float mz = b.Z + ((float)r.Next() - 0.5f) * td * s.RoofSpread;
				float mw = s.MachineMinWidth + (float)r.Next() * s.MachineWidthRange;
				float mh = s.MachineMinHeight + (float)r.Next() * s.MachineHeightRange;
				float md = s.MachineMinWidth + (float)r.Next() * s.MachineWidthRange;
				// Bajo la caja, nunca por encima del techo
				if (b.Under)
					mh = Math.Min(mh, plan.Ceiling - y);
				if (mh > 0f)
					plan.Roofs.Add(new CityBox(new Vector3(mx, y, mz), new Vector3(mw, mh, md), color, b.Sector));
			}

			if (!b.Under && (b.Tower || (b.Height > s.AntennaFromHeight && r.Next() < s.AntennaShare)))
			{
				float ah = s.AntennaMinHeight + (float)r.Next() * s.AntennaHeightRange;
				plan.Antennas.Add(new CityBox(new Vector3(b.X, y, b.Z), new Vector3(s.AntennaWidth, ah, s.AntennaWidth), color,
					b.Sector));
				plan.Beacons.Add(new Vector3(b.X, y + ah + s.BeaconLift, b.Z));
			}
		}
	}

	private static void BuildNeons(CityPlan plan, int seed, CitySettings s)
	{
		var r = new MockupRandom(StreamSeed(seed, 13));
		foreach (CityBuilding b in plan.Buildings)
		{
			if (!(b.Height > s.NeonFromHeight && r.Next() < s.NeonShare))
				continue;
			int face = (int)MathF.Floor((float)r.Next() * 4f);
			float height = s.NeonMinHeight + (float)r.Next() * s.NeonHeightRange;
			float y = plan.GroundY + b.Height * (s.NeonMinAt + (float)r.Next() * s.NeonAtRange);
			float x = b.X;
			float z = b.Z;
			bool turned = false;
			if (face == 0)
				z -= b.Depth * 0.5f + s.NeonOffset;
			else if (face == 1)
				z += b.Depth * 0.5f + s.NeonOffset;
			else
			{
				turned = true;
				x += (face == 2 ? -1f : 1f) * (b.Width * 0.5f + s.NeonOffset);
			}
			bool magenta = !(r.Next() < s.NeonCyanShare);
			var neon = new CityNeon(new Vector3(x, y, z), height, turned, magenta);
			if (b.Under && neon.Top > plan.Ceiling)
				continue;
			plan.Neons.Add(neon);
		}
	}
}
