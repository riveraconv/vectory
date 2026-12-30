using System;
using Vectory.Circuit;

namespace Vectory.Ship;

// Parámetros de la salida del muro (velocidades en m/s, ángulos en radianes)
public struct WallExitSettings
{
	public float TurnRate;         // rad/s a los que resbala el morro
	public float MinAngle;         // con el morro contra el muro menos que esto, ya está paralela
	public float EaseAngle;        // los últimos radianes antes de MinAngle, cada vez más despacio
	public float FullSpeed;        // hasta esta velocidad real, entera
	public float EndSpeed;         // desde esta, nada
	public float SquareAngle;      // a menos de esto de la perpendicular, sale en el sentido de la marcha
	public float EngineAngle;      // con el morro contra el muro más que esto, el motor no pasa de la velocidad real
	public float EngineMinSpeed;   // tope mínimo del motor, para que pueda girar

	public static WallExitSettings Default => new()
	{
		TurnRate = ShipPhysicsDefaults.WallExitTurn * MathF.PI / 180f,
		MinAngle = ShipPhysicsDefaults.WallExitMinAngle * MathF.PI / 180f,
		EaseAngle = ShipPhysicsDefaults.WallExitEaseAngle * MathF.PI / 180f,
		FullSpeed = ShipPhysicsDefaults.WallExitFullSpeed / 3.6f,
		EndSpeed = ShipPhysicsDefaults.WallExitEndSpeed / 3.6f,
		SquareAngle = ShipPhysicsDefaults.WallExitSquareAngle * MathF.PI / 180f,
		EngineAngle = ShipPhysicsDefaults.FrontStartAngle * MathF.PI / 180f,
		EngineMinSpeed = ShipPhysicsDefaults.WallExitEngineMin / 3.6f
	};
}

// La salida con gas (spec docs/naves-9-colision.md, 4.2): apoyada de morro en el muro y despacio, el morro resbala por él
// hasta quedar paralelo. Sin recolocación, es lo que saca a la nave de un choque de frente. Lógica pura.
public static class WallExit
{
	// Lo que gira la nave en este paso (rad; positivo = a la izquierda, como el yaw). Rumbo en los ejes de la pista: a lo
	// largo y hacia la derecha. steer: +1 A, −1 D, 0 nada.
	public static float Turn(float headingAlong, float headingLateral, BarrierSide side, float steer, float speed,
		in WallExitSettings s, float dt)
	{
		float sign = side == BarrierSide.Right ? 1f : -1f;
		float angle = Angle(headingLateral, sign);
		if (angle <= s.MinAngle || speed >= s.EndSpeed)
			return 0f;

		float slow = s.EndSpeed > s.FullSpeed ? Math.Clamp((s.EndSpeed - speed) / (s.EndSpeed - s.FullSpeed), 0f, 1f) : 1f;
		float ease = s.EaseAngle > 0f ? MathF.Min(1f, (angle - s.MinAngle) / s.EaseAngle) : 1f;

		// Hacia el sentido de la marcha se gira a la izquierda en el muro derecho, y al revés en el izquierdo
		float direction;
		if (steer != 0f)
			direction = MathF.Sign(steer);
		else if (headingAlong >= 0f || angle > MathF.PI / 2f - s.SquareAngle)
			direction = sign;
		else
			direction = -sign;
		return direction * s.TurnRate * slow * ease * dt;
	}

	// Tope de la velocidad del motor con el morro contra el muro (infinito: sin tope). Si no, sigue subiendo con la nave
	// parada y sale disparada al librarse. forwardSpeed: la velocidad real hacia el morro.
	public static float EngineLimit(float headingLateral, BarrierSide side, float forwardSpeed, in WallExitSettings s) =>
		Angle(headingLateral, side == BarrierSide.Right ? 1f : -1f) > s.EngineAngle
			? MathF.Max(s.EngineMinSpeed, forwardSpeed)
			: float.PositiveInfinity;

	// Ángulo del morro con el muro; positivo = apunta contra él
	private static float Angle(float headingLateral, float sign) => MathF.Asin(Math.Clamp(headingLateral * sign, -1f, 1f));
}
