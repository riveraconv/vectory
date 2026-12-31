using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

public struct CrashCameraInput
{
	public bool Spinning;       // SpinState.Spinning
	public int Hits;            // SpinState.Hits
	public float Rate;          // SpinState.Rate: rad/s, positivo a la izquierda
	public Vector2 Velocity;    // la real, en planta
	public float HullPitch;     // RideMotion.CrashPitch y CrashRoll (rad)
	public float HullRoll;
	public float CockpitShake;  // COCKPIT SHAKE de SETTINGS
	public bool ShowOutside;    // el trompo se ve desde fuera (CockpitSpinOutside)
	public bool Wreck;          // WreckState.Active
	public CameraKick Kick;     // lo que ha recibido desde la última vez, ya con CrashCameraKick
}

// Las cámaras tras un golpe (spec docs/naves-12-choques.md, 9.1 y 9.2). La de persecución, en trompo, mira hacia donde va la nave y
// después vuelve poco a poco detrás del morro, sin salirse por la barrera ni meterse en la pista. En cabina, la cabeza se
// adelanta al giro y llega una parte del peso del casco. Cada golpe, además, las empuja hacia donde iba la nave y vuelven con un
// muelle. En un siniestro, la de persecución se aleja y sube, y en cabina se ve desde fuera. Sin golpes no toca nada. Lógica pura.
public sealed class CrashCamera
{
	private const float SpinTime = 0.3f;        // s: retraso al seguir la velocidad…
	private const float MinSpeed = 6f;          // m/s: …por debajo se queda donde está
	private const float ReturnDelay = 0.55f;    // s: retraso al empezar a volver…
	private const float ReturnTime = 1.7f;      // …y lo que tarda en bajar al de siempre
	private const float CrossedReturn = 0.5f;   // tras un golpe sin trompo, la vuelta empieza por aquí
	private const float MaxStep = 1f / 240f;    // s

	private const float HeadPerRate = 0.05f, MaxHead = 0.5f, HeadTime = 0.1f;
	private const float PitchShare = 0.45f, MaxPitch = 0.06f, RollShare = 0.3f, MaxRoll = 0.07f;   // rad
	private const float OutsideHold = 0.5f;     // s que se sigue viendo desde fuera al acabar…
	private const float WreckOutsideHold = 0.7f;   // …un siniestro
	private const float WreckInTime = 0.3f, WreckOutTime = 0.7f;   // s: constante de tiempo al alejarse y al volver
	private const float WreckDistance = 0.5f;   // parte de la distancia de siempre que se aleja…
	private const float WreckPitch = 0.12f;     // …y rad que sube
	private const float WreckRest = 1e-3f;

	private const float KickOmega = 24f, KickRollOmega = 20f, KickDamping = 0.3f;
	private const float CockpitShare = 0.1f, CockpitRollShare = 0.5f;   // lo que llega a la cabina, por COCKPIT SHAKE
	public const float CabinShare = 0.35f;      // y de eso, a la cabina 3D
	private const float KickRest = 1e-4f, KickRestSpeed = 1e-3f;        // ya parado

	private int _hits;
	private bool _spinning;
	private Vector2 _velocity;
	private float _return, _returnBefore;       // 1 al acabar un trompo, 0 ya detrás del morro
	private float _target = float.NaN;          // hacia dónde miraba el paso anterior
	private float _outside, _wreckOutside;
	private bool _held;
	private float _wreck;                       // 0, la distancia de siempre; 1, la del siniestro
	private readonly CameraLimit _barrier = new(), _ground = new();
	private Spring _kickX, _kickY, _kickZ, _kickRoll;

	// La cámara de persecución la lleva Follow; si no, es la de siempre
	public bool Active => _spinning || _return > 0f || _returnBefore > 0f;

	// Cuánto cuenta la velocidad real en vez de la del motor, que en trompo sube y baja con cada vuelta del morro
	public float RealSpeedShare => _spinning ? 1f : _return;

	// Cabina (rad): giro de la cabeza (positivo a la izquierda), cabeceo e inclinación
	public float HeadTurn { get; private set; }
	public float HeadPitch { get; private set; }
	public float HeadRoll { get; private set; }

	// El golpe: lo que se desplaza la cámara de persecución (m, en el mundo) y lo que gira sobre la vista (rad)
	public Vector3 Shift => new(_kickX.X, _kickY.X, _kickZ.X);
	public float ShiftRoll => _kickRoll.X;

	// Ídem en cabina
	public Vector3 CockpitShift { get; private set; }
	public float CockpitShiftRoll { get; private set; }

	// Forzar la vista exterior
	public bool Outside => _outside > 0f || _wreckOutside > 0f;

	// La nave está destruida (spec docs/naves-13-destruccion.md, 6): la cámara la coloca DestroyedCamera, y los topes de la barrera y
	// de la pista ya no se sueltan. cut: se viene de otra cámara, así que entran enteros desde el primer momento
	public void HoldLimits(bool cut)
	{
		_held = true;
		if (!cut)
			return;
		_barrier.Close();
		_ground.Close();
	}

	// Dónde va la cámara de persecución respecto a la nave, en sus ejes (arriba y hacia atrás), con lo del siniestro
	public (float Up, float Back) Place(float up, float back)
	{
		if (_wreck <= 0f)
			return (up, back);
		back *= 1f + WreckDistance * _wreck;
		(float sin, float cos) = MathF.SinCos(WreckPitch * _wreck);
		return (up * cos + back * sin, back * cos - up * sin);
	}

	public void Reset()
	{
		_spinning = _held = false;
		_return = _returnBefore = _outside = _wreckOutside = _wreck = 0f;
		_target = float.NaN;
		HeadTurn = HeadPitch = HeadRoll = 0f;
		_barrier.Reset();
		_ground.Reset();
		ResetKick();
	}

	public void ResetKick()
	{
		_kickX = _kickY = _kickZ = _kickRoll = default;
		CockpitShift = Vector3.Zero;
		CockpitShiftRoll = 0f;
	}

	public void Update(in CrashCameraInput input, float dt)
	{
		if (!(dt > 0f))
			return;
		bool hit = input.Hits != _hits;
		_hits = input.Hits;
		if (_spinning != input.Spinning)
			_target = float.NaN;
		_spinning = input.Spinning;
		_velocity = input.Velocity;
		_returnBefore = _spinning ? 1f : hit ? MathF.Max(_return, CrossedReturn) : _return;
		_return = _spinning ? 1f : MathF.Max(0f, _returnBefore - dt / ReturnTime);

		float head = Math.Clamp(input.Rate * HeadPerRate, -MaxHead, MaxHead);
		HeadTurn = head + (HeadTurn - head) * MathF.Exp(-dt / HeadTime);
		if (head == 0f && MathF.Abs(HeadTurn) < 1e-5f)
			HeadTurn = 0f;
		HeadPitch = Math.Clamp(input.HullPitch * PitchShare, -MaxPitch, MaxPitch) * input.CockpitShake;
		HeadRoll = Math.Clamp(input.HullRoll * RollShare, -MaxRoll, MaxRoll) * input.CockpitShake;

		_outside = !input.ShowOutside ? 0f : _spinning ? OutsideHold : MathF.Max(0f, _outside - dt);
		_wreckOutside = input.Wreck ? WreckOutsideHold : MathF.Max(0f, _wreckOutside - dt);
		_wreck = input.Wreck ? 1f + (_wreck - 1f) * MathF.Exp(-dt / WreckInTime) : _wreck * MathF.Exp(-dt / WreckOutTime);
		if (!input.Wreck && _wreck < WreckRest)
			_wreck = 0f;

		Swing(ref _kickX, input.Kick.Velocity.X, KickOmega, dt);
		Swing(ref _kickY, input.Kick.Velocity.Y, KickOmega, dt);
		Swing(ref _kickZ, input.Kick.Velocity.Z, KickOmega, dt);
		Swing(ref _kickRoll, input.Kick.Roll, KickRollOmega, dt);
		CockpitShift = Shift * (CockpitShare * input.CockpitShake);
		CockpitShiftRoll = ShiftRoll * (CockpitRollShare * input.CockpitShake);
	}

	private static void Swing(ref Spring spring, float kick, float omega, float dt)
	{
		spring.Velocity += kick;
		spring.Swing(omega, KickDamping, dt);
		if (MathF.Abs(spring.X) < KickRest && MathF.Abs(spring.Velocity) < KickRestSpeed)
			spring = default;
	}

	// Rumbo de la cámara de persecución (rad) en lugar del de siempre. yaw: el de la nave; followRate: el suavizado normal
	public float Follow(float camera, float yaw, float followRate, float dt)
	{
		if (!(dt > 0f))
			return camera;
		if (_spinning && _velocity.Length() <= MinSpeed)
		{
			_target = float.NaN;
			return camera;
		}
		float target = _spinning ? MathF.Atan2(-_velocity.X, -_velocity.Y) : yaw;
		float from = float.IsNaN(_target) ? target : _target;
		float turn = Wrap(target - from);
		_target = target;

		int steps = (int)MathF.Ceiling(dt / MaxStep);
		float h = dt / steps, usual = 1f / MathF.Max(0.01f, followRate);
		float followed = camera;
		for (int i = 1; i <= steps; i++)
		{
			float part = (float)i / steps;
			float back = _returnBefore + (_return - _returnBefore) * part;
			float delay = _spinning ? SpinTime : usual + (ReturnDelay - usual) * back;
			followed += Wrap(from + turn * part - followed) * (1f - MathF.Exp(-h / delay));
		}
		return followed;
	}

	// Lo que hay que mover la cámara (en el mundo): el golpe, y lo que haga falta para que no atraviese la barrera ni la pista. El
	// tope entra y sale poco a poco: donde la cámara de siempre ya estaba al llegar el golpe, desde ahí; lo que se pasa por el
	// golpe se quita del todo
	public Vector3 Limit(TrackFrame track, float barrierOffset, Vector3 camera, float dt)
	{
		Vector3 shift = Shift;
		bool active = _held || Active || _wreck > 0f || shift != Vector3.Zero;
		if (track == null || (!active && _barrier.Released && _ground.Released))
			return shift;
		Vector3 kicked = camera + shift;
		FramePoint frame = track.SurfaceUnder(kicked.X, kicked.Z, kicked.Y).Frame;
		float lateral = Vector3.Dot(kicked - frame.Position, frame.Right);
		int side = MathF.Sign(lateral);
		float over = MathF.Abs(lateral) - (barrierOffset - ChaseCameraLife.BarrierMargin);
		Vector3 inside = kicked - frame.Right * (side * _barrier.Apply(over, active, dt, side * Vector3.Dot(shift, frame.Right)));

		SurfacePoint surface = track.SurfaceUnder(inside.X, inside.Z, inside.Y);
		Vector3 normal = surface.Frame.Normal;
		inside += normal * _ground.Apply(ChaseCameraLife.MinHeight - surface.Height * normal.Y, active, dt, -Vector3.Dot(shift, normal));
		return inside - camera;
	}

	private static float Wrap(float angle) => MathF.IEEERemainder(angle, 2f * MathF.PI);
}

// Un tope que entra y sale sin saltos: al empezar deja pasarse lo que ya se pasaba, y lo va quitando
public sealed class CameraLimit
{
	private const float EnterTime = 0.12f;      // s
	private const float ReleaseSpeed = 12f;     // m/s que se afloja al terminar…
	private const float ReleasedAt = 40f;       // …y m desde los que ya no actúa

	private float _slack = float.PositiveInfinity;

	public bool Released => float.IsPositiveInfinity(_slack);

	public void Reset() => _slack = float.PositiveInfinity;

	// Entero ya, sin dejar pasarse nada
	public void Close() => _slack = 0f;

	// over: m que se pasa; kick: cuántos de ellos son del golpe, que no se dejan pasar. Devuelve los que hay que quitar
	public float Apply(float over, bool active, float dt, float kick = 0f)
	{
		if (active)
			_slack = MathF.Min(_slack, MathF.Max(0f, over - kick)) * MathF.Exp(-dt / EnterTime);
		else if (!Released)
		{
			_slack += ReleaseSpeed * dt;
			if (_slack > ReleasedAt)
				Reset();
		}
		return Released ? 0f : MathF.Max(0f, over - _slack);
	}
}
