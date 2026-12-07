using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Un tramo de piano con su lado
public readonly struct KerbSpan
{
	public readonly float Start;
	public readonly float End;
	public readonly KitSide Side;

	public KerbSpan(float start, float end, KitSide side)
	{
		Start = start;
		End = end;
		Side = side;
	}

	public float Length => End - Start;
}

// Una curva del eje: de Start a End (End puede pasar de la vuelta si la curva cruza la meta), Sign +1 a la derecha
public readonly struct KerbCurve
{
	public readonly float Start;
	public readonly float End;
	public readonly int Sign;

	public KerbCurve(float start, float end, int sign)
	{
		Start = start;
		End = end;
		Sign = sign;
	}

	public float Length => End - Start;
}

public sealed class KerbPlannerSettings
{
	public float MinCurvature = 1f / 600f;   // 1/m: radio de 600 m o menos
	public float MinCurveLength = 40f;
	public float MergeGap = 10f;             // huecos más cortos se juntan, si giran al mismo lado (v1.1)
	public float ApexFrom = 0.28f;           // vértice, lado de dentro: de a + 0,28·n a a + 0,72·n
	public float ApexTo = 0.72f;
	public float ExitFrom = 0.8f;            // salida, lado de fuera: de a + 0,8·n a a + n + 60
	public float ExitExtra = 60f;
	public float MinKerb = 10f;
	public float Step = 1f;                  // m entre muestras de la curvatura
	public float Half = 2f;                  // la curvatura sale del giro de la tangente de s − Half a s + Half
}

// Dónde van los pianos (spec docs/circuito-suelo-pianos-barrera.md, 5.2): curvas donde |curvatura| ≥ 1/600 m⁻¹ durante
// al menos 40 m (huecos de menos de 10 m se juntan si giran al mismo lado), y por curva un piano en el vértice, lado de
// dentro, y otro a la salida, lado de fuera. Los que cruzan la meta se cortan en ella; los de menos de 10 m no salen;
// los que se solapan en un lado se juntan. Puro: el eje entra como la tangente en planta en cada s.
public static class KerbPlanner
{
	// Curvatura en planta con signo (+ a la derecha), del giro de la tangente entre s − half y s + half
	public static float Curvature(Func<float, Vector3> planTangent, float s, float half, float lapLength)
	{
		Vector3 a = planTangent(Wrap(s - half, lapLength));
		Vector3 b = planTangent(Wrap(s + half, lapLength));
		// Y del producto vectorial: negativo al girar a la derecha (X derecha, −Z adelante, Y arriba), como SignedTurn
		float turn = -MathF.Atan2(Vector3.Cross(a, b).Y, Vector3.Dot(a, b));
		return turn / (2f * half);
	}

	public static List<KerbCurve> Curves(Func<float, Vector3> planTangent, float lapLength, KerbPlannerSettings settings)
	{
		var curves = new List<KerbCurve>();
		if (lapLength <= 0f)
			return curves;
		float step = MathF.Max(0.1f, settings.Step);
		int n = Math.Max(1, (int)(lapLength / step));
		var sign = new int[n];
		for (int i = 0; i < n; i++)
		{
			float k = Curvature(planTangent, i * step, settings.Half, lapLength);
			sign[i] = MathF.Abs(k) >= settings.MinCurvature ? Math.Sign(k) : 0;
		}

		// Tramos seguidos con el mismo signo
		var runs = new List<KerbCurve>();
		int start = -1;
		for (int i = 0; i <= n; i++)
		{
			int sg = i < n ? sign[i] : 0;
			if (start >= 0 && sg != sign[start])
			{
				runs.Add(new KerbCurve(start * step, i == n ? lapLength : i * step, sign[start]));
				start = -1;
			}
			if (start < 0 && sg != 0)
				start = i;
		}

		// La curva que cruza la meta: la última sigue en la primera
		if (runs.Count > 1 && runs[0].Start <= 0f && runs[^1].End >= lapLength && runs[0].Sign == runs[^1].Sign)
		{
			runs[^1] = new KerbCurve(runs[^1].Start, lapLength + runs[0].End, runs[0].Sign);
			runs.RemoveAt(0);
		}

		// Huecos cortos entre curvas que giran al mismo lado (también el de la meta)
		for (int i = 0; i + 1 < runs.Count;)
		{
			if (runs[i].Sign == runs[i + 1].Sign && runs[i + 1].Start - runs[i].End < settings.MergeGap)
			{
				runs[i] = new KerbCurve(runs[i].Start, runs[i + 1].End, runs[i].Sign);
				runs.RemoveAt(i + 1);
			}
			else
			{
				i++;
			}
		}
		if (runs.Count > 1 && runs[0].Sign == runs[^1].Sign && runs[0].Start + lapLength - runs[^1].End < settings.MergeGap)
		{
			runs[^1] = new KerbCurve(runs[^1].Start, runs[0].End + lapLength, runs[0].Sign);
			runs.RemoveAt(0);
		}

		foreach (KerbCurve c in runs)
		{
			if (c.Length >= settings.MinCurveLength)
				curves.Add(c);
		}
		return curves;
	}

	public static List<KerbSpan> Plan(Func<float, Vector3> planTangent, float lapLength, KerbPlannerSettings settings)
	{
		settings ??= new KerbPlannerSettings();
		var raw = new List<KerbSpan>();
		foreach (KerbCurve c in Curves(planTangent, lapLength, settings))
		{
			KitSide inside = c.Sign > 0 ? KitSide.Right : KitSide.Left;
			KitSide outside = c.Sign > 0 ? KitSide.Left : KitSide.Right;
			raw.Add(new KerbSpan(c.Start + settings.ApexFrom * c.Length, c.Start + settings.ApexTo * c.Length, inside));
			raw.Add(new KerbSpan(c.Start + settings.ExitFrom * c.Length, c.End + settings.ExitExtra, outside));
		}
		var result = new List<KerbSpan>();
		foreach (KitSide side in new[] { KitSide.Right, KitSide.Left })
			result.AddRange(Normalize(raw, side, lapLength, settings.MinKerb));
		return result;
	}

	// Los tramos de un lado: cortados en la meta, juntados si se solapan y sin los cortos, en orden
	private static List<KerbSpan> Normalize(List<KerbSpan> raw, KitSide side, float lapLength, float minKerb)
	{
		var pieces = new List<(float Start, float End)>();
		foreach (KerbSpan k in raw)
		{
			if (k.Side != side)
				continue;
			float a = Wrap(k.Start, lapLength);
			float b = a + k.Length;
			if (b <= lapLength)
			{
				pieces.Add((a, b));
				continue;
			}
			pieces.Add((a, lapLength));
			pieces.Add((0f, MathF.Min(b - lapLength, lapLength)));
		}
		pieces.Sort((x, y) => x.Start.CompareTo(y.Start));
		var merged = new List<(float Start, float End)>();
		foreach ((float a, float b) in pieces)
		{
			if (merged.Count > 0 && a <= merged[^1].End)
				merged[^1] = (merged[^1].Start, MathF.Max(merged[^1].End, b));
			else
				merged.Add((a, b));
		}
		var result = new List<KerbSpan>();
		foreach ((float a, float b) in merged)
		{
			if (b - a >= minKerb)
				result.Add(new KerbSpan(a, b, side));
		}
		return result;
	}

	private static float Wrap(float s, float lapLength)
	{
		if (lapLength <= 0f)
			return s;
		s %= lapLength;
		return s < 0f ? s + lapLength : s;
	}
}
