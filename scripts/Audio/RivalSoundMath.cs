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

	// Lo que pone el AudioStreamPlayer3D de cada rival (RivalSynthView): atenuación inversa de Godot, 1 / (d / unitSize),
	// con el tope de PlayerMaxDb (de cerca, como mucho × 2) y nada más allá de PlayerMaxDistance. La usa el envío al eco
	// del túnel (sonido-9, 4.3), que sale por tu nave y no es posicional
	public const float PlayerMaxDb = 6f;
	public const float PlayerMaxDistance = 2000f;
	private static readonly double PlayerMaxGain = Math.Pow(10, PlayerMaxDb / 20.0);

	public static double PlayerAttenuation(double distance, double unitSize)
	{
		if (distance > PlayerMaxDistance)
			return 0;
		double gain = 1.0 / (Math.Max(0, distance) / Math.Max(unitSize, 0.1) + 1e-5);
		return Math.Min(gain, PlayerMaxGain);
	}
}
