using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Señal de cresta (spec docs/circuito-cresta.md, 3 y 8): una franja de chevrons por cada CrestWarnings, en el labio, que
// cruza la pista de lado a lado. Colocación, orientación, celdas y avisos. Puro: sin Godot.
public static class CrestBandLayout
{
	// Medidas de la franja (3.1 y 4.1), en las coordenadas de la pieza
	public const float Width = 40f;
	public const float HalfWidth = Width * 0.5f;
	public const float Bottom = 0.35f;
	public const float Height = 1.56f;
	public const float LayerGap = 0.06f;
	public const float CellWidth = 1.6f;
	public const float CellHalfSpan = 0.4f;     // medio ancho del chevron, en celdas (0,4 · cw)
	public const float CellLimit = 19.9f;       // una celda que pasa de aquí no se dibuja (4.2)

	// Avisos (8)
	public const float DesignWidth = 40f;
	public const float MinSpacing = 30f;        // m a la meta, a un checkpoint o a otra cresta
	public const float MaxLipSlopeDeg = 3f;

	// Una colocación por cresta, en su s, en el eje. Vertical: Track la orienta con Orientation
	public static List<KitPlacementInput> Plan(string id, IReadOnlyList<float> crests)
	{
		var result = new List<KitPlacementInput>();
		if (crests == null)
			return result;
		foreach (float s in crests)
			result.Add(new KitPlacementInput { PieceId = id, At = s, Lateral = 0f, Height = 0f, Vertical = true });
		return result;
	}

	// Marco de la franja (3.1): z hacia delante en planta (no se inclina con la pendiente), x a la derecha ladeada con el
	// peralte (las dos puntas a la misma altura sobre el suelo) e y hacia arriba, perpendicular a las dos
	public static void Orientation(in FramePoint f, out Vector3 right, out Vector3 up, out Vector3 forward)
	{
		forward = f.PlanTangent;
		Vector3 r = f.Right - Vector3.Dot(f.Right, forward) * forward;
		right = r.LengthSquared() > 1e-8f ? Vector3.Normalize(r) : f.PlanRight;
		up = Vector3.Normalize(Vector3.Cross(right, forward));
	}

	// Centros x de los chevrons de una fila (4.2): celdas centradas en x = 0 que caben enteras
	public static List<float> CellCenters(float cellWidth = CellWidth, float limit = CellLimit)
	{
		var centers = new List<float>();
		if (cellWidth <= 0f)
			return centers;
		int n = (int)MathF.Ceiling(HalfWidth / cellWidth) + 1;
		for (int i = -n; i <= n; i++)
		{
			float xc = i * cellWidth;
			if (MathF.Abs(xc) + CellHalfSpan * cellWidth <= limit)
				centers.Add(xc);
		}
		return centers;
	}

	// Muestra del eje más cercana a s (para el detector de cruces, que va por muestras)
	public static int LipIndex(IReadOnlyList<float> cumulative, int sampleCount, float s)
	{
		int best = 0;
		float bestDist = float.MaxValue;
		for (int i = 0; i < sampleCount && i < cumulative.Count; i++)
		{
			float d = MathF.Abs(cumulative[i] - s);
			if (d < bestDist)
			{
				bestDist = d;
				best = i;
			}
		}
		return best;
	}

	// Avisos de la colocación (8), sin quitar nada. slopeAt: dh/ds en una s
	public static void Check(IReadOnlyList<float> crests, IReadOnlyList<float> checkpoints, bool finish,
		IReadOnlyList<TrackSpan> tunnels, Func<float, float> slopeAt, float lapLength, float trackWidth,
		ICollection<string> warnings)
	{
		if (warnings == null || crests == null || crests.Count == 0)
			return;
		for (int i = 0; i < crests.Count; i++)
		{
			float c = crests[i];
			if (StartFinishLayout.NearTunnel(c, tunnels, lapLength))
				warnings.Add($"crest band at {c:0.#} m is inside a tunnel or less than {StartFinishLayout.TunnelMargin:0} m from its mouth");
			if (finish && Gap(c, 0f, lapLength) < MinSpacing)
				warnings.Add($"crest band at {c:0.#} m is less than {MinSpacing:0} m from the finish");
			if (checkpoints != null)
			{
				for (int k = 0; k < checkpoints.Count; k++)
				{
					if (Gap(c, checkpoints[k], lapLength) < MinSpacing)
						warnings.Add($"crest band at {c:0.#} m is less than {MinSpacing:0} m from checkpoint {k + 1} ({checkpoints[k]:0.#} m)");
				}
			}
			for (int k = i + 1; k < crests.Count; k++)
			{
				if (Gap(c, crests[k], lapLength) < MinSpacing)
					warnings.Add($"crest band at {c:0.#} m is less than {MinSpacing:0} m from the crest at {crests[k]:0.#} m");
			}
			if (slopeAt != null)
			{
				float deg = MathF.Atan(MathF.Abs(slopeAt(c))) * 180f / MathF.PI;
				if (deg > MaxLipSlopeDeg)
					warnings.Add($"crest band at {c:0.#} m: slope {deg:0.#}° at the lip (more than {MaxLipSlopeDeg:0}°); the band stays vertical");
			}
		}
		if (MathF.Abs(trackWidth - DesignWidth) > 0.01f)
			warnings.Add($"the crest band is made for a {DesignWidth:0} m track; this one is {trackWidth:0.#} m (not scaled)");
	}

	// Distancia en s entre dos puntos de la vuelta, por el lado más corto
	private static float Gap(float a, float b, float lapLength)
	{
		float d = MathF.Abs(a - b);
		return lapLength > 0f ? MathF.Min(d, lapLength - d) : d;
	}
}
