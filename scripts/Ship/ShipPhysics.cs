using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// Valores por defecto de la física común a todas las naves, en las unidades del Inspector del Player (km/h y grados).
// Son los únicos: de aquí salen los [Export] del Player y ShipPhysicsSettings.Default.
public static class ShipPhysicsDefaults
{
	// Boost (MaxCharges y SpeedGain están en BoostTuning)
	public const int BoostInitialCharges = 0;
	public const float BoostRechargeTime = 35f;
	public const float BoostRampTime = 0.5f;
	public const float BoostHoldTime = 2f;
	public const float BoostCooldown = 10f;

	// Derrape
	public const float DriftEnterSpeed = 120f;
	public const float DriftExitSpeed = 60f;
	public const float DriftGrip = 0f;
	public const float DriftCountersteerGrip = 0.5f;
	public const float DriftTurnMultiplier = 1.4f;
	public const float DriftFixedLoss = 5f;
	public const float DriftSlipLoss = 10f;
	public const float DriftAcceleration = 0.5f;
	public const float DriftMaxSlipAngle = 60f;
	public const float DriftGripRecoveryTime = 3f;

	// Vuelo
	public const float Gravity = 14f;
	public const float AirTurn = 0.3f;
	public const float LandingSpeedLoss = 0.1f;

	// Pendiente y peralte
	public const float SlopeReference = 10f;
	public const float SlopeEffectAmount = 0.3f;
	public const float BankGripBonus = 0.4f;
	public const float BankTurnBonus = 0.15f;
	public const float BankReference = 25f;
	public const float BankMax = 35f;

	// Colisiones
	public const float ImpactMediumSpeed = 30f;
	public const float ImpactStrongSpeed = 90f;
	public const float GrazeStraighten = 0.3f;
	public const float GrazeEntryLoss = 0.04f;
	public const float GrazeFriction = 20f;
	public const float MediumRestitution = 0.4f;
	public const float StrongRestitution = 0.5f;
	public const float MediumSpeedLoss = 0.2f;
	public const float StrongSpeedLoss = 0.45f;
	public const float RecoveryDuration = 1f;
	public const float RecoveryControl = 0.5f;
	public const float ImpactCooldown = 0.3f;
	public const float TailAngle = 1f;
	public const float ContactTolerance = 0.1f;

	// De frente contra el muro y salida con gas (spec docs/naves-9-colision.md, 4)
	public const float FrontStartAngle = 35f;
	public const float FrontFullAngle = 70f;
	public const float FrontRestitution = 0.08f;
	public const float FrontMediumLoss = 0.75f;
	public const float FrontStrongLoss = 0.9f;
	public const float WallExitTurn = 80f;
	public const float WallExitMinAngle = 1.5f;
	public const float WallExitEaseAngle = 11.5f;
	public const float WallExitFullSpeed = 60f;
	public const float WallExitEndSpeed = 100f;
	public const float WallExitSquareAngle = 5f;
	public const float WallExitEngineMin = 36f;
}

// Parámetros de un paso de ShipPhysics, con las velocidades en m/s y los ángulos en radianes.
// El Player los rellena cada paso desde el Inspector; sin escena se usa Default.
public struct ShipPhysicsSettings
{
	private const float KmhPerMs = 3.6f;
	private const float DegToRad = MathF.PI / 180f;

	public BoostTuning Boost;
	public DriftTuning Drift;
	public SlopeSettings Slope;
	public BankGripSettings BankGrip;
	public BarrierCollisionSettings Collision;
	public WallExitSettings WallExit;
	public CrashSettings Crash;
	public VerticalSettings Vertical;
	public float AirTurn;            // giro en el aire respecto al normal
	public float LandingSpeedLoss;   // fracción de velocidad que se pierde al aterrizar
	public float RecoveryDuration;   // segundos de control reducido tras un impacto fuerte
	public float RecoveryControl;    // giro y aceleración al empezar la corrección

	public static ShipPhysicsSettings Default => new()
	{
		Boost = new BoostTuning
		{
			MaxCharges = BoostTuning.DefaultMaxCharges,
			InitialCharges = ShipPhysicsDefaults.BoostInitialCharges,
			RechargeTime = ShipPhysicsDefaults.BoostRechargeTime,
			SpeedGain = BoostTuning.DefaultSpeedGainKmh / KmhPerMs,
			RampDuration = ShipPhysicsDefaults.BoostRampTime,
			HoldDuration = ShipPhysicsDefaults.BoostHoldTime,
			Cooldown = ShipPhysicsDefaults.BoostCooldown
		},
		Drift = new DriftTuning
		{
			Enabled = true,
			EnterSpeed = ShipPhysicsDefaults.DriftEnterSpeed / KmhPerMs,
			ExitSpeed = ShipPhysicsDefaults.DriftExitSpeed / KmhPerMs,
			Grip = ShipPhysicsDefaults.DriftGrip,
			CountersteerGrip = ShipPhysicsDefaults.DriftCountersteerGrip,
			TurnMultiplier = ShipPhysicsDefaults.DriftTurnMultiplier,
			FixedLoss = ShipPhysicsDefaults.DriftFixedLoss / KmhPerMs,
			SlipLoss = ShipPhysicsDefaults.DriftSlipLoss / KmhPerMs,
			AccelerationFactor = ShipPhysicsDefaults.DriftAcceleration,
			MaxSlipAngle = ShipPhysicsDefaults.DriftMaxSlipAngle * DegToRad,
			GripRecoveryTime = ShipPhysicsDefaults.DriftGripRecoveryTime
		},
		Slope = new SlopeSettings
		{
			ReferenceAngle = ShipPhysicsDefaults.SlopeReference * DegToRad,
			Effect = ShipPhysicsDefaults.SlopeEffectAmount
		},
		BankGrip = new BankGripSettings
		{
			GripBonus = ShipPhysicsDefaults.BankGripBonus,
			TurnBonus = ShipPhysicsDefaults.BankTurnBonus,
			ReferenceBank = ShipPhysicsDefaults.BankReference * DegToRad,
			MaxBank = ShipPhysicsDefaults.BankMax * DegToRad
		},
		Collision = BarrierCollisionSettings.Default,
		WallExit = WallExitSettings.Default,
		Crash = CrashSettings.Default,
		Vertical = new VerticalSettings
		{
			Gravity = ShipPhysicsDefaults.Gravity,
			Hover = Track.ShipHover
		},
		AirTurn = ShipPhysicsDefaults.AirTurn,
		LandingSpeedLoss = ShipPhysicsDefaults.LandingSpeedLoss,
		RecoveryDuration = ShipPhysicsDefaults.RecoveryDuration,
		RecoveryControl = ShipPhysicsDefaults.RecoveryControl
	};
}

// Un paso de física completo de una nave sobre la pista, sin nodos: boost, corrección tras un impacto, pendiente y
// peralte, dinámica, barreras y capa vertical, en ese orden. Lo usan el Player y lo que simule una nave sin escena.
//
// Un paso son dos llamadas, porque en medio alguien mueve la nave: BeginStep calcula la velocidad, quien la usa
// la aplica a la posición (el Player con MoveAndSlide) y AfterMove resuelve barreras y altura con la posición ya movida.
// Move hace las dos, con el movimiento en línea recta que da MoveAndSlide sin nada contra lo que chocar.
// Lógica pura: no depende de Godot.
public sealed class ShipPhysics
{
	public ShipDynamics Dynamics { get; } = new();
	public ShipBoost Boost { get; } = new();
	public ImpactRecovery Recovery { get; } = new();
	public ShipVertical Vertical { get; } = new();
	public SpinState Spin { get; } = new();   // giro y agarre que dejan los golpes

	private readonly BarrierCollision _collision = new();
	private TrackFrame _frame;
	private float _barrierOffset;

	// Los del último paso, para volver a pasar la barrera tras un choque con otra nave
	private float _halfWidth;
	private HullShape _shape;
	private ShipPhysicsSettings _settings = ShipPhysicsSettings.Default;

	// Superficie de la pista bajo la nave en el último paso (sin circuito: ninguna, la nave no sube ni baja)
	public bool HasSurface { get; private set; }
	public SurfacePoint Surface { get; private set; }

	// Contacto con la barrera en el último paso
	public BarrierTouch LastBarrierTouch { get; private set; }

	// Lo que ha cambiado la velocidad del motor en el último paso (m/s²): gas, freno, boost y pérdidas, sin los golpes. En el
	// aire, 0. Solo para lo que se ve
	public float MotorAcceleration { get; private set; }

	// Del eje de la pista a cada barrera (m)
	public float BarrierOffset => _barrierOffset;

	// Con false (panel de pruebas), la barrera usa el semiancho fijo en lugar del contorno del casco
	public bool UseHull { get; set; } = true;

	private HullShape ActiveShape => UseHull ? _shape : null;

	// Con false (panel de pruebas), los golpes son los de antes: el morro salta contra el muro y entre naves no gira
	private bool _useCrash = true;
	public bool UseCrash
	{
		get => _useCrash;
		set
		{
			_useCrash = value;
			if (!value)
				ClearCrash();
		}
	}

	private const float ForwardSpeed = 10f;   // m/s a lo largo de la pista desde los que ya va hacia delante tras un golpe

	// Lo que los golpes le han hecho al casco dibujado y aún no ha recogido nadie
	private HullKick _hullKick;
	private CameraKick _cameraKick;

	// El golpe fuerte que ha recibido en este paso: el que destruye la nave (spec docs/naves-13-destruccion.md, 5.1). Con CRASH apagado o
	// sin contorno (panel de pruebas) no lo hay
	public CrashImpulse? LastStrongHit { get; private set; }

	// Los ajustes de los choques del último paso
	public CrashSettings Crash => _settings.Crash;

	// Metros del casco a la barrera más cercana con el rumbo de ahora (0: tocándola) y de qué lado está (−1 izquierda, +1
	// derecha). halfWidth: el semiancho, para una nave sin contorno. Sin circuito, lejos de todo.
	public float WallDistance(float halfWidth, out int side)
	{
		side = 1;
		if (!HasSurface)
			return Vectory.Audio.WallGap.Far;
		HullShape shape = ActiveShape;
		if (shape == null)
		{
			side = Vectory.Audio.WallGap.Side(Surface.Lateral);
			return Vectory.Audio.WallGap.Gap(Surface.Lateral, _barrierOffset, halfWidth);
		}
		(float along, float lateral) = OnTrack(Dynamics.Forward);
		float right = _barrierOffset - Surface.Lateral - HullReach.Reach(shape, along, lateral, 1f, out _);
		float left = _barrierOffset + Surface.Lateral - HullReach.Reach(shape, along, lateral, -1f, out _);
		side = left < right ? -1 : 1;
		return MathF.Max(0f, MathF.Min(left, right));
	}

	// Un vector en planta, en los ejes de la pista bajo la nave: a lo largo y hacia la derecha
	private (float Along, float Lateral) OnTrack(Vector2 v)
	{
		FramePoint f = Surface.Frame;
		return (v.X * f.PlanTangent.X + v.Y * f.PlanTangent.Z, v.X * f.PlanRight.X + v.Y * f.PlanRight.Z);
	}

	// Circuito sobre el que conduce (null = ninguno: sin barreras ni superficie)
	public void SetTrack(TrackFrame frame, float barrierOffset)
	{
		_frame = frame;
		_barrierOffset = barrierOffset;
	}

	// Colocación: parada o avanzando a speed m/s, con el boost como al empezar, en el suelo
	public void Place(Vector3 position, float yaw, float speed, in BoostTuning boost)
	{
		Dynamics.Reset(yaw, speed);
		Boost.Reset(boost);
		_collision.Reset();
		Recovery.Cancel();
		ClearCrash();
		Settle(position);
	}

	// Sin nada de los golpes: ni giro, ni agarre perdido, ni impulso del casco o de la cámara
	public void ClearCrash()
	{
		Spin.Reset();
		_collision.ClearHeadOn();
		_hullKick = default;
		_cameraKick = default;
		LastStrongHit = null;
	}

	// Golpe medio o fuerte que cuenta, contra el muro o contra otra nave: el giro empieza en el paso siguiente. Devuelve si
	// empieza un siniestro
	public bool Hit(in CrashImpulse impulse)
	{
		if (!UseCrash)
			return false;
		if (impulse.Level == ImpactLevel.Strong)
			LastStrongHit = impulse;
		bool wreck = Spin.Hit(impulse, _settings.Crash, HasSurface);
		_hullKick = _hullKick.With(HullKick.From(impulse, wreck));
		_cameraKick = _cameraKick.With(CameraKick.From(impulse, Dynamics.Right, Dynamics.Forward, wreck));
		return wreck;
	}

	// Aplica ya los golpes del paso anterior, sin esperar a BeginStep: así quien decide las órdenes sabe si está en trompo
	public void TakeHits() => TakeHits(_settings.Crash);

	private void TakeHits(in CrashSettings s)
	{
		if (Spin.Begin(s))
			Launch(s.WreckJump);
	}

	// Salto del siniestro, respecto a la pista: en una cuesta sube y tarda en caer lo mismo que en llano
	private void Launch(float speed) =>
		Vertical.Launch(speed, HasSurface ? ShipVertical.SurfaceVerticalSpeed(Surface.Frame.Normal, Dynamics.Velocity) : 0f);

	// Lo que tiene que notar el casco dibujado desde la última vez. Una sola vez
	public HullKick TakeHullKick()
	{
		HullKick kick = _hullKick;
		_hullKick = default;
		return kick;
	}

	// Ídem la cámara (solo la mira tu nave)
	public CameraKick TakeCameraKick()
	{
		CameraKick kick = _cameraKick;
		_cameraKick = default;
		return kick;
	}

	// La nave acaba de ser destruida: nada de lo que hacía sigue (ni boost, ni derrape, ni el trompo o el siniestro que empezara).
	// El golpe de este paso se sigue viendo y oyendo, como un fuerte de siempre
	public void Destroy()
	{
		Boost.CancelImpulse();
		Recovery.Cancel();
		ClearCrash();
		Vector2 velocity = Dynamics.Velocity;
		Dynamics.Reset(Dynamics.Yaw);
		Dynamics.SetVelocity(velocity);
		MotorAcceleration = 0f;
		LastBarrierTouch = LastBarrierTouch with { IsWreck = false };
	}

	// Un paso de la nave destruida, que mueve DestroyedBody: aquí solo queda dónde está y a qué velocidad va
	public void FollowDestroyed(Vector3 position, Vector3 velocity)
	{
		Dynamics.SetVelocity(new Vector2(velocity.X, velocity.Z));
		LastBarrierTouch = default;
		Settle(position);
	}

	private void Settle(Vector3 position)
	{
		Vertical.Reset(position.Y);
		UpdateSurface(position);
	}

	// Un paso entero, moviendo en línea recta
	public void Move(ref Vector3 position, in ShipInput input, bool boostPressed, bool canDrive, in ShipTuning baseTuning,
		float halfWidth, in ShipPhysicsSettings s, float dt, HullShape shape = null)
	{
		BeginStep(input, boostPressed, canDrive, baseTuning, s, dt);
		Vector2 velocity = Dynamics.Velocity;
		position += new Vector3(velocity.X, 0f, velocity.Y) * dt;
		AfterMove(ref position, velocity, false, halfWidth, s, dt, shape);
	}

	// Primera parte del paso: boost y dinámica. Deja en Dynamics.Velocity la velocidad con la que mover la nave.
	// Sin carrera en marcha (canDrive) no hay input ni boost (ni recarga).
	public void BeginStep(ShipInput input, bool boostPressed, bool canDrive, in ShipTuning baseTuning, in ShipPhysicsSettings s, float dt)
	{
		if (!canDrive)
			input = default;
		LastStrongHit = null;

		// Los golpes del paso anterior. En trompo no hay gas, freno, derrape ni boost, y se corta el que hubiera en marcha
		if (dt > 0f)
			TakeHits(s.Crash);
		bool spinning = Spin.Spinning;
		if (spinning)
		{
			input = Spin.Filter(input);
			boostPressed = false;
			Boost.CancelImpulse();
		}

		// En el aire, W y S no hacen nada (tampoco cortan el boost)
		bool airborne = Vertical.Airborne;
		if (airborne)
		{
			input.Accelerate = false;
			input.Brake = false;
		}

		float boostGain = 0f;
		if (canDrive)
		{
			if (boostPressed)
				Boost.TryActivate(s.Boost);
			if (input.Brake)
				Boost.CancelImpulse(braking: true);
			boostGain = Boost.Update(s.Boost, dt);
		}
		else
		{
			Boost.CancelImpulse();
		}

		// Tras un impacto fuerte, el giro y la aceleración van reducidos un momento.
		// En el suelo, la pendiente cambia la punta y la aceleración, y el peralte el agarre y el giro
		// (en llano los factores son 1); en el aire, sin W/S ni agarre y con el giro reducido.
		// Tras un golpe, además, resbala con menos agarre lateral y sigue girando sola (SpinState).
		Recovery.Update(dt);
		if (spinning)
		{
			Spinning(input, airborne, s, dt);
			return;
		}
		bool loose = dt > 0f && Spin.Loose;
		if (loose)
			Dynamics.SyncMotor();
		float speedBefore = Dynamics.Speed;
		float motorChange = 0f;
		if (airborne)
			Dynamics.StepAirborne(input, baseTuning, dt, boostGain, s.AirTurn, Recovery.Factor);
		else if (loose)
			motorChange = Dynamics.StepLoose(input, ApplyTrackSurface(baseTuning, s), s.Drift, dt, boostGain, Boost.IsImpulseActive,
				Recovery.Factor, Spin.Grip, s.Crash);
		else
			Dynamics.Step(input, ApplyTrackSurface(baseTuning, s), s.Drift, dt, boostGain, Boost.IsImpulseActive, Recovery.Factor);
		if (!loose)
			motorChange = Dynamics.Speed - speedBefore;
		if (dt > 0f)
			StepSpin(input, s, dt);
		if (Spin.Stray && !Spin.Loose && HasSurface && OnTrack(Dynamics.Velocity).Along > ForwardSpeed)
			Spin.Settled();
		LeaveWall(input, s.WallExit, dt);
		MotorAcceleration = dt > 0f && !airborne ? motorChange / dt : 0f;
	}

	// Trompo: solo gira y resbala, sin nada de lo que ayuda a conducir. La corrección dura todo el trompo y lo suyo después
	private void Spinning(in ShipInput input, bool airborne, in ShipPhysicsSettings s, float dt)
	{
		float steer = (input.SteerLeft ? 1f : 0f) - (input.SteerRight ? 1f : 0f);
		Dynamics.StepSpin(Spin.TurnSpinning(steer, TouchedSide(out _), airborne, s.Crash, dt), airborne, s.Crash, dt);
		Recovery.Duration = s.RecoveryDuration;
		Recovery.MinFactor = s.RecoveryControl;
		Recovery.Start();
		MotorAcceleration = 0f;
	}

	// El giro del golpe y lo que se endereza al empezar un roce, sin tocar la velocidad real, y el agarre que vuelve
	private void StepSpin(in ShipInput input, in ShipPhysicsSettings s, float dt)
	{
		float turn = Spin.Turn((input.SteerLeft ? 1f : 0f) - (input.SteerRight ? 1f : 0f), s.Crash, dt);
		if (turn != 0f)
			Dynamics.TurnBy(turn);
		if (!Spin.Loose)
			return;
		Spin.RecoverGrip(Dynamics.CanSettle(s.Drift), s.Crash, dt);
		if (!Spin.Loose)
			Dynamics.SyncMotor();
	}

	// Con gas y el morro contra el muro, resbala hasta quedar paralela. Con el rumbo ya cambiado, la barrera de este mismo
	// paso usa el alcance bueno. No la reduce la corrección tras un fuerte. En el aire no hay gas, así que no actúa
	private void LeaveWall(in ShipInput input, in WallExitSettings s, float dt)
	{
		if (!input.Accelerate || !HasSurface || !TouchedSide(out BarrierSide side))
			return;
		(float along, float lateral) = OnTrack(Dynamics.Forward);
		float steer = (input.SteerLeft ? 1f : 0f) - (input.SteerRight ? 1f : 0f);
		Dynamics.TurnBy(WallExit.Turn(along, lateral, side, steer, Dynamics.RealSpeed, s, dt));
	}

	// El muro que está tocando, si toca alguno
	private bool TouchedSide(out BarrierSide side)
	{
		side = _collision.Touching(BarrierSide.Right) ? BarrierSide.Right : BarrierSide.Left;
		return _collision.Touching(side);
	}

	// Segunda parte, con la nave ya movida: velocity es la que resulta de moverla y collided, si chocó contra algo.
	// Barreras (también en el aire: la barrera es infinitamente alta) y capa vertical. shape: el contorno del casco
	// (null: contra la barrera cuenta el semiancho fijo).
	public void AfterMove(ref Vector3 position, Vector2 velocity, bool collided, float halfWidth, in ShipPhysicsSettings s, float dt,
		HullShape shape = null)
	{
		Dynamics.SetVelocity(velocity);
		_halfWidth = halfWidth;
		_shape = shape;
		_settings = s;

		UpdateSurface(position);
		ApplyBarriers(ref position, halfWidth, s, dt);
		if (HasSurface && !Spin.Spinning && TouchedSide(out BarrierSide side))
			Dynamics.LimitSpeed(WallExit.EngineLimit(OnTrack(Dynamics.Forward).Lateral, side,
				Vector2.Dot(Dynamics.Velocity, Dynamics.Forward), s.WallExit));

		// Si choca contra algo, el motor también pierde velocidad
		if (collided)
			Dynamics.AbsorbCollision();

		UpdateVertical(ref position, s, dt);
	}

	// Golpe con otra nave (spec docs/rivales-3-contacto.md, 3.3), después de AfterMove: empujón y pérdidas en la velocidad
	// y en el motor; un medio o fuerte corta el derrape y un fuerte empieza la corrección. El boost no se toca.
	public void ApplyShipContact(Vector2 velocityChange, float speedScale, float speedLoss, bool endDrift, bool startRecovery,
		float recoveryDuration, float recoveryControl)
	{
		Dynamics.ApplyContact(velocityChange, speedScale, speedLoss);
		if (endDrift)
			Dynamics.EndDrift();
		if (startRecovery)
		{
			Recovery.Duration = recoveryDuration;
			Recovery.MinFactor = recoveryControl;
			Recovery.Start();
		}
	}

	// Con la nave ya separada de otra: la barrera otra vez, sin que pase tiempo (así ninguna nave queda dentro de ella
	// ni un paso). Si el primer paso por la barrera tuvo un impacto que cuenta, no se pierde: un contacto nuevo aquí
	// cae dentro de su espera. La altura la ajusta el paso siguiente.
	public void AfterContactMove(ref Vector3 position)
	{
		BarrierTouch first = LastBarrierTouch;
		UpdateSurface(position);
		ApplyBarriers(ref position, _halfWidth, _settings, 0f);
		BarrierTouch second = LastBarrierTouch;
		if (first.IsNewImpact && !second.IsNewImpact)
			LastBarrierTouch = first;
		else if (first.Contact && !second.Contact)
			LastBarrierTouch = first with { Lateral = second.Lateral };
		else if (first.IsStart)
			LastBarrierTouch = second with { IsStart = true };
	}

	// Superficie bajo la nave en su posición actual (en planta)
	private void UpdateSurface(Vector3 position)
	{
		HasSurface = _frame != null;
		if (HasSurface)
			Surface = _frame.SurfaceUnder(position.X, position.Z, position.Y);
	}

	// Pendiente (punta y aceleración) y peralte (agarre y giro) de la superficie bajo la nave, sobre los
	// parámetros que ya llevan el daño. La pendiente es la del eje en el sentido de la marcha (según hacia
	// dónde apunta la nave respecto al eje); el peralte cuenta según el giro actual.
	private ShipTuning ApplyTrackSurface(ShipTuning t, in ShipPhysicsSettings s)
	{
		if (!HasSurface)
			return t;

		FramePoint f = Surface.Frame;
		var tangent = new Vector2(f.PlanTangent.X, f.PlanTangent.Z);
		float direction = Vector2.Dot(Dynamics.Forward, tangent) >= 0f ? 1f : -1f;
		float slope = direction * MathF.Atan(f.Slope);
		float slopeFactor = SlopeEffect.Factor(slope, s.Slope);
		t.MaxSpeed *= slopeFactor;
		t.Acceleration *= slopeFactor;

		t.LateralGrip *= BankGrip.GripFactor(f.Bank, Dynamics.Steer, true, s.BankGrip);
		t.TurnRate *= BankGrip.TurnFactor(f.Bank, Dynamics.Steer, true, s.BankGrip);
		return t;
	}

	// Altura de la nave: en el suelo, a la altura de vuelo sobre la superficie; en el aire, con la gravedad.
	// Al aterrizar: velocidad contra la superficie fuera y la pérdida, si la hay. Sin daño ni impacto contra la barrera. En un
	// siniestro, cada caída tiene su pérdida, un golpe en la cámara y, la primera, un bote.
	private void UpdateVertical(ref Vector3 position, in ShipPhysicsSettings s, float dt)
	{
		if (!HasSurface)
			return;

		FramePoint f = Surface.Frame;
		var sample = new SurfaceSample(Surface.SurfaceY, f.Normal, new Vector2(f.PlanTangent.X, f.PlanTangent.Z), f.Curvature);
		WreckState wreck = Spin.Wreck;
		Vector2 velocity = Vertical.Update(dt, sample, Dynamics.Velocity, s.Vertical, wreck.Active);

		if (Vertical.Landed || Vertical.Crashed)
		{
			float keep = 1f - Math.Clamp(Vertical.Crashed ? s.Crash.WreckLandingLoss : s.LandingSpeedLoss, 0f, 1f);
			Dynamics.SetVelocity(velocity * keep);
			if (keep < 1f)
				Dynamics.ReduceSpeed(Dynamics.Speed * (1f - keep));
		}

		if (Vertical.Crashed)
		{
			_cameraKick = _cameraKick.With(CameraKick.Fall);
			if (wreck.Land())
				Launch(s.Crash.WreckBounce);
		}
		else if (Vertical.Airborne)
		{
			float climb = Vertical.VerticalSpeed - ShipVertical.SurfaceVerticalSpeed(f.Normal, Dynamics.Velocity);
			wreck.Fly(Vertical.Height - (Surface.SurfaceY + s.Vertical.Hover), climb, s.Vertical.Gravity, dt);
		}
		else
		{
			wreck.Slide();
		}

		position.Y = Vertical.Height;
	}

	// Barreras (BarrierCollision): con la posición ya movida, se mira el desplazamiento lateral sobre la
	// superficie respecto al punto del eje bajo la nave. Si toca, la nave vuelve justo al límite (solo la
	// parte lateral de la posición, a lo largo del lado de la superficie) y se aplican el roce o el rebote
	// a la velocidad, la dirección y la velocidad del motor. Igual en el aire.
	// El boost no se toca: las pérdidas se aplican sobre la velocidad que lleve, también con impulso.
	private void ApplyBarriers(ref Vector3 position, float halfWidth, in ShipPhysicsSettings s, float dt)
	{
		if (!HasSurface)
		{
			LastBarrierTouch = default;
			return;
		}

		SurfacePoint surface = Surface;
		FramePoint f = surface.Frame;
		var tangent = new Vector2(f.PlanTangent.X, f.PlanTangent.Z);
		var right = new Vector2(f.PlanRight.X, f.PlanRight.Z);
		Vector2 velocity = Dynamics.Velocity;
		Vector2 forward = Dynamics.Forward;

		var input = new BarrierContactInput
		{
			Lateral = surface.Lateral,
			HalfWidth = halfWidth,
			Shape = ActiveShape,
			BarrierOffset = _barrierOffset,
			VelocityAlong = Vector2.Dot(velocity, tangent),
			VelocityLateral = Vector2.Dot(velocity, right),
			HeadingAlong = Vector2.Dot(forward, tangent),
			HeadingLateral = Vector2.Dot(forward, right),
			Crash = UseCrash,
			Grip = Spin.Grip
		};

		BarrierContactResult r = _collision.Resolve(input, s.Collision, s.Crash, dt);
		if (!r.Contact)
		{
			LastBarrierTouch = new BarrierTouch(false, r.Side, r.Level, r.IsNewImpact, f.Distance, surface.Lateral);
			return;
		}

		// Con contorno, el contacto es donde está el punto del casco que toca; sin él, a la altura del centro de la nave
		bool onHull = input.Shape != null;
		float contactDistance = f.Distance;
		if (onHull)
		{
			Vector2 p = Dynamics.Right * r.HullPoint.X + forward * r.HullPoint.Y;
			contactDistance = _frame.SurfaceUnder(position.X + p.X, position.Z + p.Y, position.Y).Distance;
		}
		LastBarrierTouch = new BarrierTouch(true, r.Side, r.Level, r.IsNewImpact, contactDistance, surface.Lateral, onHull, r.HullPoint, r.IsStart);
		bool wreck = false;

		// En planta, el lateral sobre la superficie avanza a lo largo de la parte horizontal de su lado (en llano, Right)
		float correction = r.Lateral - surface.Lateral;
		position.X += f.Right.X * correction;
		position.Z += f.Right.Z * correction;
		UpdateSurface(position);

		Vector2 newVelocity = tangent * r.VelocityAlong + right * r.VelocityLateral;
		Vector2 newForward = tangent * r.HeadingAlong + right * r.HeadingLateral;
		float yaw = MathF.Atan2(-newForward.X, -newForward.Y);
		Dynamics.ApplyImpact(newVelocity, yaw, r.SpeedScale, r.SpeedLoss);

		// El morro no salta: lo giran el golpe y el enderezado del roce en los pasos siguientes. Sin contorno no se sabe dónde
		// toca, así que el golpe no gira la nave
		if (r.Straighten != 0f)
			Spin.Straighten(r.Straighten);
		if (UseCrash && onHull && r.IsNewImpact)
		{
			Vector2 impulse = tangent * r.ImpulseAlong + right * r.ImpulseLateral;
			wreck = Hit(new CrashImpulse(r.HullPoint, new Vector2(Vector2.Dot(impulse, Dynamics.Right), Vector2.Dot(impulse, forward)),
				r.PerpendicularSpeed, r.Level, r.Front));
		}
		if (wreck)
			LastBarrierTouch = LastBarrierTouch with { IsWreck = true };

		// Un impacto medio o fuerte corta el derrape (el roce no)
		if (r.IsNewImpact && r.Level != ImpactLevel.Graze)
			Dynamics.EndDrift();

		if (r.IsNewImpact && r.Level == ImpactLevel.Strong)
		{
			Recovery.Duration = s.RecoveryDuration;
			Recovery.MinFactor = s.RecoveryControl;
			Recovery.Start();
		}
	}
}

// Contacto de la nave con la barrera en un paso de física: lado, nivel, si es un impacto medio o fuerte
// que cuenta, punto del eje (m desde la meta) y desplazamiento lateral antes de corregirlo.
// OnHull: el contacto sale del contorno del casco; entonces AxisDistance es la del punto que toca y HullPoint, ese punto en
// los ejes de la nave (x a la derecha; f hacia el morro). IsStart: el contacto empieza en este paso. Sin contorno, AxisDistance es la del centro de la nave.
// IsWreck: el impacto ha empezado un siniestro.
public readonly record struct BarrierTouch(
	bool Contact, BarrierSide Side, ImpactLevel Level, bool IsNewImpact, float AxisDistance, float Lateral,
	bool OnHull = false, Vector2 HullPoint = default, bool IsStart = false, bool IsWreck = false);
