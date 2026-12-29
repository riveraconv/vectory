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
}
