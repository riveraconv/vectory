using System;
using System.Collections.Generic;
using Vectory.Circuit;

namespace Vectory.Audio;

// Cruce de la boca de un túnel entre dos frames (spec docs/sonido-9-tuneles.md, 5)
public enum TunnelCrossing
{
	None,
	Entered,
	Exited
}

// Dentro o fuera de un túnel, para el sonido (spec docs/sonido-9-tuneles.md, 3.1 y 5): inside(s) de la maqueta
// designs/sonido-tuneles.html y los cruces de inicio y fin. Lógica pura.
public static class TunnelZone
{
	public const float EnterFrom = -2f, EnterTo = 10f;   // m desde el inicio: el efecto entra en los primeros 10 m
	public const float ExitFrom = -6f, ExitTo = 2f;      // m desde el fin: sale en los últimos 6 m
	public const float MaxStep = 50f;                    // m entre dos frames: más es un salto (recolocación, vuelta), no un cruce

	// u de 0 (fuera) a 1 (dentro): el del túnel en el que esté s (no se solapan); 0 fuera de todos
	public static float Inside(float s, IReadOnlyList<TrackSpan> tunnels)
	{
		for (int t = 0; t < tunnels.Count; t++)
		{
			TrackSpan span = tunnels[t];
			float u = SmoothStep(span.Start + EnterFrom, span.Start + EnterTo, s)
				* (1f - SmoothStep(span.End + ExitFrom, span.End + ExitTo, s));
			if (u > 0f)
				return u;
		}
		return 0f;
	}

	// Si de previous a s se ha cruzado el inicio (hacia delante) o el fin de algún túnel; un salto de más de MaxStep no cuenta
	public static TunnelCrossing Crossing(float previous, float s, IReadOnlyList<TrackSpan> tunnels)
	{
		if (MathF.Abs(s - previous) > MaxStep)
			return TunnelCrossing.None;
		for (int t = 0; t < tunnels.Count; t++)
		{
			TrackSpan span = tunnels[t];
			if (previous < span.Start && s >= span.Start)
				return TunnelCrossing.Entered;
			if (previous < span.End && s >= span.End)
				return TunnelCrossing.Exited;
		}
		return TunnelCrossing.None;
	}

	public static float SmoothStep(float e0, float e1, float x)
	{
		float t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}

// La escucha de los túneles (spec docs/sonido-9-tuneles.md, 7): la s anterior de cada nave, para dar cada frame su u y
// su cruce. Una por carrera; Respawned hace que el frame siguiente no cuente como cruce. Sin basura. Lógica pura.
public sealed class TunnelHearing
{
	private readonly IReadOnlyList<TrackSpan> _tunnels;
	private readonly float[] _previous;
	private readonly bool[] _known;
	private readonly float[] _inside;

	public TunnelHearing(IReadOnlyList<TrackSpan> tunnels, int ships)
	{
		_tunnels = tunnels;
		_previous = new float[ships];
		_known = new bool[ships];
		_inside = new float[ships];
	}

	public bool HasTunnels => _tunnels.Count > 0;

	// La s de la nave este frame; valid false (sin suelo debajo, en el aire) deja su u como estaba y no cuenta cruces
	public TunnelCrossing Update(int ship, float s, bool valid, out float inside)
	{
		if (!valid)
		{
			inside = _inside[ship];
			return TunnelCrossing.None;
		}
		inside = TunnelZone.Inside(s, _tunnels);
		_inside[ship] = inside;
		TunnelCrossing crossing = _known[ship] ? TunnelZone.Crossing(_previous[ship], s, _tunnels) : TunnelCrossing.None;
		_previous[ship] = s;
		_known[ship] = true;
		return crossing;
	}

	// Recolocación: la nueva posición no es un cruce
	public void Respawned(int ship) => _known[ship] = false;
}
