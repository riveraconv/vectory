using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Una sonda de reflejo de interior dentro de un túnel: centro (s) y largo del trozo que cubre
public readonly struct TunnelProbe
{
	public readonly float S;
	public readonly float Length;

	public TunnelProbe(float s, float length)
	{
		S = s;
		Length = length;
	}
}

// Sondas de reflejo dentro del túnel (spec docs/circuito-tunel-wipeout.md, 4.5; decisión del usuario: trozos contados
// desde la boca de entrada, no la rejilla del kit): una por trozo de Spacing m desde el inicio del túnel, el último con
// lo que quede, en su centro. Y las de TrackRenderProfile que caen dentro de un túnel o a menos de MouthMargin de una
// boca no se ponen (verían el túnel desde dentro sin ser de interior). Puro: sin Godot.
public static class TunnelProbeLayout
{
	public const float DefaultSpacing = 100f;     // m de cada trozo
	public const float DefaultHeight = 6f;        // m sobre el eje
	public const float DefaultWidth = 46f;        // m de ancho de la caja
	public const float DefaultBoxHeight = 17f;    // m de alto de la caja
	public const float ExtraLength = 4f;          // la caja mide el trozo + esto a lo largo
	public const float MouthMargin = 20f;         // m de una boca: más cerca, la sonda de la pista no se pone

	public static List<TunnelProbe> Layout(IReadOnlyList<TrackSpan> tunnels, float spacing)
	{
		var result = new List<TunnelProbe>();
		if (tunnels == null || spacing <= 0f)
			return result;
		var sorted = new List<TrackSpan>(tunnels);
		sorted.Sort((a, b) => a.Start.CompareTo(b.Start));
		foreach (TrackSpan t in sorted)
		{
			for (float start = t.Start; start < t.End - 1e-3f; start += spacing)
			{
				float length = MathF.Min(spacing, t.End - start);
				result.Add(new TunnelProbe(start + length * 0.5f, length));
			}
		}
		return result;
	}

	// Largo de la caja de una sonda del túnel
	public static float BoxLength(in TunnelProbe probe) => probe.Length + ExtraLength;

	// Si una sonda de la pista con centro en s se pone: no, si cae dentro de un túnel o a menos de margin de una boca
	public static bool KeepsTrackProbe(float s, IReadOnlyList<TrackSpan> tunnels, float lapLength, float margin = MouthMargin)
	{
		if (tunnels == null)
			return true;
		foreach (TrackSpan t in tunnels)
		{
			// La s y sus copias a ± una vuelta, por si el margen cruza la meta
			for (int k = -1; k <= 1; k++)
			{
				float v = s + k * lapLength;
				if (v > t.Start - margin && v < t.End + margin)
					return false;
			}
		}
		return true;
	}
}
