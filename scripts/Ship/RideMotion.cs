using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// Lo que el movimiento en marcha mueve el casco dibujado, en los ejes de la nave: metros (derecha, arriba y hacia atrás) y
// radianes (inclinación y guiñada positivas a la izquierda, cabeceo positivo = morro arriba). Orden de giro YXZ
public readonly record struct RidePose(float Lateral, float Rise, float Back, float Roll, float Pitch, float Yaw)
{
	// 0 = a, 1 = b
	public static RidePose Lerp(in RidePose a, in RidePose b, float t) => new(
		Mix(a.Lateral, b.Lateral, t), Mix(a.Rise, b.Rise, t), Mix(a.Back, b.Back, t),
		Mix(a.Roll, b.Roll, t), Mix(a.Pitch, b.Pitch, t), Mix(a.Yaw, b.Yaw, t));

	public static RidePose operator +(in RidePose a, in RidePose b) =>
		new(a.Lateral + b.Lateral, a.Rise + b.Rise, a.Back + b.Back, a.Roll + b.Roll, a.Pitch + b.Pitch, a.Yaw + b.Yaw);

	public static RidePose operator *(in RidePose a, float f) =>
		new(a.Lateral * f, a.Rise * f, a.Back * f, a.Roll * f, a.Pitch * f, a.Yaw * f);

	private static float Mix(float a, float b, float t) => a + (b - a) * t;
}

// Lo que hace la nave en este paso
public struct RideInput
{
	public float Steer;      // giro de la nave (Dynamics.Steer), de −1 a 1, positivo a la izquierda
	public float Order;      // la tecla o la orden de giro, igual
	public float Speed;      // m/s reales
	public float TopSpeed;   // punta de la nave, m/s
	public bool Drifting;
	public float WallGap;    // m del costado de la nave a la barrera más cercana
	public float Height;     // m del origen de la nave a la pista
	public float Acceleration;          // m/s² del motor, sin los golpes: gas positivo, freno negativo
	public bool Boosting;               // impulso del boost en curso
	public int BoostStarts;             // impulsos empezados (ShipBoost.ImpulseStarts)
	public bool BoostBraked;            // el último impulso que acabó se canceló frenando
	public float SurfaceAcceleration;   // m/s² hacia arriba de la superficie bajo la nave: positiva en un valle; en el aire, −gravedad
	public bool Airborne;
	public float ClimbSpeed;            // en el aire, m/s hacia arriba respecto a la superficie
	public float LandingSpeed;          // si aterriza en este paso, su velocidad de caída (m/s)
	public float Slide;                 // m/s de lado, positivo a la derecha, mientras resbala en el suelo tras un golpe; si no, 0
	public float WreckTurn;             // vuelta de campana del siniestro, de 0 a 1 (WreckState.Turn)…
	public float WreckSide;             // …y hacia dónde: +1 a la izquierda

	// Lo que ha hecho la física en el paso que acaba de dar: tu nave y los rivales. y: la altura de la nave en el mundo ya puesta;
	// halfWidth: su semiancho, si choca sin contorno; hover: su altura normal sobre la pista
	public static RideInput From(ShipPhysics physics, float order, float topSpeed, float y, float halfWidth, float hover, float gravity)
	{
		ShipDynamics d = physics.Dynamics;
		ShipVertical vertical = physics.Vertical;
		ShipBoost boost = physics.Boost;
		bool surface = physics.HasSurface;
		bool airborne = surface && vertical.Airborne;
		WreckState wreck = physics.Spin.Wreck;
		FramePoint frame = physics.Surface.Frame;
		// Lo que sube o baja la superficie bajo la nave (m/s²); en el aire, la caída libre, así no salta al despegar
		float along = surface ? Vector2.Dot(d.Velocity, new Vector2(frame.PlanTangent.X, frame.PlanTangent.Z)) : 0f;
		return new RideInput
		{
			Steer = d.Steer,
			Order = physics.Spin.Spinning ? 0f : order,
			Speed = d.RealSpeed,
			TopSpeed = topSpeed,
			Drifting = d.Drifting,
			WallGap = physics.WallDistance(halfWidth, out _),
			Height = surface ? HeightOver(physics, y) : hover,
			Acceleration = physics.MotorAcceleration,
			Boosting = boost.IsImpulseActive,
			BoostStarts = boost.ImpulseStarts,
			BoostBraked = boost.LastImpulseEnd == BoostEnd.Braked,
			SurfaceAcceleration = airborne ? -gravity : frame.Curvature * along * along,
			// En un siniestro el morro no sigue el vuelo: gira sin parar y la vuelta ya lleva su cabeceo
			Airborne = airborne && !wreck.Active,
			ClimbSpeed = airborne ? vertical.VerticalSpeed - ShipVertical.SurfaceVerticalSpeed(frame.Normal, d.Velocity) : 0f,
			LandingSpeed = vertical.Landed ? vertical.LandingSpeed : 0f,
			Slide = physics.Spin.Grip < 1f && !airborne ? Vector2.Dot(d.Velocity, d.Right) : 0f,
			WreckTurn = wreck.Turn,
			WreckSide = wreck.Side
		};
	}

	// Altura perpendicular a la pista, con la y de este paso ya puesta: Surface.Height es de antes de subir o bajar
	public static float HeightOver(ShipPhysics physics, float y) => (y - physics.Surface.SurfaceY) * physics.Surface.Frame.Normal.Y;

	public static float OrderOf(in ShipInput input) => (input.SteerLeft ? 1f : 0f) - (input.SteerRight ? 1f : 0f);
}

// Ajustes del movimiento en marcha, los mismos para todas las naves (grupo «Ride» del Inspector del Player)
public struct RideSettings
{
	public float BankNormal;   // grados, al girar a fondo
	public float BankDrift;    // grados, en derrape
	public float Rebound;      // rebote de los muelles (el del morro no cambia) y latigazo: 1 = entero, 0 = sin ellos

	// 1 = entero, 0 = sin él
	public float Pitch;        // cabeceo y avance con gas y freno
	public float Boost;        // tirón y temblor del boost
	public float Life;         // vida a tope
	public float Suspension;   // crestas, valles y aterrizajes
	public float CrashWeight;  // peso del casco en los choques; no depende de RideAmount

	public static readonly RideSettings Default = new()
	{
		BankNormal = 25f,
		BankDrift = 33f,
		Rebound = 1f,
		Pitch = 1f,
		Boost = 1f,
		Life = 1f,
		Suspension = 1f,
		CrashWeight = CrashSettings.DefaultWeight
	};
}

// Movimiento en marcha del casco dibujado (spec docs/naves-8-movimiento.md, 3), una instancia por nave: inclinación con golpe y
// rebote, morro hacia dentro, deriva hacia fuera, latigazo al cambiar de lado, cola suelta en el derrape, cabeceo con gas y
// freno, tirón del boost, vida a tope, suspensión y altura mínima. Y el peso en los choques y la vuelta de campana del siniestro
// (spec docs/naves-12-choques.md, 6 y 8), aparte, que se suman al final: los topes de lo demás no los recortan.
// Qué hace cada nave sale de su ficha (RideProfile). No toca la física. Lógica pura.
public sealed class RideMotion
{
	// Paso máximo de los muelles (con 1/120 salían 0,6° de diferencia entre 60 y 240 fps) y tope de un paso largo, en s
	private const float MaxStep = 1f / 240f;
	private const float MaxDelta = 0.25f;

	private const float KmhPerMs = 3.6f;
	private const float DegToRad = MathF.PI / 180f;
	private const double Turn = Math.PI * 2.0;

	private const float DriftTime = 0.16f;        // s: entrada y salida del derrape
	private const float MaxSpeedRatio = 1.25f;

	// Inclinación (3.2)
	private const float SteerExponent = 0.65f;    // con giros suaves también se tumba
	private const float SteerDeadZone = 0.08f;
	private const float SpeedCurve = 3.4f;        // a media velocidad, el 85 %
	private const float WallNear = 0.2f;          // m de hueco: pegada al muro...
	private const float WallFar = 3f;             // ...y lejos de él
	private const float WallBank = 0.55f;         // parte de la inclinación que queda pegada al muro
	private const float Overshoot = 0.14f;        // el rebote, como mucho, sobre el máximo
	private const float LimitBounce = 0.3f;
	private const float MinDamping = 0.12f;       // con el rebote por encima del 100 %

	// Morro y deriva (3.3)
	private const float DriftYaw = 7f;            // grados más en derrape
	private const float YawFrom = 14f, YawFull = 108f;       // km/h
	private const float SlideFrom = 29f, SlideFull = 216f;   // km/h
	private const float YawOmega = 1.25f;         // respecto al muelle de la inclinación
	private const float YawDamping = 0.62f;
	private const float SlideOmega = 0.8f;

	// Latigazo (3.4)
	private const float WhipOrder = 0.3f;
	private const float WhipRoll = 11.5f * DegToRad;
	private const float WhipSpeed = 90f;          // km/h
	private const float WhipImpulse = 2.2f;       // rad/s
	private const float WhipHop = 1.15f;          // m/s
	private const float WhipInterval = 0.5f;      // s

	// Cabeceo y avance (3.5). Aceleraciones de todo el gas y todo el freno, en m/s²
	public const float FullThrottle = 25f, FullBrake = 46f;
	private const float AccelerationMargin = 1.2f;   // tope de la que cuenta, sobre las de arriba
	private const float AccelerationTime = 0.07f;
	private const float ThrottleAdvance = 0.22f, BrakeSetback = 0.35f;   // m
	private const float MaxPitch = 12f * DegToRad;
	private const float AirGain = 1.2f, AirMax = 11.5f * DegToRad, AirPitch = 1.1f * DegToRad;
	private const float AirMinSpeed = 20f;           // m/s

	// Tirón del boost (3.5)
	private const float CrouchTime = 0.11f;          // s
	private const float CrouchDepth = 0.16f, CrouchPitch = 2.4f * DegToRad, CrouchBack = 0.22f;
	private const float KickForward = 1.35f, KickPitch = 6.2f * DegToRad;
	private const float KickCancelTime = 0.1f;       // s: lo que queda al cancelarlo
	private const float KickEnd = 10f;               // s: ya no queda nada
	private const float TrembleTime = 0.12f;

	// Vida a tope (3.7), en km/h
	private const float LifeFrom = 130f, LifeFull = 380f;

	// Suspensión (3.8)
	private const float SuspensionTravel = 0.013f;   // m por m/s²
	private const float SuspensionDown = 0.5f, SuspensionUp = 0.35f;
	private const float SuspensionPitch = 0.0011f, SuspensionMaxPitch = 2.9f * DegToRad;
	private const float SurfaceTime = 0.07f;         // s: la curvatura de la pista da saltos de un paso a otro
	private const float LandingMinSpeed = 0.3f;
	private const float LandingDrop = 0.75f, LandingMaxDrop = 5.5f;
	private const float LandingNod = 0.16f, LandingMaxNod = 1.6f;
	private const float HeightFloor = -0.75f, FloorBounce = 0.2f;

	// Muelle de altura (3.8)
	private const float HeightOmega = 7.5f;
	private const float HeightDamping = 0.42f;

	// Peso en los choques: muelles y ladeo al resbalar
	private const float CrashRollOmega = 9f, CrashRollDamping = 0.28f;
	private const float CrashPitchOmega = 9f, CrashPitchDamping = 0.32f;
	private const float CrashRiseOmega = 6.5f, CrashRiseDamping = 0.36f;
	private const float SlideRoll = 13f * DegToRad;
	private const float SlideFullSpeed = 55f;     // m/s
	private const float SlideTime = 0.12f;        // s
	private const float WreckPitch = 0.16f;       // rad: cabeceo durante la vuelta de campana

	// Cambio de nave (F10): lo que quedaba se va con esta constante de tiempo
	private const float CarryTime = 0.1f;

	private const double PhaseSeconds = 37.0;     // reparte las ondas de las naves

	private readonly double _phase;
	private readonly HullClearance _clearance;
	private readonly HullClearance _cabinClearance;   // sin los choques
	private RideProfile _profile;
	private double _time;
	private float _drift;
	private Spring _roll, _yaw, _slide, _height, _pitch, _advance;
	private float _acceleration;
	private float _surface;      // SurfaceAcceleration suavizada, para el cabeceo directo
	private int _boostStarts;
	private bool _boosting;
	private float _kickTime = KickEnd;   // s desde que arrancó el último boost
	private RidePose _kickRest;          // lo que quedaba del tirón anterior, que se va
	private float _tremble;
	private int _order;          // lado de la última orden que ha pasado de WhipOrder
	private bool _whipReady;     // la orden acaba de cambiar de lado: aún puede dar su latigazo
	private float _whipWait;
	private RidePose _carry;
	private Spring _crashRoll, _crashPitch, _crashRise;
	private float _slideRoll;
	private float _wreckTurn, _wreckSide = 1f;   // la vuelta de campana: RideInput.WreckTurn, repartida entre los pasos
	private float _heightOver;   // RideInput.Height del último paso

	// points: los extremos del casco (HullExtremes); rolled: los de costado y boca abajo
	public RideMotion(RideProfile profile, Vector3[] points, int participant, Vector3[] rolled = null)
	{
		_profile = profile ?? RideProfile.Default;
		_clearance = new HullClearance(points, rolled);
		_cabinClearance = new HullClearance(points);
		_phase = IdleMotion.PhaseOf(participant) * PhaseSeconds;
	}

	public RidePose Pose { get; private set; }

	// La misma sin el peso de los choques: lo que siguen la cabina y su cámara
	public RidePose CabinPose { get; private set; }

	// Lo que ponen los choques, ya dentro de Pose
	private RidePose Crash => new(0f, _crashRise.X, 0f, _crashRoll.X + _slideRoll + _wreckSide * WreckRoll(_wreckTurn),
		_crashPitch.X + WreckPitch * MathF.Sin(2f * MathF.PI * _wreckTurn), 0f);

	// Lo girado de la vuelta de campana (rad). Entera es como no girar nada
	private static float WreckRoll(float turn) => turn >= 1f ? 0f : 2f * MathF.PI * SmoothStep(0f, 1f, turn);

	// La inclinación sin lo que vibra a más de 10 Hz (el temblor del boost y parte de la vida a tope): la graba el fantasma
	public float SteadyRoll { get; private set; }

	// Para las cámaras: la aceleración suavizada (m/s², 0 con el boost) y el derrape (de 0 a 1)
	public float Acceleration => _acceleration;
	public float Drift => _drift;

	// Lo que cabecea y se inclina el casco por los golpes (rad), sin lo que se levanta al resbalar: para la cámara de cabina
	public float CrashPitch => _crashPitch.X;
	public float CrashRoll => _crashRoll.X;

	// Latigazos desde que existe
	public int Whips { get; private set; }

	// Colocación y recolocación: derecha y quieta
	public void Reset()
	{
		_drift = 0f;
		_roll = _yaw = _slide = _height = _pitch = _advance = default;
		_acceleration = 0f;
		_surface = 0f;
		_kickTime = KickEnd;
		_kickRest = default;
		_tremble = 0f;
		SteadyRoll = 0f;
		_order = 0;
		_whipReady = false;
		_whipWait = 0f;
		_carry = default;
		_crashRoll = _crashPitch = _crashRise = default;
		_slideRoll = 0f;
		_wreckTurn = 0f;
		_clearance.Reset();
		_cabinClearance.Reset();
		Pose = CabinPose = default;
	}

	// Otra nave (F10): empieza de cero, sin salto
	public void SetShip(RideProfile profile, Vector3[] points, Vector3[] rolled = null)
	{
		RidePose before = Pose with { Roll = Pose.Roll - _wreckSide * WreckRoll(_wreckTurn) }, cabin = CabinPose;   // en plena vuelta, derecha
		_profile = profile ?? RideProfile.Default;
		_clearance.SetPoints(points, rolled);
		_cabinClearance.SetPoints(points);
		Reset();
		_carry = before;
		Pose = before;
		CabinPose = cabin;
	}

	// Un golpe en el casco: altura en m/s; cabeceo (positivo, morro arriba) e inclinación (positiva, a la izquierda) en rad/s
	public void AddImpulse(float height, float pitch, float roll)
	{
		_crashRise.Velocity += height;
		_crashPitch.Velocity += pitch;
		_crashRoll.Velocity += roll;
	}

	// Toca el suelo (spec docs/naves-10-rastro.md, 4.4). A los muelles de la marcha y no a los de los choques: así baja lo que
	// pide y a la cabina le llega su parte
	public void Touch(float height, float pitch, float roll)
	{
		_height.Velocity += height;
		_pitch.Velocity += pitch;
		_roll.Velocity += roll;
	}

	// Los golpes que la física de la nave tuviera pendientes para el casco. weight: RideSettings.CrashWeight
	public void TakeCrash(ShipPhysics physics, float weight)
	{
		HullKick kick = physics.TakeHullKick();
		AddImpulse(kick.Rise * weight, kick.Pitch * weight, kick.Roll * weight);
	}

	// Lo que se dibuja con RideAmount: de plain (el casco sin movimiento en marcha) a Pose. Los choques se ven siempre enteros y
	// no bajan ninguna punta de la altura mínima
	public RidePose Blend(in RidePose plain, float amount)
	{
		RidePose pose = RidePose.Lerp(plain, Pose, amount);
		if (amount >= 1f)
			return pose;
		RidePose crashed = pose + Crash * (1f - amount);
		float before = _heightOver + pose.Rise + _clearance.Lowest(pose.Roll, pose.Pitch);
		float after = _heightOver + crashed.Rise + _clearance.Lowest(crashed.Roll, crashed.Pitch);
		float lift = MathF.Min(HullClearance.MinHeight, before) - after;
		return crashed with { Rise = crashed.Rise + MathF.Max(0f, lift) };
	}

	// La inclinación de Blend sin lo que vibra, para el fantasma
	public float BlendSteadyRoll(float plain, float amount) =>
		plain + (SteadyRoll - plain) * amount + Crash.Roll * (1f - amount);

	// Giro con respuesta (3.2): con poco giro ya se tumba, y a fondo no cambia
	public static float SteerResponse(float steer)
	{
		float g = Math.Clamp(MathF.Abs(steer), 0f, 1f);
		return MathF.Sign(steer) * MathF.Pow(g, SteerExponent) * SmoothStep(0f, SteerDeadZone, g);
	}

	// Parte de la inclinación máxima a una velocidad, respecto a la punta
	public static float SpeedFactor(float speedRatio)
	{
		float u = Math.Clamp(speedRatio, 0f, MaxSpeedRatio);
		return MathF.Min(1f, (1f - MathF.Exp(-SpeedCurve * u)) / (1f - MathF.Exp(-SpeedCurve)));
	}

	// 0 pegada al muro, 1 lejos de él
	public static float WallFactor(float gap) => SmoothStep(WallNear, WallFar, gap);

	// Con dt 0 la pose no cambia
	public void Update(in RideInput input, in RideSettings settings, float dt)
	{
		if (!(dt > 0f))
			return;
		dt = MathF.Min(dt, MaxDelta);
		Boost(input);
		Land(input.LandingSpeed, settings.Suspension * _profile.Suspension);
		int steps = (int)MathF.Ceiling(dt / MaxStep);
		float h = dt / steps;
		// La vuelta de este paso empieza donde se quedó; si es de otro siniestro o ya se acabó, de cero
		float from = _wreckTurn >= 1f || input.WreckTurn < _wreckTurn ? 0f : _wreckTurn;
		_wreckSide = input.WreckSide < 0f ? -1f : 1f;
		for (int i = 0; i < steps; i++)
		{
			_wreckTurn = i == steps - 1 ? input.WreckTurn : from + (input.WreckTurn - from) * (i + 1) / steps;
			Step(input, settings, h);
		}
	}

	private void Step(in RideInput input, in RideSettings settings, float dt)
	{
		_time += dt;
		_drift += ((input.Drifting ? 1f : 0f) - _drift) * (1f - MathF.Exp(-dt / DriftTime));
		_carry *= MathF.Exp(-dt / CarryTime);

		float kmh = input.Speed * KmhPerMs;
		float steer = Math.Clamp(input.Steer, -1f, 1f);
		float wall = WallFactor(input.WallGap);
		float rebound = MathF.Max(0f, settings.Rebound);
		float max = (settings.BankNormal + (settings.BankDrift - settings.BankNormal) * _drift) * _profile.BankScale * DegToRad;
		float limit = max * (1f + Overshoot * rebound);

		// Inclinación
		Whip(input.Order, kmh, rebound, dt);
		float speedRatio = input.TopSpeed > 0f ? input.Speed / input.TopSpeed : 0f;
		float bank = SteerResponse(steer) * max * SpeedFactor(speedRatio) * (WallBank + (1f - WallBank) * wall);
		float damping = Damping(_profile.BankDamping, rebound);
		_roll.Step(bank, _profile.BankOmega, damping, dt);
		if (MathF.Abs(_roll.X) > limit)
		{
			_roll.X = Math.Clamp(_roll.X, -limit, limit);
			_roll.Velocity *= LimitBounce;
		}

		// Morro hacia dentro y deriva hacia fuera (en una curva a la izquierda, fuera es la derecha: +X)
		_yaw.Step(steer * (_profile.YawIn + DriftYaw * _drift) * DegToRad * SmoothStep(YawFrom, YawFull, kmh),
			_profile.BankOmega * YawOmega, YawDamping, dt);
		_slide.Step(steer * _profile.SlideOut * (1f + _drift) * SmoothStep(SlideFrom, SlideFull, kmh),
			_profile.BankOmega * SlideOmega, damping, dt);

		// Cabeceo y avance: con el boost manda su tirón
		float acceleration = input.Boosting ? 0f
			: Math.Clamp(input.Acceleration, -FullBrake * AccelerationMargin, FullThrottle * AccelerationMargin);
		_acceleration += (acceleration - _acceleration) * (1f - MathF.Exp(-dt / AccelerationTime));
		float throttle = MathF.Max(0f, _acceleration) / FullThrottle * settings.Pitch;
		float brake = MathF.Max(0f, -_acceleration) / FullBrake * settings.Pitch;
		float pitchTarget = (throttle * _profile.ThrottlePitch - brake * _profile.BrakePitch) * DegToRad;
		if (input.Airborne)
			pitchTarget += AirGain * Math.Clamp(MathF.Atan2(input.ClimbSpeed, MathF.Max(input.Speed, AirMinSpeed)), -AirMax, AirMax) + AirPitch;
		float pitchDamping = Damping(_profile.PitchDamping, rebound);
		_pitch.Step(pitchTarget, _profile.PitchOmega, pitchDamping, dt);
		_advance.Step(brake * BrakeSetback - throttle * ThrottleAdvance, _profile.PitchOmega, pitchDamping, dt);

		// Suspensión: el valle la comprime y la cresta la estira
		float suspension = settings.Suspension * _profile.Suspension;
		_surface += (input.SurfaceAcceleration - _surface) * (1f - MathF.Exp(-dt / SurfaceTime));
		_height.Step(Math.Clamp(-SuspensionTravel * input.SurfaceAcceleration * suspension, -SuspensionDown, SuspensionUp),
			HeightOmega, Damping(HeightDamping, rebound), dt);
		if (_height.X < HeightFloor)
		{
			_height.X = HeightFloor;
			_height.Velocity *= -FloorBounce;
		}
		float surfacePitch = Math.Clamp(-SuspensionPitch * _surface * suspension, -SuspensionMaxPitch, SuspensionMaxPitch);

		// Boost y vida a tope
		_kickTime = MathF.Min(KickEnd, _kickTime + dt);
		_kickRest *= MathF.Exp(-dt / KickCancelTime);
		_tremble += ((input.Boosting ? 1f : 0f) - _tremble) * (1f - MathF.Exp(-dt / TrembleTime));
		float boost = settings.Boost * _profile.BoostKick;
		float life = settings.Life * _profile.Life * SmoothStep(LifeFrom, LifeFull, kmh);
		RidePose extra = (Kick(_kickTime) + _kickRest) * boost + Life() * life;
		extra = extra with { Rise = extra.Rise + TrembleRise() * _tremble * boost };
		float fastRoll = TrembleRoll() * _tremble * boost + LifeFastRoll() * life;

		// Cola suelta en el derrape
		float swayRoll = _drift * (2.6f * Wave(1.35, 0.0) + 1.3f * Wave(2.9, 1.0)) * DegToRad;
		float swayYaw = _drift * (1.8f * Wave(1.05, 2.0) + 0.8f * Wave(2.3, 0.0)) * DegToRad;

		// La otra nave (F10) entra desde donde estaba la anterior. El muro manda sobre el resultado, no sobre los muelles
		float slowRoll = _roll.X + swayRoll + extra.Roll + _carry.Roll;
		float roll = Math.Clamp(slowRoll + fastRoll, -limit, limit);
		RidePose crash = StepCrash(input.Slide, settings.CrashWeight, dt);
		SteadyRoll = Math.Clamp(slowRoll, -limit, limit) + crash.Roll;
		float pitch = Math.Clamp(MaxPitch * MathF.Tanh((_pitch.X + surfacePitch + extra.Pitch) / MaxPitch) + _carry.Pitch, -MaxPitch, MaxPitch);
		float rise = _height.X + extra.Rise + _carry.Rise;
		_heightOver = input.Height;
		_cabinClearance.Update(input.Height + rise, roll, pitch, dt);
		CabinPose = new RidePose((_slide.X + extra.Lateral + _carry.Lateral) * wall, rise + _cabinClearance.Lift,
			_advance.X + extra.Back + _carry.Back, roll, pitch, (_yaw.X + swayYaw + _carry.Yaw) * wall);
		_clearance.Update(input.Height + rise + crash.Rise, roll + crash.Roll, pitch + crash.Pitch, dt);
		Pose = CabinPose with { Rise = rise + crash.Rise + _clearance.Lift, Roll = roll + crash.Roll, Pitch = pitch + crash.Pitch };
	}

	// El peso en los choques: el lado golpeado se levanta, el morro clava y la nave salta; resbalando, se levanta el lado hacia
	// el que va
	private RidePose StepCrash(float slide, float weight, float dt)
	{
		_crashRoll.Step(0f, CrashRollOmega, CrashRollDamping, dt);
		_crashPitch.Step(0f, CrashPitchOmega, CrashPitchDamping, dt);
		_crashRise.Step(0f, CrashRiseOmega, CrashRiseDamping, dt);
		float target = Math.Clamp(slide / SlideFullSpeed, -1f, 1f) * SlideRoll * weight;
		_slideRoll += (target - _slideRoll) * (1f - MathF.Exp(-dt / SlideTime));
		return Crash;
	}

	// Arranque y final del boost. Lo que quede del tirón anterior no se corta: se va en KickCancelTime
	private void Boost(in RideInput input)
	{
		bool started = input.BoostStarts != _boostStarts;
		_boostStarts = input.BoostStarts;
		bool cancelled = (_boosting || started) && !input.Boosting && input.BoostBraked;
		_boosting = input.Boosting;
		if (!started && !cancelled)
			return;
		_kickRest += Kick(_kickTime);
		_kickTime = cancelled ? KickEnd : 0f;
	}

	// Tirón del boost a los t segundos de arrancar: se agacha y sale
	private static RidePose Kick(float t)
	{
		if (t >= KickEnd)
			return default;
		if (t < CrouchTime)
		{
			float a = MathF.Sin(t / CrouchTime * MathF.PI * 0.5f);
			return new RidePose(0f, -CrouchDepth * a, CrouchBack * a, 0f, -CrouchPitch * a, 0f);
		}
		float e = t - CrouchTime;
		float push = (1f - MathF.Exp(-e / 0.07f)) * MathF.Exp(-e / 0.55f);
		return new RidePose(0f, -CrouchDepth * MathF.Exp(-e / 0.12f), CrouchBack * MathF.Exp(-e / 0.07f) - KickForward * push, 0f,
			-CrouchPitch * MathF.Exp(-e / 0.06f) + KickPitch * push, 0f);
	}

	private float TrembleRise() => 0.011f * Wave(23.0, 0.0) + 0.007f * Wave(31.0, 1.0);

	private float TrembleRoll() => (0.32f * Wave(19.0, 0.0) + 0.2f * Wave(27.0, 2.0)) * DegToRad;

	private float LifeFastRoll() => 0.12f * Wave(14.3, 0.0) * DegToRad;

	// Vida a tope: no para quieta ni en las rectas
	private RidePose Life() => new(
		0.07f * Wave(0.47, 2.0) + 0.03f * Wave(1.13, 0.0),
		0.075f * Wave(0.83, 0.0) + 0.035f * Wave(1.71, 1.3) + 0.006f * Wave(16.7, 0.0),
		0f,
		(1.1f * Wave(0.61, 0.5) + 0.5f * Wave(1.37, 2.0)) * DegToRad,
		(0.45f * Wave(0.83, 1.2) + 0.2f * Wave(1.9, 0.0)) * DegToRad,
		0f);

	private void Land(float speed, float suspension)
	{
		if (speed < LandingMinSpeed)
			return;
		_height.Velocity -= MathF.Min(LandingMaxDrop, LandingDrop * speed) * suspension;
		_pitch.Velocity -= MathF.Min(LandingMaxNod, LandingNod * speed) * suspension;
	}

	// Al pasar la orden al lado contrario, con la nave aún tumbada hacia el viejo
	private void Whip(float order, float kmh, float rebound, float dt)
	{
		_whipWait = MathF.Max(0f, _whipWait - dt);
		int side = MathF.Abs(order) > WhipOrder ? MathF.Sign(order) : 0;
		if (side != 0 && side != _order)
		{
			_whipReady = _order != 0;
			_order = side;
		}
		if (!_whipReady || side == 0 || _whipWait > 0f || kmh <= WhipSpeed || _roll.X * side >= -WhipRoll)
			return;
		_whipReady = false;
		_whipWait = WhipInterval;
		_roll.Velocity += side * WhipImpulse * _profile.Whip * rebound;
		_height.Velocity += WhipHop * _profile.Whip * rebound;
		Whips++;
	}

	private static float Damping(float damping, float rebound) => Math.Clamp(1f - (1f - damping) * rebound, MinDamping, 1f);

	private float Wave(double hertz, double phase) => (float)Math.Sin(Turn * hertz * (_time + _phase) + phase);

	public static float SmoothStep(float from, float to, float x)
	{
		float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}
