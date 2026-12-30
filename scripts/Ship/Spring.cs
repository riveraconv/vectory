using System;

namespace Vectory.Ship;

// Muelle amortiguado (spec docs/naves-8-movimiento.md, 2.2): X va hacia el objetivo con frecuencia omega (rad/s) y
// amortiguación damping (1 = sin rebote). Los pasos tienen que ser cortos: los reparte quien lo usa. Lógica pura.
public struct Spring
{
	public float X;
	public float Velocity;

	public void Step(float target, float omega, float damping, float dt)
	{
		Velocity += ((target - X) * omega * omega - 2f * damping * omega * Velocity) * dt;
		X += Velocity * dt;
	}

	// Suelto, hacia 0 y con damping menor que 1: la solución exacta, así que da lo mismo a cualquier fps
	public void Swing(float omega, float damping, float dt)
	{
		float decay = damping * omega;
		float rate = omega * MathF.Sqrt(1f - damping * damping);
		float keep = MathF.Exp(-decay * dt);
		(float sin, float cos) = MathF.SinCos(rate * dt);
		float x = X;
		X = keep * (x * cos + (Velocity + decay * x) / rate * sin);
		Velocity = keep * (Velocity * cos - (decay * Velocity + omega * omega * x) / rate * sin);
	}
}
