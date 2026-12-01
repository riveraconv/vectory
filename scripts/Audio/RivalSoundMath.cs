using System;
using System.Numerics;

namespace Vectory.Audio;

// Cuentas del sonido de los rivales según dónde están respecto a la cámara (spec docs/sonido-1-motor-vector.md, 7.3 a
// 7.5, que la 1b mantiene). Vectores del mundo en m y m/s. Lógica pura.
public static class RivalSoundMath
{
	public const float SpeedOfSound = 343f;
	public const float MinDoppler = 0.6f;
	public const float MaxDoppler = 1.6f;

	// Doppler: (c + vL·u) / (c + vS·u), con u de la cámara (oyente) al rival, limitado a 0,6–1,6. Si se acerca, sube.
	public static float Doppler(Vector3 listener, Vector3 listenerVelocity, Vector3 source, Vector3 sourceVelocity)
	{
		Vector3 delta = source - listener;
		float distance = delta.Length();
		if (distance < 1e-4f)
			return 1f;
		Vector3 u = delta / distance;
		float fac = (SpeedOfSound + Vector3.Dot(listenerVelocity, u)) / (SpeedOfSound + Vector3.Dot(sourceVelocity, u));
		return Math.Clamp(fac, MinDoppler, MaxDoppler);
	}

	// Filtro de distancia: paso bajo de 400 + 17 000 / (1 + d/25) Hz
	public static float DistanceCutoff(float distance) => 400f + 17000f / (1f + MathF.Max(0f, distance) / 25f);

	// Soplido al pasar: mín(1; vr/50) × 0,5 / (1 + (d/7)²)
	public static float WhooshGain(float relativeSpeed, float distance)
	{
		float k = distance / 7f;
		return MathF.Min(1f, relativeSpeed / 50f) * 0.5f / (1f + k * k);
	}
}
