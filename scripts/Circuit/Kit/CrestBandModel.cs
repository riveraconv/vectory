using System;

namespace Vectory.Circuit;

// Seguidilla reactiva de una señal de cresta (spec docs/circuito-cresta.md, 4.3): la fase Φ se acumula cada fotograma con
// un ritmo que sube según tu nave se acerca al labio, para que no salte al cambiar el ritmo. Una por franja. Puro.
public sealed class CrestBandModel
{
	public const float DefaultRateFar = 0.5f;      // barridos por segundo, lejos
	public const float DefaultRateNear = 2.4f;     // en el labio
	public const float DefaultNearDistance = 260f; // m a los que empieza a acelerar

	public float RateFar = DefaultRateFar;
	public float RateNear = DefaultRateNear;
	public float NearDistance = DefaultNearDistance;

	// Φ, siempre en [0, 1): el shader solo usa fract(Φ − ph)
	public float Phase { get; private set; }

	// ritmo = lejos + (labio − lejos) · cerca², cerca = 1 − min(1, dL / distancia)
	public static float Rate(float aheadDistance, float rateFar = DefaultRateFar, float rateNear = DefaultRateNear,
		float nearDistance = DefaultNearDistance)
	{
		float near = nearDistance > 0f ? 1f - MathF.Min(1f, MathF.Max(0f, aheadDistance) / nearDistance) : 0f;
		return rateFar + (rateNear - rateFar) * near * near;
	}

	// Distancia en s de tu nave al labio, por delante: 0 en el labio y, al pasarlo, casi una vuelta
	public static float AheadDistance(float playerS, float lip, float lapLength)
	{
		float d = lip - playerS;
		if (lapLength > 0f)
		{
			d %= lapLength;
			if (d < 0f)
				d += lapLength;
		}
		return d;
	}

	// Un fotograma de dt segundos del reloj de carrera (0 en pausa) con tu nave a aheadDistance m del labio
	public void Advance(float dt, float aheadDistance)
	{
		if (dt <= 0f)
			return;
		float phase = Phase + dt * Rate(aheadDistance, RateFar, RateNear, NearDistance);
		Phase = phase - MathF.Floor(phase);
	}
}
