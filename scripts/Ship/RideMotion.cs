using System;
using System.Numerics;

namespace Vectory.Ship;

// Lo que el movimiento en marcha mueve el casco dibujado, en los ejes de la nave: metros (derecha, arriba y hacia atrás) y
// radianes (inclinación y guiñada positivas a la izquierda, cabeceo positivo = morro arriba). Orden de giro YXZ
public readonly record struct RidePose(float Lateral, float Rise, float Back, float Roll, float Pitch, float Yaw)
{
	// 0 = a, 1 = b
	public static RidePose Lerp(in RidePose a, in RidePose b, float t) => new(
		Mix(a.Lateral, b.Lateral, t), Mix(a.Rise, b.Rise, t), Mix(a.Back, b.Back, t),
		Mix(a.Roll, b.Roll, t), Mix(a.Pitch, b.Pitch, t), Mix(a.Yaw, b.Yaw, t));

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
	public float Rise;       // m que ya sube o baja el casco por otra cosa (la compresión del aterrizaje)
}

// Ajustes del movimiento en marcha, los mismos para todas las naves (grupo «Ride» del Inspector del Player)
public struct RideSettings
{
	public float BankNormal;   // grados, al girar a fondo
	public float BankDrift;    // grados, en derrape
	public float Rebound;      // rebote de los muelles (el del morro no cambia) y latigazo: 1 = entero, 0 = sin ellos

	public static readonly RideSettings Default = new() { BankNormal = 25f, BankDrift = 33f, Rebound = 1f };
}

// Movimiento en marcha del casco dibujado (spec docs/naves-8-movimiento.md, 3), una instancia por nave: inclinación con golpe y
// rebote, morro hacia dentro, deriva hacia fuera, latigazo al cambiar de lado, cola suelta en el derrape y altura mínima.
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

	// Muelle de altura (3.8): aquí solo lo mueve el saltito
	private const float HeightOmega = 7.5f;
	private const float HeightDamping = 0.42f;

	// Cambio de nave (F10): lo que quedaba se va con esta constante de tiempo
	private const float CarryTime = 0.1f;

	private const double PhaseSeconds = 37.0;     // reparte las ondas de las naves

	private readonly double _phase;
	private readonly HullClearance _clearance;
	private RideProfile _profile;
	private double _time;
	private float _drift;
	private Spring _roll, _yaw, _slide, _height;
	private int _order;          // lado de la última orden que ha pasado de WhipOrder
	private bool _whipReady;     // la orden acaba de cambiar de lado: aún puede dar su latigazo
	private float _whipWait;
	private RidePose _carry;

	// points: los extremos del casco (HullExtremes)
	public RideMotion(RideProfile profile, Vector3[] points, int participant)
	{
		_profile = profile ?? RideProfile.Default;
		_clearance = new HullClearance(points);
		_phase = IdleMotion.PhaseOf(participant) * PhaseSeconds;
	}

	public RidePose Pose { get; private set; }

	// Latigazos desde que existe
	public int Whips { get; private set; }

	// Colocación y recolocación: derecha y quieta
	public void Reset()
	{
		_drift = 0f;
		_roll = _yaw = _slide = _height = default;
		_order = 0;
		_whipReady = false;
		_whipWait = 0f;
		_carry = default;
		_clearance.Reset();
		Pose = default;
	}

	// Otra nave (F10): empieza de cero, sin salto
	public void SetShip(RideProfile profile, Vector3[] points)
	{
		RidePose before = Pose;
		_profile = profile ?? RideProfile.Default;
		_clearance.SetPoints(points);
		Reset();
		_carry = before;
		Pose = before;
	}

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
		int steps = (int)MathF.Ceiling(dt / MaxStep);
		float h = dt / steps;
		for (int i = 0; i < steps; i++)
			Step(input, settings, h);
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
		_height.Step(0f, HeightOmega, Damping(HeightDamping, rebound), dt);

		// Cola suelta en el derrape
		float swayRoll = _drift * (2.6f * Wave(1.35, 0.0) + 1.3f * Wave(2.9, 1.0)) * DegToRad;
		float swayYaw = _drift * (1.8f * Wave(1.05, 2.0) + 0.8f * Wave(2.3, 0.0)) * DegToRad;

		// La otra nave (F10) entra desde donde estaba la anterior. El muro manda sobre el resultado, no sobre los muelles
		float roll = Math.Clamp(_roll.X + swayRoll + _carry.Roll, -limit, limit);
		float rise = _height.X + _carry.Rise;
		_clearance.Update(input.Height + input.Rise + rise, roll, 0f, dt);
		Pose = new RidePose((_slide.X + _carry.Lateral) * wall, rise + _clearance.Lift, 0f, roll, 0f, (_yaw.X + swayYaw + _carry.Yaw) * wall);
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

	private static float SmoothStep(float from, float to, float x)
	{
		float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}
