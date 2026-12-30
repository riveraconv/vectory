using System;
using Vectory.Ship;

namespace Vectory.Autopilot;

// Darse la vuelta (spec docs/naves-12-choques.md, 11): con el punto de mira muy lejos del morro, el piloto de siempre casi no
// gira (apunta con el seno del ángulo) y sigue acelerando. Aquí gira a fondo hacia el lado más corto, despacio, y mantiene el
// lado hasta que lo tiene delante. Conduciendo normal no actúa nunca. Lógica pura.
public sealed class SpinRecovery
{
	private const float StartAngle = 75f * MathF.PI / 180f;       // rad del morro al punto de mira
	private const float OppositeAngle = 170f * MathF.PI / 180f;   // desde aquí está justo detrás: hacia el centro de la pista
	private const float ThrottleBelow = 48f / 3.6f;               // m/s: parado no puede girar…
	private const float BrakeAbove = 60f / 3.6f;                  // …y deprisa no cabe

	private int _side;   // +1 izquierda, −1 derecha, 0 no actúa

	public bool Active => _side != 0;

	public void Reset() => _side = 0;

	// angle: del morro al punto de mira (rad, positivo a la izquierda). centerSide: hacia qué lado del morro queda el centro
	// de la pista (+1 izquierda, −1 derecha). Devuelve si se está dando la vuelta
	public bool Update(float angle, int centerSide)
	{
		float away = MathF.Abs(angle);
		if (away <= StartAngle)
			_side = 0;
		else if (_side == 0)
			_side = away >= OppositeAngle ? centerSide : MathF.Sign(angle);
		return _side != 0;
	}

	public ShipInput Drive(float motorSpeed) => new()
	{
		SteerLeft = _side > 0,
		SteerRight = _side < 0,
		Accelerate = motorSpeed < ThrottleBelow,
		Brake = motorSpeed > BrakeAbove
	};
}
