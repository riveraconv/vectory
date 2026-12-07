using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Tramo de cresta de la barrera B (spec docs/circuito-suelo-pianos-barrera.md, 4.4): de 45 m antes a 45 m después de
// cada CrestWarnings, en los dos lados, la franja del labio pasa a naranja. Entra y sale con un fundido de 3 m centrado
// en el borde del tramo (en el borde, la mitad). Puro.
public static class CrestStripe
{
	public const float DefaultHalfLength = 45f;
	public const float DefaultFade = 3f;

	public static List<TrackSpan> Spans(IReadOnlyList<float> crests, float halfLength = DefaultHalfLength)
	{
		var spans = new List<TrackSpan>();
		if (crests == null)
			return spans;
		foreach (float c in crests)
			spans.Add(new TrackSpan(c - halfLength, c + halfLength));
		return spans;
	}

	// Peso del naranja en s (0 a 1): 1 dentro del tramo, 0 fuera, en línea recta a lo largo de "fade" m en cada borde.
	// Las distancias dan la vuelta por la meta
	public static float Weight(float s, IReadOnlyList<float> crests, float lapLength, float halfLength = DefaultHalfLength,
		float fade = DefaultFade)
	{
		if (crests == null)
			return 0f;
		float best = 0f;
		for (int i = 0; i < crests.Count; i++)
		{
			float d = MathF.Abs(s - crests[i]);
			if (lapLength > 0f)
			{
				d %= lapLength;
				d = MathF.Min(d, lapLength - d);
			}
			float w = fade > 0f ? Math.Clamp((halfLength + fade * 0.5f - d) / fade, 0f, 1f) : d <= halfLength ? 1f : 0f;
			best = MathF.Max(best, w);
		}
		return best;
	}
}
