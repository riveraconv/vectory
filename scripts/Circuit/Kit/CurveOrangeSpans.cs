using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Un tramo naranja de curva: desde Start, Length m, en la barrera Side (la exterior)
public readonly struct OrangeSpan
{
	public readonly float Start;
	public readonly float Length;
	public readonly KitSide Side;

	public OrangeSpan(float start, float length, KitSide side)
	{
		Start = start;
		Length = length;
		Side = side;
	}
}

// Luz naranja en los tramos de curva (spec docs/circuito-suelo-pianos-barrera.md, 15.1.4): cada CurveWarnings entero,
// solo en la barrera exterior (el lado de los chevrons, como CurveChevronLayout). Factor en s:
// o = smoothstep(0, F, q) · (1 − smoothstep(L − F, L, q)), q = s − inicio envuelto a la vuelta; fuera, 0. Es orAt de
// la maqueta. Puro.
public sealed class CurveOrangeSpans
{
	public const float DefaultFade = 3f;

	private readonly OrangeSpan[] _spans;
	private readonly float _lap;

	public float Fade { get; }
	public IReadOnlyList<OrangeSpan> Spans => _spans;

	public static readonly CurveOrangeSpans Empty = new(Array.Empty<OrangeSpan>(), 0f);

	public CurveOrangeSpans(IReadOnlyList<OrangeSpan> spans, float lapLength, float fade = DefaultFade)
	{
		_spans = new OrangeSpan[spans?.Count ?? 0];
		for (int i = 0; i < _spans.Length; i++)
			_spans[i] = spans[i];
		_lap = lapLength;
		Fade = MathF.Max(0.01f, fade);
	}

	// signedTurn: el giro del tramo (+ a la derecha), p. ej. TrackElementShapes.SignedTurn
	public static CurveOrangeSpans FromWarnings(IReadOnlyList<TrackSpan> warnings, Func<TrackSpan, float> signedTurn,
		float lapLength, float fade = DefaultFade)
	{
		var spans = new List<OrangeSpan>();
		if (warnings != null)
		{
			foreach (TrackSpan w in warnings)
			{
				float length = w.Length;
				if (lapLength > 0f && length < 0f)
					length += lapLength;
				if (length <= 0f)
					continue;
				KitSide side = TrackElementShapes.ChevronSide(signedTurn(w)) == BarrierSide.Left ? KitSide.Left : KitSide.Right;
				spans.Add(new OrangeSpan(w.Start, length, side));
			}
		}
		return new CurveOrangeSpans(spans, lapLength, fade);
	}

	public float Factor(float s, KitSide side)
	{
		float o = 0f;
		for (int i = 0; i < _spans.Length; i++)
		{
			OrangeSpan span = _spans[i];
			if (span.Side != side)
				continue;
			float q = s - span.Start;
			if (_lap > 0f)
			{
				q %= _lap;
				if (q < 0f)
					q += _lap;
			}
			if (q < 0f || q > span.Length)
				continue;
			o = MathF.Max(o, SmoothStep(0f, Fade, q) * (1f - SmoothStep(span.Length - Fade, span.Length, q)));
		}
		return o;
	}

	// El color de una luz de la fila en s y su lado: mix(base, naranja, o)
	public Vector3 LightColor(Vector3 baseColor, Vector3 orange, float s, KitSide side) =>
		Vector3.Lerp(baseColor, orange, Factor(s, side));

	private static float SmoothStep(float a, float b, float x)
	{
		float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}
