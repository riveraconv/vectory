using System;
using System.Numerics;

namespace Vectory.Contact;

// Parámetros del desenganche (m, s y m/s)
public struct ContactUnhookSettings
{
	public const float DefaultMinAlong = 0.2f;
	public const float DefaultMinOffset = 0.6f;
	public const float DefaultFullOffset = 1.2f;
	public const float DefaultMaxSpeedDifference = 3f;
	public const float DefaultDelay = 0.3f;
	public const float DefaultBlend = 0.25f;
	public const float DefaultSpeed = 4f;

	public float MinAlong;             // parte de la normal a lo largo de la marcha: con menos es puro costado
	public float MinOffset;            // desplazadas de lado más que esto…
	public float FullOffset;           // …y desde esto, entero
	public float MaxSpeedDifference;   // van a la misma velocidad: menos que esto
	public float Delay;                // s trabadas hasta que empieza
	public float Blend;                // s en los que entra
	public float Speed;                // m/s de lado, cada una

	public static ContactUnhookSettings Default => new()
	{
		MinAlong = DefaultMinAlong,
		MinOffset = DefaultMinOffset,
		FullOffset = DefaultFullOffset,
		MaxSpeedDifference = DefaultMaxSpeedDifference,
		Delay = DefaultDelay,
		Blend = DefaultBlend,
		Speed = DefaultSpeed
	};
}

// Desenganche de una pareja de naves (spec docs/naves-9-colision.md, 6.3): con el casco real, una punta puede quedar trabada
// en el hueco de la otra. Si siguen así un rato, las dos resbalan hacia fuera hasta soltarse. Solo es posición. Ir pegado
// justo detrás o rozar puerta con puerta no cuenta. Lógica pura.
public static class ContactUnhook
{
	private const float ReleaseRate = 0.15f;   // lo que baja el tiempo por segundo si aún se tocan…
	private const float ApartRate = 2f;        // …y si ya no

	// held: s que llevan trabadas (lo guarda la pareja). touching: en contacto, con la tolerancia. normal: la del último
	// contacto. Devuelve lo que se mueve b en este paso; a, lo mismo al revés.
	public static Vector2 Step(ref float held, bool touching, Vector2 normal, Vector2 positionA, Vector2 positionB,
		Vector2 forwardA, Vector2 forwardB, Vector2 velocityA, Vector2 velocityB, in ContactUnhookSettings s, float dt)
	{
		if (!touching)
		{
			held = MathF.Max(0f, held - ApartRate * dt);
			return Vector2.Zero;
		}

		Vector2 mean = forwardA + forwardB;
		float length = mean.Length();
		if (length < 1e-3f)
		{
			held = MathF.Max(0f, held - ReleaseRate * dt);   // enfrentadas: no hay marcha común
			return Vector2.Zero;
		}
		mean /= length;
		Vector2 between = positionB - positionA;
		Vector2 side = between - mean * Vector2.Dot(between, mean);
		float offset = side.Length();

		bool hooked = MathF.Abs(Vector2.Dot(normal, mean)) > s.MinAlong && offset > s.MinOffset
			&& MathF.Abs(Vector2.Dot(velocityA - velocityB, mean)) < s.MaxSpeedDifference;
		// Con tope: si no, tras un rato largo trabadas seguiría empujando mucho después de soltarse
		held = hooked ? MathF.Min(held + dt, s.Delay + s.Blend) : MathF.Max(0f, held - ReleaseRate * dt);

		float amount = Ramp(held, s.Delay, s.Delay + s.Blend) * Ramp(offset, s.MinOffset, s.FullOffset);
		return amount > 0f ? side / offset * (s.Speed * amount * dt) : Vector2.Zero;
	}

	private static float Ramp(float x, float from, float to) => to > from ? Math.Clamp((x - from) / (to - from), 0f, 1f) : x >= from ? 1f : 0f;
}
