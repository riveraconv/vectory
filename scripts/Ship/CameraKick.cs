using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// El golpe en la cámara (spec docs/naves-12-choques.md, 9.2): la velocidad que recibe (m/s, en el mundo), contra el golpe y un
// poco hacia arriba, y la del giro sobre la vista (rad/s). Lógica pura.
public readonly record struct CameraKick(Vector3 Velocity, float Roll)
{
	public const float MediumPush = 10.8f, StrongPush = 27f;
	public const float MediumRoll = 0.7f, StrongRoll = 1.5f;
	public const float Lift = 0.25f;   // hacia arriba, del empujón

	// right y forward: los de la nave, en planta
	public static CameraKick From(in CrashImpulse hit, Vector2 right, Vector2 forward)
	{
		bool strong = hit.Level == ImpactLevel.Strong;
		float push = strong ? StrongPush : MediumPush;
		float length = hit.Force.Length();
		Vector2 against = length > 0f ? -hit.Force / length : Vector2.Zero;
		Vector2 plan = (right * against.X + forward * against.Y) * push;
		return new CameraKick(new Vector3(plan.X, push * Lift, plan.Y), against.X * (strong ? StrongRoll : MediumRoll));
	}

	// Varios golpes antes de que la cámara los note: se suman, sin pasar de uno fuerte; hacia arriba, el mayor
	public CameraKick With(in CameraKick other)
	{
		var plan = new Vector2(Velocity.X + other.Velocity.X, Velocity.Z + other.Velocity.Z);
		float length = plan.Length();
		if (length > StrongPush)
			plan *= StrongPush / length;
		return new CameraKick(new Vector3(plan.X, MathF.Max(Velocity.Y, other.Velocity.Y), plan.Y),
			Math.Clamp(Roll + other.Roll, -StrongRoll, StrongRoll));
	}
}
