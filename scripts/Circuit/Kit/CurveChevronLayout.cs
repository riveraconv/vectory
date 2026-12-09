using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Un chevron de curva: su s, la barrera en la que va y el n.º de su tramo de CurveWarnings
public readonly struct ChevronSpot
{
	public readonly float S;
	public readonly KitSide Side;
	public readonly int Span;

	public ChevronSpot(float s, KitSide side, int span = 0)
	{
		S = s;
		Side = side;
		Span = span;
	}
}

// Chevrons de la barrera B (spec docs/circuito-suelo-pianos-barrera.md, 4.3): en los tramos de CurveWarnings, en la
// barrera exterior de la curva (el lado sale del giro, como en elementos-circuito 8.1), uno cada 6 m desde inicio + 8
// hasta fin − 6. Sin CurveWarnings no hay chevrons. Sustituye a la disposición de los chevrons de líneas. Puro.
public static class CurveChevronLayout
{
	public const float DefaultSpacing = 6f;
	public const float DefaultStartOffset = 8f;
	public const float DefaultEndMargin = 6f;
	// Centro de la placa del chevron desde el borde de la pista: su cara queda a 0,485 m, 1,5 cm por delante de la barrera
	public const float FaceOffset = 0.49f;

	// signedTurn: el giro del tramo (+ a la derecha), p. ej. TrackElementShapes.SignedTurn
	public static List<ChevronSpot> Layout(IReadOnlyList<TrackSpan> warnings, Func<TrackSpan, float> signedTurn,
		float spacing = DefaultSpacing, float startOffset = DefaultStartOffset, float endMargin = DefaultEndMargin)
	{
		var spots = new List<ChevronSpot>();
		if (warnings == null)
			return spots;
		spacing = MathF.Max(0.5f, spacing);
		for (int w = 0; w < warnings.Count; w++)
		{
			TrackSpan span = warnings[w];
			KitSide side = TrackElementShapes.ChevronSide(signedTurn(span)) == BarrierSide.Left ? KitSide.Left : KitSide.Right;
			float last = span.End - endMargin + 0.001f;
			for (int k = 0; span.Start + startOffset + k * spacing <= last; k++)
				spots.Add(new ChevronSpot(span.Start + startOffset + k * spacing, side, w));
		}
		return spots;
	}
}
