using System;
using Vectory.Circuit;

namespace Vectory.Ship;

// Lo que queda de los golpes en una nave (spec docs/naves-12-choques.md, 3.3, 4.1 y 5): el giro que lleva aparte del timón, el
// agarre lateral que le falta por recuperar, si está en trompo y lo que aún tiene que enderezarse tras empezar un roce.
// Los golpes de un paso (muro y otras naves, en cualquier orden) se juntan y se aplican una sola vez, al empezar el siguiente.
// Lógica pura.
public sealed class SpinState
{
	private const float MinRate = 0.01f;         // rad/s: por debajo, ya no gira
	private const float MinStraighten = 1e-4f;   // rad

	private float _hitTurn;
	private float _hitCap;
	private bool _hit;
	private bool _strong;
	private float _straighten;

	// Giro que ha dejado el golpe (rad/s, positivo a la izquierda)
	public float Rate { get; private set; }

	// Agarre lateral que queda, de 0 a 1
	public float Grip { get; private set; } = 1f;

	// Resbalando tras un golpe: la nave da el paso sin agarre (ShipDynamics.StepLoose). Sigue un poco más allá de recuperarlo
	// si aún va hacia atrás, para que no haya ningún salto al volver a la conducción de siempre
	public bool Loose { get; private set; }

	// Tras un golpe, hasta que vuelve a ir hacia delante por la pista: los rivales la esquivan si se queda parada
	public bool Stray { get; private set; }

	// En trompo: la nave no obedece más que A y D y resbala sin agarre (ShipDynamics.StepSpin) hasta que deja de girar
	public bool Spinning { get; private set; }

	// Trompos y golpes que cuentan desde que existe (Reset no los quita)
	public int Spins { get; private set; }
	public int Hits { get; private set; }

	// De las órdenes, las que hace la nave: en trompo, solo A y D
	public ShipInput Filter(in ShipInput input) =>
		Spinning ? new ShipInput { SteerLeft = input.SteerLeft, SteerRight = input.SteerRight } : input;

	// Ya va hacia delante
	public void Settled() => Stray = false;

	public void Reset()
	{
		_hitTurn = 0f;
		_hitCap = 0f;
		_hit = false;
		_strong = false;
		_straighten = 0f;
		Rate = 0f;
		Grip = 1f;
		Spinning = false;
		Loose = false;
		Stray = false;
	}

	public void Hit(in CrashImpulse impulse, in CrashSettings s)
	{
		_hit = true;
		_strong |= impulse.Level == ImpactLevel.Strong;
		Stray = true;
		_hitTurn += CrashSpin.Turn(impulse, s);
		_hitCap = MathF.Max(_hitCap, CrashSpin.Cap(impulse, s));
		Grip = MathF.Min(Grip, CrashSpin.Grip(impulse, s));
		Loose |= Grip < 1f;
	}

	// Empieza un roce de morro: lo que hay que girar (rad), que se reparte
	public void Straighten(float angle) => _straighten += angle;

	// Al empezar el paso: los golpes del anterior, juntos. Un fuerte que la deja girando deprisa empieza un trompo
	public void Begin(in CrashSettings s)
	{
		if (!_hit)
			return;
		Rate = Math.Clamp(Rate * (Spinning ? s.SpinCarry : s.Carry) + _hitTurn, -_hitCap, _hitCap);
		Hits++;
		if (_strong && !Spinning && MathF.Abs(Rate) > s.SpinFrom)
		{
			Spinning = true;
			Spins++;
			_straighten = 0f;
		}
		if (Spinning)
			Grip = 0f;
		_hit = false;
		_strong = false;
		_hitTurn = 0f;
		_hitCap = 0f;
	}

	// Lo que gira el morro en este paso (rad). steer: +1 A, −1 D; girando en contra, el giro se frena antes
	public float Turn(float steer, in CrashSettings s, float dt)
	{
		float angle = 0f;
		if (Rate != 0f)
		{
			float damping = steer * Rate < 0f ? s.CounterDamping : s.Damping;
			float keep = MathF.Exp(-damping * dt);
			angle = Rate * (1f - keep) / damping;
			Rate *= keep;
			if (MathF.Abs(Rate) < MinRate)
				Rate = 0f;
		}
		if (_straighten != 0f)
		{
			float part = MathF.Abs(_straighten) < MinStraighten ? _straighten : _straighten * (1f - MathF.Exp(-dt / s.StraightenTime));
			angle += part;
			_straighten -= part;
		}
		return angle;
	}

	// Ídem en trompo. Al dejar de girar se acaba, mire hacia donde mire; en el aire, no
	public float TurnSpinning(float steer, bool touchingWall, bool airborne, in CrashSettings s, float dt)
	{
		if (!(dt > 0f))
			return 0f;
		float share = airborne ? s.SpinAirShare : 1f;
		float before = Rate;
		float brake = (s.SpinBrake + s.SpinBrakeRate * MathF.Abs(before)) * share * dt;
		Rate = MathF.Sign(before) * MathF.Max(0f, MathF.Abs(before) - brake) + steer * s.SpinSteer * share * dt;
		if (touchingWall)
			Rate *= MathF.Exp(-s.SpinWallBrake * dt);
		float angle = Rate * dt;
		if (!airborne && (MathF.Abs(Rate) < s.SpinEnd || Rate * before < 0f))
		{
			Spinning = false;
			Rate = 0f;
			Grip = s.SpinExitGrip;
		}
		return angle;
	}

	// El agarre vuelve poco a poco. settled: la nave ya puede seguir con la conducción de siempre
	public void RecoverGrip(bool settled, in CrashSettings s, float dt)
	{
		Grip = MathF.Min(1f, Grip + dt / s.GripTime);
		if (Grip >= 1f && settled)
			Loose = false;
	}
}
