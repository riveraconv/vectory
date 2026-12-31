using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// La nave tal como está dibujada (ejes: x derecha, y arriba, morro −z)
public readonly record struct DrawnPose(Vector3 Position, Quaternion Rotation);

// Con qué arranca la caída de una nave destruida, la tuya o un rival (spec docs/naves-13-destruccion.md, 5.1 y 17.2): sale de su
// física, de cómo está dibujada y del golpe. Y el golpe simulado de las teclas de depuración. Lógica pura.
public static class DestroyedLaunch
{
	private const float SimulatedClosing = 0.45f;            // parte de la velocidad que va contra el muro…
	private const float SimulatedMinClosing = 100f / 3.6f;   // …y la mínima, la de un fuerte
	private const float SimulatedReturn = 0.15f;             // lo que rebota

	// Antes de ShipPhysics.Destroy: con la velocidad que le ha dejado el golpe
	public static DestroyedStart From(ShipPhysics physics, in DrawnPose drawn, in CrashImpulse hit, bool wreck)
	{
		Vector2 plan = physics.Dynamics.Velocity;
		float vertical = physics.Vertical.Airborne ? physics.Vertical.VerticalSpeed
			: ShipVertical.SurfaceVerticalSpeed(physics.Surface.Frame.Normal, plan);
		return new DestroyedStart(drawn.Position, drawn.Rotation, new Vector3(plan.X, vertical, plan.Y),
			CrashSpin.Turn(hit, physics.Crash, wreck), hit.Force.X, hit.Closing, hit.Front, wreck);
	}

	// Contra el muro más cercano, con la esquina del morro de ese lado y como si fuera hacia él a 27 grados. halfWidth y front: los
	// de su choque. moving: además, le deja la velocidad que quedaría
	public static CrashImpulse Simulated(ShipPhysics physics, float halfWidth, float front, bool moving)
	{
		physics.WallDistance(halfWidth, out int side);
		ShipDynamics dynamics = physics.Dynamics;
		CrashSettings crash = physics.Crash;
		float speed = dynamics.RealSpeed, closing = MathF.Max(SimulatedMinClosing, speed * SimulatedClosing);
		float push = closing * (1f + 0.5f * crash.WallBounce);
		Vector3 planRight = physics.Surface.Frame.PlanRight;
		var right = new Vector2(planRight.X, planRight.Z);
		if (moving)
			dynamics.SetVelocity(dynamics.Velocity * (1f - crash.StrongLoss) - right * (side * closing * SimulatedReturn));
		// Los ejes de la nave, no los de la pista: si va al revés, el muro queda al otro lado
		float toWall = Vector2.Dot(dynamics.Right, right) >= 0f ? side : -side;
		return new CrashImpulse(new Vector2(toWall * halfWidth * 0.6f, front * 0.7f), new Vector2(-toWall * push, -push * 0.2f), closing,
			ImpactLevel.Strong, 0f);
	}
}
