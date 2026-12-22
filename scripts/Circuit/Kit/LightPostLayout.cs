using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Tipo de poste de luz de un circuito (spec docs/circuito-postes.md, 4.1): uno por circuito, solo visual
public enum PostStyle
{
	None,
	Mast,
	Gantry,
	Halo,
	LedArm
}

// Depuración (Track.ForcePostStyle): por encima del tipo del circuito. FromCircuit, sin forzar
public enum ForcedPostStyle
{
	FromCircuit,
	None,
	Mast,
	Gantry,
	Halo,
	LedArm
}

// Un poste colocado: su s, su lado (Both en el pórtico, que cruza la pista) y si está en una curva o en una recta
public readonly struct LightPostSpot
{
	public readonly float S;
	public readonly KitSide Side;
	public readonly bool OnCurve;

	public LightPostSpot(float s, KitSide side, bool onCurve)
	{
		S = s;
		Side = side;
		OnCurve = onCurve;
	}
}

// El reparto de una vuelta, en orden de s: los postes que se ponen y los sitios que se quedan sin él
public sealed class LightPostPlan
{
	public readonly List<LightPostSpot> Spots = new();
	public readonly List<float> Skipped = new();
}

// Separaciones y márgenes del reparto, en m de s (spec docs/circuito-postes.md, 4.2 a 4.4)
public sealed class LightPostSettings
{
	public float CurveSpacing = 30f;          // A, C y E: uno cada tantos m como poco
	public float StraightSpacing = 60f;       // las rectas más cortas no llevan
	public float GantrySpacing = 120f;
	public float GantryMinGap = 80f;          // entre dos pórticos, también al cerrar la vuelta
	public float GantrySearchStep = 5f;       // busca hueco a ±5, ±10… hasta GantrySearchMax, primero hacia delante
	public float GantrySearchMax = 40f;
	public float GantryMaxBank = 0.1f;        // grados
	public float GantryMinRadius = 140f;
	public float GantryCheckDistance = 10f;   // el peralte y el radio se miran en su s y a ± esto
	public float TunnelMargin = 40f;          // a menos de esto de una boca, ninguno
	public float GateMargin = 12f;            // meta y checkpoints: A, C y E
	public float GantryGateMargin = 40f;      // y el pórtico, para no tapar los carteles
	public float CrestBefore = 70f;
	public float CrestAfter = 260f;
}

// Lo que el reparto necesita saber del circuito: su eje y los elementos ya validados
public sealed class LightPostTrack
{
	public float LapLength;
	public Func<float, Vector3> PlanTangent;          // tangente en planta en cada s
	public Func<float, float> BankDegrees;            // peralte en cada s
	public IReadOnlyList<TrackSpan> Tunnels = Array.Empty<TrackSpan>();
	public IReadOnlyList<float> Checkpoints = Array.Empty<float>();
	public IReadOnlyList<float> Crests = Array.Empty<float>();
	public IReadOnlyList<TrackSpan> Exclusions = Array.Empty<TrackSpan>();   // el fin puede pasar de la vuelta

	public static LightPostTrack From(TrackFrame frame) => new()
	{
		LapLength = frame.LapLength,
		PlanTangent = s => frame.At(s).PlanTangent,
		BankDegrees = s => frame.At(s).Bank * 180f / MathF.PI
	};
}

// Posición de un poste o de su base: origen y ejes, una rotación sin reflejo (como TrackBender.PointFrame)
public readonly struct LightPostFrame
{
	public readonly Vector3 Origin;
	public readonly Vector3 X;
	public readonly Vector3 Y;
	public readonly Vector3 Z;

	public LightPostFrame(Vector3 origin, Vector3 x, Vector3 y, Vector3 z)
	{
		Origin = origin;
		X = x;
		Y = y;
		Z = z;
	}

	// Dónde queda un punto de la pieza, en sus coordenadas (x positiva hacia fuera en los dos lados)
	public Vector3 PointAt(Vector3 p, KitSide side) => TrackBender.PointLocal(p, Origin, X, Y, Z, side == KitSide.Left);
}

// Reparto y colocación de los postes de luz (spec docs/circuito-postes.md, 4.2 a 4.4). A, C y E: por fuera de las curvas
// y alternando lados en las rectas; el pórtico, a intervalos iguales, solo en pista plana y poco cerrada. En las zonas
// prohibidas, ninguno. Puro: sin Godot.
public static class LightPostLayout
{
	// Eje del poste desde el borde de la pista (2.1, 3.4, 3.6 y 3.7) y altura a la que se une con su base: la superficie
	// en A y C, y el labio de la barrera en E
	public const float PostAxis = 1.75f;
	public const float LedArmAxis = 0.78f;
	public const float LedArmLip = 2.96f;

	public static PostStyle Resolve(ForcedPostStyle forced, PostStyle circuit) => forced switch
	{
		ForcedPostStyle.None => PostStyle.None,
		ForcedPostStyle.Mast => PostStyle.Mast,
		ForcedPostStyle.Gantry => PostStyle.Gantry,
		ForcedPostStyle.Halo => PostStyle.Halo,
		ForcedPostStyle.LedArm => PostStyle.LedArm,
		_ => circuit
	};

	// Id de la ficha de cada tipo; null sin postes
	public static string PieceId(PostStyle style) => style switch
	{
		PostStyle.Mast => "post_mast",
		PostStyle.Gantry => "post_gantry",
		PostStyle.Halo => "post_halo",
		PostStyle.LedArm => "post_ledarm",
		_ => null
	};

	// ---------- Reparto ----------

	public static LightPostPlan Plan(PostStyle style, LightPostTrack track, LightPostSettings settings)
	{
		var plan = new LightPostPlan();
		if (style == PostStyle.None || track.LapLength <= 0f)
			return plan;
		if (style == PostStyle.Gantry)
			PlanGantries(track, settings, plan);
		else
			PlanPosts(track, settings, plan);
		plan.Spots.Sort((a, b) => a.S.CompareTo(b.S));
		plan.Skipped.Sort();
		return plan;
	}

	// A, C y E: las curvas de los pianos, con los ajustes de siempre (los del Inspector de los pianos no cuentan)
	private static void PlanPosts(LightPostTrack track, LightPostSettings settings, LightPostPlan plan)
	{
		float lap = track.LapLength;
		List<KerbCurve> curves = KerbPlanner.Curves(track.PlanTangent, lap, new KerbPlannerSettings());
		foreach (KerbCurve c in curves)
		{
			KitSide outside = c.Sign > 0 ? KitSide.Left : KitSide.Right;
			int n = Math.Max(1, (int)MathF.Floor(c.Length / MathF.Max(1f, settings.CurveSpacing)));
			for (int i = 0; i < n; i++)
				AddPost(track, settings, plan, new LightPostSpot(Wrap(c.Start + (i + 0.5f) * c.Length / n, lap), outside, true));
		}

		// Los lados alternan de una recta a otra; un sitio que se quita también cuenta
		int turn = 0;
		float spacing = MathF.Max(1f, settings.StraightSpacing);
		foreach ((float start, float length) in Straights(curves, lap))
		{
			if (length < spacing)
				continue;
			int n = (int)MathF.Floor(length / spacing);
			for (int i = 0; i < n; i++)
			{
				KitSide side = turn++ % 2 == 0 ? KitSide.Right : KitSide.Left;
				AddPost(track, settings, plan, new LightPostSpot(Wrap(start + (i + 0.5f) * length / n, lap), side, false));
			}
		}
	}

	private static void AddPost(LightPostTrack track, LightPostSettings settings, LightPostPlan plan, LightPostSpot spot)
	{
		if (IsForbidden(spot.S, false, track, settings))
			plan.Skipped.Add(spot.S);
		else
			plan.Spots.Add(spot);
	}

	// Lo que no es curva, ordenado por su inicio: la recta que cruza la meta queda la última
	private static List<(float Start, float Length)> Straights(List<KerbCurve> curves, float lap)
	{
		var straights = new List<(float Start, float Length)>();
		if (curves.Count == 0)
		{
			straights.Add((0f, lap));
			return straights;
		}
		for (int i = 0; i < curves.Count; i++)
		{
			float next = i + 1 < curves.Count ? curves[i + 1].Start : curves[0].Start + lap;
			straights.Add((Wrap(curves[i].End, lap), next - curves[i].End));
		}
		straights.Sort((a, b) => a.Start.CompareTo(b.Start));
		return straights;
	}

	private static void PlanGantries(LightPostTrack track, LightPostSettings settings, LightPostPlan plan)
	{
		float lap = track.LapLength;
		int n = (int)MathF.Round(lap / MathF.Max(1f, settings.GantrySpacing), MidpointRounding.AwayFromZero);
		int steps = settings.GantrySearchStep > 0f ? (int)MathF.Floor(settings.GantrySearchMax / settings.GantrySearchStep + 1e-4f) : 0;
		for (int i = 0; i < n; i++)
		{
			float site = (i + 0.5f) * lap / n;
			bool placed = TryGantry(site, track, settings, plan);
			for (int k = 1; k <= steps && !placed; k++)
			{
				placed = TryGantry(site + k * settings.GantrySearchStep, track, settings, plan)
					|| TryGantry(site - k * settings.GantrySearchStep, track, settings, plan);
			}
			if (!placed)
				plan.Skipped.Add(site);
		}
	}

	private static bool TryGantry(float at, LightPostTrack track, LightPostSettings settings, LightPostPlan plan)
	{
		float s = Wrap(at, track.LapLength);
		if (IsForbidden(s, true, track, settings) || !GantryFits(s, track, settings))
			return false;
		foreach (LightPostSpot other in plan.Spots)
		{
			if (LapDistance(s, other.S, track.LapLength) < settings.GantryMinGap)
				return false;
		}
		plan.Spots.Add(new LightPostSpot(s, KitSide.Both, false));
		return true;
	}

	// El pórtico es de una pieza y parte del eje: la pista tiene que ser plana de lado a lado y no muy cerrada
	public static bool GantryFits(float s, LightPostTrack track, LightPostSettings settings)
	{
		float half = new KerbPlannerSettings().Half;
		float maxCurvature = 1f / MathF.Max(1f, settings.GantryMinRadius);
		for (int k = -1; k <= 1; k++)
		{
			float at = Wrap(s + k * settings.GantryCheckDistance, track.LapLength);
			if (MathF.Abs(track.BankDegrees(at)) > settings.GantryMaxBank)
				return false;
			if (MathF.Abs(KerbPlanner.Curvature(track.PlanTangent, at, half, track.LapLength)) > maxCurvature)
				return false;
		}
		return true;
	}

	// ---------- Zonas prohibidas (4.4) ----------

	public static bool IsForbidden(float s, bool gantry, LightPostTrack track, LightPostSettings settings)
	{
		float lap = track.LapLength;
		foreach (TrackSpan t in track.Tunnels)
		{
			if (SpanDistance(s, t.Start, t.Length, lap) < settings.TunnelMargin)
				return true;
		}
		float gate = gantry ? settings.GantryGateMargin : settings.GateMargin;
		if (LapDistance(s, 0f, lap) < gate)
			return true;
		foreach (float c in track.Checkpoints)
		{
			if (LapDistance(s, c, lap) < gate)
				return true;
		}
		foreach (float c in track.Crests)
		{
			if (SpanDistance(s, c - settings.CrestBefore, settings.CrestBefore + settings.CrestAfter, lap) <= 0f)
				return true;
		}
		foreach (TrackSpan e in track.Exclusions)
		{
			if (SpanDistance(s, e.Start, e.Length, lap) <= 0f)
				return true;
		}
		return false;
	}

	// PostExclusions del circuito: (inicio, fin) dentro de la vuelta; con el fin antes que el inicio, cruza la meta (su
	// fin sale más allá de la vuelta). Lo que no vale se ignora con un aviso
	public static List<TrackSpan> ValidateExclusions(IReadOnlyList<Vector2> raw, float lapLength, ICollection<string> warnings)
	{
		var accepted = new List<TrackSpan>();
		if (raw == null)
			return accepted;
		for (int i = 0; i < raw.Count; i++)
		{
			float start = raw[i].X;
			float end = raw[i].Y;
			bool inside = start >= 0f && start <= lapLength && end >= 0f && end <= lapLength;   // falso también con NaN
			if (!inside || start == end)
			{
				warnings?.Add($"PostExclusions[{i}] ({start:0.#}–{end:0.#} m): empty or outside the lap (0–{lapLength:0.#} m); ignored");
				continue;
			}
			accepted.Add(new TrackSpan(start, end > start ? end : end + lapLength));
		}
		return accepted;
	}

	// ---------- Colocación (4.3) ----------

	// El poste, vertical: solo gira en planta. Su eje pasa por el punto de la pista donde se une con la base; el pórtico
	// parte del eje de la pista
	public static LightPostFrame PostFrame(in FramePoint f, PostStyle style, KitSide side, float halfWidth)
	{
		TrackBender.PointFrame(f, 0f, 0f, true, out Vector3 origin, out Vector3 x, out Vector3 y, out Vector3 z);
		if (style == PostStyle.Gantry)
			return new LightPostFrame(origin, x, y, z);
		float sign = side == KitSide.Left ? -1f : 1f;
		float axis = style == PostStyle.LedArm ? LedArmAxis : PostAxis;
		float height = style == PostStyle.LedArm ? LedArmLip : 0f;
		origin = f.PointAt(sign * (halfWidth + axis), height) - f.PlanRight * (sign * axis) - Vector3.UnitY * height;
		return new LightPostFrame(origin, x, y, z);
	}

	// La base, con el marco completo de la pista (peralte y pendiente), desde el borde
	public static LightPostFrame BaseFrame(in FramePoint f, KitSide side, float halfWidth)
	{
		TrackBender.PointFrame(f, side == KitSide.Left ? -halfWidth : halfWidth, 0f, false, out Vector3 origin,
			out Vector3 x, out Vector3 y, out Vector3 z);
		return new LightPostFrame(origin, x, y, z);
	}

	// ---------- Distancias con vuelta ----------

	public static float LapDistance(float a, float b, float lapLength)
	{
		float d = Wrap(a - b, lapLength);
		return MathF.Min(d, lapLength - d);
	}

	// m de s al tramo que empieza en start y mide length; 0 dentro, también si cruza la meta
	private static float SpanDistance(float s, float start, float length, float lapLength)
	{
		float ahead = Wrap(s - start, lapLength);
		return ahead <= length ? 0f : MathF.Min(ahead - length, lapLength - ahead);
	}

	private static float Wrap(float s, float lapLength)
	{
		s %= lapLength;
		return s < 0f ? s + lapLength : s;
	}
}
