using System;
using System.Collections.Generic;
using Vectory.Audio;

namespace Vectory.Circuit;

// Ambiente dentro del túnel (spec docs/circuito-tunel-wipeout.md, 5.4), sin Godot. u = cuánto está la cámara dentro de un
// túnel, la misma rampa inside de sonido-9 (3.1, TunnelZone.Inside) sobre su s (en persecución y cabina, la de tu nave).
// La luz ambiente va × (1 − 0,9 · u) y la energía del cielo en los reflejos × (1 − 0,8 · u). Sin basura.
public static class TunnelAmbient
{
	public const float DefaultAmbientDrop = 0.9f;
	public const float DefaultSkyDrop = 0.8f;

	public static float Inside(float s, IReadOnlyList<TrackSpan> tunnels) =>
		tunnels == null || tunnels.Count == 0 ? 0f : TunnelZone.Inside(s, tunnels);

	// 1 − drop · u, con u en 0–1
	public static float Factor(float u, float drop) => 1f - drop * Math.Clamp(u, 0f, 1f);

	public static float Ambient(float u, float drop = DefaultAmbientDrop) => Factor(u, drop);

	public static float Sky(float u, float drop = DefaultSkyDrop) => Factor(u, drop);
}
