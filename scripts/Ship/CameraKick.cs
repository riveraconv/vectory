using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// El golpe en la cámara (spec docs/naves-12-choques.md, 9.2): la velocidad que recibe (m/s, en el mundo), contra el golpe y un
// poco hacia arriba, y la del giro sobre la vista (rad/s). Lógica pura.
public readonly record struct CameraKick(Vector3 Velocity, float Roll)
{
	public const float MediumPush = 10.8f, StrongPush = 27f, WreckPush = 41.4f;
	public const float MediumRoll = 0.7f, StrongRoll = 1.5f;
	public const float Lift = 0.25f;   // hacia arriba, del empujón
	public const float FallPush = 9f;  // hacia abajo, en cada caída de un siniestro

	public static CameraKick Fall => new(new Vector3(0f, -FallPush, 0f), 0f);

	// right y forward: los de la nave, en planta
	public static CameraKick From(in CrashImpulse hit, Vector2 right, Vector2 forward, bool wreck = false)
	{
		bool strong = hit.Level == ImpactLevel.Strong;
		float push = wreck ? WreckPush : strong ? StrongPush : MediumPush;
		float length = hit.Force.Length();
		Vector2 against = length > 0f ? -hit.Force / length : Vector2.Zero;
		Vector2 plan = (right * against.X + forward * against.Y) * push;
		return new CameraKick(new Vector3(plan.X, push * Lift, plan.Y), against.X * (strong ? StrongRoll : MediumRoll));
	}

	// Varios golpes antes de que la cámara los note: se suman, sin pasar de uno fuerte (o del siniestro, si lo hay); hacia arriba
	// y hacia abajo, el mayor
	public CameraKick With(in CameraKick other)
	{
		var plan = new Vector2(Velocity.X + other.Velocity.X, Velocity.Z + other.Velocity.Z);
		float length = plan.Length();
		float cap = MathF.Max(StrongPush, MathF.Max(PlanOf(Velocity), PlanOf(other.Velocity)));
		if (length > cap)
			plan *= cap / length;
		float up = MathF.Max(0f, MathF.Max(Velocity.Y, other.Velocity.Y)), down = MathF.Min(0f, MathF.Min(Velocity.Y, other.Velocity.Y));
		return new CameraKick(new Vector3(plan.X, up + down, plan.Y), Math.Clamp(Roll + other.Roll, -StrongRoll, StrongRoll));
	}

	private static float PlanOf(Vector3 v) => new Vector2(v.X, v.Z).Length();
}
