using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// Lo que un golpe le hace a la nave que lo recibe (spec docs/naves-12-choques.md, 3): cuánto la gira según dónde le den, con
// su tope, y cuánto agarre le deja. Todas pesan y giran igual: lo que cambia es la forma del casco. Lógica pura.
public static class CrashSpin
{
	private const float MinCapAmount = 0.2f;   // con SpinAmount más bajo, el tope ya no baja más

	// El golpe es tan fuerte, y tan poco de frente, que acaba en siniestro (6)
	public static bool IsWreck(in CrashImpulse hit, in CrashSettings s) =>
		hit.Level == ImpactLevel.Strong && hit.Closing >= s.WreckSpeed && hit.Front < s.WreckFront;

	// Tope del giro (rad/s)
	public static float Cap(in CrashImpulse hit, in CrashSettings s, bool wreck = false)
	{
		float cap = s.MediumCap;
		if (wreck)
			cap = s.WreckCap;
		else if (hit.Level == ImpactLevel.Strong)
		{
			float hard = Math.Clamp((hit.Closing - s.CapFromSpeed) / (s.CapFullSpeed - s.CapFromSpeed), 0f, 1f);
			cap = s.StrongCap + (s.StrongCapFull - s.StrongCap) * hard;
		}
		return cap * MathF.Max(MinCapAmount, s.SpinAmount);
	}

	// Giro que da el golpe (rad/s, positivo a la izquierda), con el tope suave
	public static float Turn(in CrashImpulse hit, in CrashSettings s, bool wreck = false)
	{
		float moment = hit.Point.Y * hit.Force.X - hit.Point.X * hit.Force.Y;
		float turn = -moment / s.Inertia * (1f - hit.Front) * s.SpinAmount;
		float cap = Cap(hit, s, wreck);
		return cap * MathF.Tanh(turn / cap);
	}

	// Un golpe fuerte en la cola que la pone en trompo sin moverla (F3). side: +1 a la izquierda, −1 a la derecha
	public static CrashImpulse Forced(float side) => new(new Vector2(-side * 2f, -3f), new Vector2(side * 24f, 0f), 120f / 3.6f, ImpactLevel.Strong, 0f);

	// Ídem, tan fuerte que acaba en siniestro (Mayúsculas + F3)
	public static CrashImpulse ForcedWreck(float side, in CrashSettings s) => Forced(side) with { Closing = s.WreckSpeed };

	// Agarre lateral que queda, de 0 a 1. De frente no se pierde, igual que no hay giro: ese golpe y su salida son los de siempre
	public static float Grip(in CrashImpulse hit, in CrashSettings s)
	{
		float grip = hit.Level == ImpactLevel.Strong ? s.StrongGrip : s.MediumGrip;
		return grip + (1f - grip) * hit.Front;
	}
}

// El golpe en el casco dibujado (spec 8): lo que recibe cada muelle de RideMotion. Rise en m/s; Pitch (positivo, morro
// arriba) y Roll (positivo, se levanta el lado derecho) en rad/s
public readonly record struct HullKick(float Rise, float Pitch, float Roll)
{
	private const float RollGain = 0.17f, MaxRoll = 4.6f;
	private const float PitchGain = 0.09f, MaxPitch = 2.6f;
	private const float MediumRise = 1.8f, StrongRise = 3.6f;

	// El lado golpeado se levanta, el morro baja si el golpe frena y la nave salta (en un siniestro salta ella entera, no el casco)
	public static HullKick From(in CrashImpulse hit, bool wreck = false) => new HullKick(
		wreck ? 0f : hit.Level == ImpactLevel.Strong ? StrongRise : MediumRise, hit.Force.Y * PitchGain, -hit.Force.X * RollGain).Limited();

	// Varios golpes antes de que el casco los note: se suman, sin pasar de los topes de uno; el salto, el mayor
	public HullKick With(in HullKick other) =>
		new HullKick(MathF.Max(Rise, other.Rise), Pitch + other.Pitch, Roll + other.Roll).Limited();

	private HullKick Limited() => new(Rise, Math.Clamp(Pitch, -MaxPitch, MaxPitch), Math.Clamp(Roll, -MaxRoll, MaxRoll));
}
