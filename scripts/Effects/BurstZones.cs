using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Effects;

// Las explosiones de la pista (spec docs/naves-10-rastro.md, 4): dónde y cuándo saltan. Lógica pura.

public enum BurstKind
{
	Water,
	Dust,
	Sparks,
	DustAndSparks
}

// Los del Inspector (grupo «Rastro» del Player) son los primeros
public sealed class BurstSettings
{
	public float ZonesPerKm = 5f;
	public float Chance = 0.6f;       // parte de los pasos por una zona en los que salta
	public float Amount = 1f;         // cantidad de todo
	public float Opacity = 1f;        // opacidad de las nubes
	public float Touch = 1f;          // toque de la nave con las chispas
	public float Light = 1f;          // luz de las chispas
	public float LandingMedium = 0.3f, LandingStrong = 0.8f;   // fuerza de la explosión al aterrizar (5)

	// Zonas (4.1)
	public WakeRange Radius = new(2.4f, 3.8f);     // m
	public float Spread = 13f, MaxLateral = 16f;   // m
	public float StartClear = 150f, CrestBefore = 60f, CrestAfter = 200f;   // m sin zonas
	public float ShipMargin = 0.35f;               // × semiancho de la nave
	public float MinKmh = 150f, RangeKmh = 246f, MaxRatio = 1.3f;
	public float WaterWait = 0.8f, DryWait = 0.7f; // s entre dos explosiones de la misma nave
	public float DustShare = 0.45f, SparksShare = 0.3f;   // en seco; el resto, las dos a la vez

	// En cabina, y solo en tu nave, nacen por delante: debajo quedarían detrás de la cámara (4.5)
	public float CockpitAhead = 7f, CockpitInherit = 0.12f;

	public static BurstSettings Default => new();

	// Fuerza: 0,45 a 150 km/h, 1 a 396
	public float Strength(float kmh) => 0.45f + 0.55f * Math.Clamp((kmh - MinKmh) / RangeKmh, 0f, MaxRatio);

	// Qué salta; roll, de 0 a 1
	public BurstKind Kind(in WakeSurface surface, float roll) =>
		surface.Water ? BurstKind.Water
		: roll < DustShare ? BurstKind.Dust
		: roll < DustShare + SparksShare ? BurstKind.Sparks : BurstKind.DustAndSparks;
}

// Un círculo oculto en la pista
public readonly record struct BurstZone(float Distance, float Lateral, float Radius);

// Las zonas de una carrera, sorteadas al montarla, y por cuáles pasa una nave en un paso
public sealed class BurstZones
{
	private const int TriesPerZone = 40;

	private readonly BurstZone[] _zones;

	// crests: los labios de las crestas, en metros desde la meta
	public BurstZones(float lap, int seed, IReadOnlyList<float> crests, BurstSettings settings)
	{
		Lap = lap;
		var random = new Random(seed);
		int count = (int)MathF.Round(lap / 1000f * MathF.Max(0f, settings.ZonesPerKm));
		var zones = new List<BurstZone>(count);
		for (int tries = 0; zones.Count < count && tries < count * TriesPerZone; tries++)
		{
			float s = random.NextSingle() * lap;
			if (s < settings.StartClear || NearCrest(s, crests, settings))
				continue;
			float side = (random.NextSingle() + random.NextSingle() + random.NextSingle() - 1.5f) * settings.Spread;
			zones.Add(new BurstZone(s, Math.Clamp(side, -settings.MaxLateral, settings.MaxLateral), settings.Radius.At(random.NextSingle())));
		}
		zones.Sort((a, b) => a.Distance.CompareTo(b.Distance));
		_zones = zones.ToArray();
	}

	public float Lap { get; }
	public int Count => _zones.Length;
	public BurstZone this[int index] => _zones[index];

	private bool NearCrest(float s, IReadOnlyList<float> crests, BurstSettings k)
	{
		for (int i = 0; crests != null && i < crests.Count; i++)
		{
			float after = Ahead(crests[i], s);
			if (after <= k.CrestAfter || after >= Lap - k.CrestBefore)
				return true;
		}
		return false;
	}

	// Metros de from a to en el sentido de la marcha, de 0 a una vuelta
	private float Ahead(float from, float to)
	{
		float d = (to - from) % Lap;
		return d < 0f ? d + Lap : d;
	}

	// Pasa por el centro de esa zona al ir de (from, fromLateral) a (from + moved, toLateral), a menos de su radio más margin
	public bool Crosses(int index, float from, float moved, float fromLateral, float toLateral, float margin)
	{
		BurstZone zone = _zones[index];
		float ahead = Ahead(from, zone.Distance);
		if (moved <= 0f || ahead <= 0f || ahead > moved)
			return false;
		float lateral = fromLateral + (toLateral - fromLateral) * (ahead / moved);
		return MathF.Abs(lateral - zone.Lateral) < zone.Radius + margin;
	}
}
