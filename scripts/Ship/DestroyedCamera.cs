using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

public struct DestroyedCameraInput
{
	public Vector3 Target;        // la chatarra
	public Vector3 Velocity;      // m/s
	public FramePoint Track;      // la pista bajo ella
	public float Lateral;         // m del eje, positivo a la derecha
	public float BarrierOffset;
	public bool Stopped;
	public bool Notice;           // el aviso está puesto
	public float Distance;        // m de la cámara de persecución a su nave, a tope
	public float BaseFov;         // grados
}

// La cámara de la nave destruida (spec docs/naves-13-destruccion.md, 6): desde donde estaba la de persecución pasa a tres cuartos,
// por el lado de la pista y con el muro detrás, más cerca y más cerrada; sigue a la chatarra, al pararse gira despacio a su
// alrededor y con el aviso baja la vista. Se mueve respecto a la pista, no al morro: los tumbos no la mueven. No atravesar nada
// es cosa de CrashCamera.Limit. Lógica pura.
public sealed class DestroyedCamera
{
	private const float Angle = 0.95f;              // rad: los tres cuartos
	private const float EnterTime = 0.45f;          // s
	private const float SideTime = 0.7f, SideFrom = 3f, SideAhead = 0.5f;   // cambio de lado: s, m del eje y s que se adelanta
	private const float Closer = 0.7f, FovCut = 12f;
	private const float RestPitch = 0.205f, MovingPitch = 0.03f;   // rad sobre la chatarra, y lo que sube en marcha…
	private const float MovingDistance = 0.125f;                   // …y se aleja
	private const float MovingTime = 0.3f, RestingTime = 0.9f;     // s
	private const float LookUp = 0.75f;             // m por encima del centro de la nave
	private const float OrbitSpeed = 0.10f, OrbitTime = 1f;        // rad/s y s que tarda en cogerla o en dar la vuelta
	private const float OrbitMargin = 0.5f;         // m antes del tope de la barrera a los que da la vuelta
	private const float NoticeDip = 0.27f, NoticeTime = 0.6f;
	private const float FollowTime = 0.12f, VelocityTime = 0.12f, UpTime = 0.3f;   // s

	private Vector3 _focus, _focusVelocity, _lookFrom;
	private float _direction;          // +1: iba en el sentido de la pista
	private float _angleFrom, _pitchFrom, _distanceFrom, _fovFrom;
	private float _enter, _side, _sideWanted, _moving, _orbit, _orbitSpeed, _orbitWay;

	public bool Active { get; private set; }
	public Vector3 Position { get; private set; }
	public Vector3 Look { get; private set; }
	public Vector3 Up { get; private set; } = Vector3.UnitY;
	public float Fov { get; private set; }
	public float Dip { get; private set; }   // rad que baja la vista

	// camera, look, up y fov: los de la cámara de persecución ahora mismo. forward: hacia dónde iba la nave
	public void Start(in DestroyedCameraInput input, Vector3 camera, Vector3 look, Vector3 up, float fov, Vector3 forward)
	{
		Active = true;
		_focus = input.Target;
		_focusVelocity = input.Velocity;
		_direction = Vector3.Dot(forward, input.Track.Tangent) >= 0f ? 1f : -1f;
		_sideWanted = _side = input.Lateral * _direction >= 0f ? 1f : -1f;
		_orbitWay = _side;
		_enter = _moving = _orbit = _orbitSpeed = Dip = 0f;
		Up = up;
		Fov = _fovFrom = fov;
		_lookFrom = look - _focus;
		Position = camera;
		Look = look;

		Vector3 from = camera - _focus;
		_distanceFrom = MathF.Max(0.1f, from.Length());
		_pitchFrom = MathF.Asin(Math.Clamp(Vector3.Dot(from, up) / _distanceFrom, -1f, 1f));
		_angleFrom = MathF.Atan2(-Vector3.Dot(from, Side(input.Track, up)), -Vector3.Dot(from, Ahead(input.Track, up)));
	}

	private Vector3 Ahead(in FramePoint track, Vector3 up) => Vector3.Normalize(track.Tangent - up * Vector3.Dot(track.Tangent, up)) * _direction;
	private Vector3 Side(in FramePoint track, Vector3 up) => Vector3.Cross(Ahead(track, up), up);

	public void Update(in DestroyedCameraInput input, float dt)
	{
		if (!Active || !(dt > 0f))
			return;
		Lag(ref _enter, 1f, EnterTime, dt);
		_moving += ((input.Stopped ? 0f : 1f) - _moving) * Share(input.Stopped ? RestingTime : MovingTime, dt);

		// Por el lado de la pista, según dónde va a estar enseguida
		float lateral = (input.Lateral + Vector3.Dot(input.Velocity, input.Track.Right) * SideAhead) * _direction;
		if (MathF.Abs(lateral) > SideFrom)
			_sideWanted = MathF.Sign(lateral);
		Lag(ref _side, _sideWanted, SideTime, dt);

		_focusVelocity += (input.Velocity - _focusVelocity) * Share(VelocityTime, dt);
		_focus += _focusVelocity * dt;
		_focus += (input.Target - _focus) * Share(FollowTime, dt);
		Up = Vector3.Normalize(Vector3.Lerp(Up, input.Track.Normal, Share(UpTime, dt)));

		if (input.Stopped)
		{
			Lag(ref _orbitSpeed, OrbitSpeed * _orbitWay, OrbitTime, dt);
			_orbit += _orbitSpeed * dt;
		}

		float angle = _angleFrom * (1f - _enter) + _side * Angle * _enter + _orbit;
		float pitch = Mix(_pitchFrom, RestPitch + MovingPitch * _moving);
		float distance = Mix(_distanceFrom, input.Distance * Closer * (1f + MovingDistance * _moving));
		Vector3 ahead = Ahead(input.Track, Up), side = Vector3.Cross(ahead, Up);
		(float sin, float cos) = MathF.SinCos(angle);
		(float rise, float flat) = MathF.SinCos(pitch);
		Position = _focus - (ahead * cos + side * sin) * (flat * distance) + Up * (rise * distance);
		Look = _focus + Vector3.Lerp(_lookFrom, Up * LookUp, _enter);
		Fov = Mix(_fovFrom, input.BaseFov - FovCut);
		float dip = Dip;
		Lag(ref dip, input.Notice ? NoticeDip : 0f, NoticeTime, dt);
		Dip = dip;

		// Dando la vuelta, si el muro no deja seguir, vuelve por donde ha venido
		if (!input.Stopped)
			return;
		float at = Vector3.Dot(Position - input.Track.Position, side), limit = input.BarrierOffset - ChaseCameraLife.BarrierMargin - OrbitMargin;
		float outward = -cos * MathF.Sign(at);   // hacia dónde va su lateral al crecer el ángulo
		if (MathF.Abs(at) > limit && outward * _orbitWay > 0f)
			_orbitWay = -_orbitWay;
	}

	private float Mix(float from, float to) => from + (to - from) * _enter;
	private static float Share(float time, float dt) => 1f - MathF.Exp(-dt / time);
	private static void Lag(ref float value, float target, float time, float dt) => value += (target - value) * Share(time, dt);
}
