using System;

namespace Vectory.Circuit;

// Seguidilla reactiva de una señal de cresta (spec docs/circuito-cresta.md, 4.3): la fase Φ se acumula cada fotograma con
// un ritmo que sube según tu nave se acerca al labio, para que no salte al cambiar el ritmo. Y el cruce de una nave (4.4):
// destello f = (1 − t/d)² y onda que sale de su lateral hacia las dos barreras; otro cruce los empieza de nuevo desde el
// suyo. Una por franja, con el reloj de carrera (en pausa no avanza). Puro.
public sealed class CrestBandModel
{
	public const float DefaultRateFar = 0.5f;      // barridos por segundo, lejos
	public const float DefaultRateNear = 2.4f;     // en el labio
	public const float DefaultNearDistance = 260f; // m a los que empieza a acelerar

	public float RateFar = DefaultRateFar;
	public float RateNear = DefaultRateNear;
	public float NearDistance = DefaultNearDistance;

	public const float DefaultFlashDuration = 0.5f;
	public const float DefaultRippleDuration = 1.5f;
	public const float DefaultRippleSpeed = 26f;   // m/s

	public float FlashDuration = DefaultFlashDuration;
	public float RippleDuration = DefaultRippleDuration;
	public float RippleSpeed = DefaultRippleSpeed;

	private float _sinceCross = float.MaxValue;

	// Lateral por donde cruzó la última nave (m, + a la derecha de la marcha)
	public float CrossX { get; private set; }

	// s desde el último cruce (MaxValue: ninguno)
	public float SinceCross => _sinceCross;

	public float Flash
	{
		get
		{
			if (FlashDuration <= 0f || _sinceCross >= FlashDuration)
				return 0f;
			float x = 1f - _sinceCross / FlashDuration;
			return x * x;
		}
	}

	public bool RippleActive => RippleDuration > 0f && _sinceCross < RippleDuration;

	// Radio de la onda (m desde CrossX) y su fuerza, de 1 a 0 en RippleDuration
	public float RippleRadius => RippleActive ? RippleSpeed * _sinceCross : 0f;
	public float RippleFade => RippleActive ? 1f - _sinceCross / RippleDuration : 0f;

	// Cruza una nave por "lateral"
	public void Cross(float lateral)
	{
		_sinceCross = 0f;
		CrossX = lateral;
	}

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
		if (_sinceCross < float.MaxValue)
			_sinceCross += dt;
		float phase = Phase + dt * Rate(aheadDistance, RateFar, RateNear, NearDistance);
		Phase = phase - MathF.Floor(phase);
	}
}
