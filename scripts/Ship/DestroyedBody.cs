using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// El golpe que destruye la nave: la nave tal como está dibujada (ejes: x derecha, y arriba, morro −z), la velocidad que le deja
// el golpe (con la vertical), el giro que le daría (CrashSpin.Turn: rad/s, positivo a la izquierda), hacia qué lado la empuja
// (positivo, derecha), la velocidad de choque, cuánto es de frente y si era un siniestro
public readonly record struct DestroyedStart(Vector3 Position, Quaternion Rotation, Vector3 Velocity, float Turn, float Push,
	float Closing, float Front, bool Wreck);

// Un golpe de la caída que se nota: dónde, hacia dónde mira lo que ha golpeado, a qué velocidad iba la nave, su fuerza (0–1) y
// si ha sido contra un muro; Distance, sobre el eje
public readonly record struct DestroyedHit(Vector3 Point, Vector3 Normal, Vector3 Velocity, float Strength, bool Wall, float Distance);

// Lo que toca la chatarra en un paso fijo, para las chispas y los surcos: el punto más hundido y, si hay otro bastante lejos
// (Far), ese también, los dos llevados a la superficie. Wall: solo toca un muro. Touching falso: en el aire
public readonly record struct DestroyedContact(bool Touching, bool Wall, Vector3 Point, Vector3 Far, bool HasFar, Vector3 Normal,
	Vector3 Velocity, float Distance);

// La chatarra como sólido rígido (spec docs/naves-13-destruccion.md, 5): vuela, da tumbos, choca con el suelo y los muros con los
// puntos extremos del casco roto, se arrastra y acaba parada de panza. Pasos fijos de 1/240 s, así sale lo mismo a cualquier
// número de fps; lo que se dibuja se interpola entre los dos últimos. Sin basura por paso. Lógica pura.
public sealed class DestroyedBody
{
	public const float StepTime = 1f / 240f;

	private const float PushShare = 0.18f, MaxPush = 0.03f;       // lo que se saca de dentro del suelo o del muro en un paso
	private const float HitFrom = 2.6f, HitFull = 9f;             // m/s: golpe que se nota y el más fuerte
	private const float HitWait = 0.13f;                          // s entre dos
	private const float KickPush = 4f, KickPushHard = 13f, KickRoll = 1.28f;   // m/s hacia abajo y rad/s, en la cámara
	private const float UpsideDown = 0.35f;                       // casi boca abajo, el par gira sobre el morro
	private const float Upright = 0.8f, UprightShare = 0.1f;      // casi derecha, el par ya no hace falta
	private const float Settling = 14f, ForcedDamping = 4f;       // 1/s
	private const float RestFlat = 0.6f;
	private const float RestGain = 4f;
	private const float Epsilon = 1e-4f;
	private const float FarFrom = 0.8f;                           // m entre los dos puntos que dejan surco
	private const float Touch = 0.02f;                            // m: el segundo punto toca desde aquí
	private const float DragTime = 0.045f;                        // s: suavizado de la velocidad de arrastre
	private const int MaxHits = 8, MaxContacts = 64;              // de un Step: a 60 pasos por segundo son 1 y 4

	private readonly DestroyedTrack _track;
	private DestructionSettings _s = DestructionSettings.Default;
	private readonly Vector3[] _points;

	private Vector3 _position, _before, _velocity, _spin;
	private Quaternion _rotation, _rotationBefore;
	private Vector3 _x, _y, _z;       // los ejes de la nave en el mundo, los de este paso
	private float _hint, _left, _wait, _rest;
	private bool _stopped;
	private CameraKick _kick;
	private readonly DestroyedHit[] _hits = new DestroyedHit[MaxHits];
	private readonly DestroyedContact[] _contacts = new DestroyedContact[MaxContacts];

	// points: los extremos del casco, en los ejes de la nave
	public DestroyedBody(DestroyedTrack track, IReadOnlyList<Vector3> points)
	{
		_track = track ?? throw new ArgumentNullException(nameof(track));
		if (points == null || points.Count == 0)
			throw new ArgumentException("La chatarra necesita sus puntos extremos.", nameof(points));
		_points = new Vector3[points.Count];
		for (int i = 0; i < _points.Length; i++)
			_points[i] = points[i];
	}

	public bool Active { get; private set; }

	// Lo que se dibuja
	public Vector3 Position => Vector3.Lerp(_before, _position, _left / StepTime);
	public Quaternion Rotation => Quaternion.Slerp(_rotationBefore, _rotation, _left / StepTime);

	public Vector3 Velocity => _velocity;
	public Vector3 Spin => _spin;                             // rad/s, en el mundo
	public DestroyedGround Ground { get; private set; }       // la pista bajo ella
	public bool TouchingFloor { get; private set; }
	public float Time { get; private set; }                   // s desde el golpe
	public bool Stopped => _stopped;
	public float StoppedTime { get; private set; }            // s parada
	public float Tilt => MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Transform(Vector3.UnitY, _rotation), Ground.Normal), -1f, 1f));

	public float DragSpeed { get; private set; }              // m/s a los que se arrastra, sin saltos; 0 si no toca

	// Lo del último Step: sus golpes, y lo que tocaba en cada paso fijo
	public int HitCount { get; private set; }
	public ref readonly DestroyedHit Hit(int i) => ref _hits[i];
	public int ContactCount { get; private set; }
	public ref readonly DestroyedContact Contact(int i) => ref _contacts[i];

	// Lo que tiene que notar la cámara por los golpes contra el suelo y los muros desde la última vez. Una sola vez
	public CameraKick TakeKick()
	{
		CameraKick kick = _kick;
		_kick = default;
		return kick;
	}

	public void Start(in DestroyedStart hit, in DestructionSettings settings)
	{
		_s = settings;
		_position = _before = hit.Position;
		_rotation = _rotationBefore = Quaternion.Normalize(hit.Rotation);
		_hint = _track.DistanceAt(_position);
		Ground = _track.Locate(_position, _hint);
		_hint = Ground.Distance;
		_left = _wait = _rest = Time = StoppedTime = DragSpeed = 0f;
		HitCount = ContactCount = 0;
		_stopped = TouchingFloor = false;
		_kick = default;
		Active = true;

		Vector3 up = Ground.Normal, forward = Vector3.Transform(-Vector3.UnitZ, _rotation);
		forward -= up * Vector3.Dot(forward, up);
		forward = forward.LengthSquared() > Epsilon ? Vector3.Normalize(forward) : Ground.Along;
		Vector3 right = Vector3.Cross(forward, up);

		float hard = Math.Clamp((hit.Closing - _s.HardFrom) / (_s.HardFull - _s.HardFrom), 0f, 1f), tumble = _s.Tumble;
		bool front = hit.Front > _s.FrontFrom;
		float jump = hit.Wreck ? _s.WreckJump : _s.Jump + _s.JumpHard * hard;
		_velocity = hit.Velocity + up * (jump * (0.6f + 0.4f * tumble));
		if (front)
			_velocity -= forward * _s.FrontBack;

		float side = 1f - hit.Front;
		float roll = (hit.Push >= 0f ? 1f : -1f) * (hit.Wreck ? _s.WreckRoll : _s.Roll + _s.RollHard * hard) * side;
		float pitch = front ? _s.FrontPitch : _s.SidePitch + _s.SidePitchHard * hard;
		_spin = (up * (hit.Turn * _s.TurnShare * side) + forward * roll - right * pitch) * tumble;
	}

	// Avanza dt segundos, en pasos fijos. Lo que sobra queda para la próxima vez
	public void Step(float dt)
	{
		HitCount = ContactCount = 0;
		if (!Active || !(dt > 0f))
			return;
		_left += dt;
		while (_left >= StepTime)
		{
			_left -= StepTime;
			FixedStep();
		}
	}

	private void FixedStep()
	{
		const float dt = StepTime;
		_before = _position;
		_rotationBefore = _rotation;
		if (_stopped)
		{
			StoppedTime += dt;
			DragSpeed = 0f;
			return;
		}
		Time += dt;
		_wait -= dt;
		DestroyedGround ground = Ground;
		Vector3 up = ground.Normal;

		_velocity -= up * (_s.Gravity * dt);
		float speed = _velocity.Length();
		RightUp(up, speed, dt);

		_rotation = Quaternion.Normalize(_rotation + new Quaternion(_spin * (0.5f * dt), 0f) * _rotation);
		_position += _velocity * dt;
		SetAxes();

		ground = _track.Locate(_position, _hint);
		_hint = ground.Distance;
		Ground = ground;
		up = ground.Normal;
		float floor = 0f, wall = 0f, limit = _track.BarrierOffset;
		bool touching = false;
		int deepest = -1, wallPoint = -1;
		float depth = 0f, wallDepth = 0f;
		Vector3 floorAt = default, wallAt = default, wallNormal = default;
		for (int i = 0; i < _points.Length; i++)
		{
			ref readonly Vector3 p = ref _points[i];
			Vector3 arm = _x * p.X + _y * p.Y + _z * p.Z;
			Vector3 from = _position + arm - ground.Origin;
			float along = Vector3.Dot(from, ground.Along);
			from -= ground.Bend * (0.5f * along * along);
			float lateral = ground.Lateral + Vector3.Dot(from, ground.Right);
			float height = Vector3.Dot(from, up);
			if (height < TrackVisualSurface.MaxHeight)
				height -= _track.Extra(ground.Distance + along, lateral);
			if (height < 0f)
			{
				touching = true;
				if (-height > depth)
				{
					depth = -height;
					deepest = i;
					floorAt = _position + arm - up * height;
				}
				floor = MathF.Max(floor, Push(arm, up, -height, _s.FloorFriction));
			}
			float over = MathF.Abs(lateral) - limit;
			if (over > 0f)
			{
				Vector3 inward = ground.Right * -MathF.Sign(lateral);
				if (over > wallDepth)
				{
					wallDepth = over;
					wallPoint = i;
					wallNormal = inward;
					wallAt = _position + arm + inward * over;
				}
				wall = MathF.Max(wall, Push(arm, inward, over, _s.WallFriction));
			}
		}
		TouchingFloor = touching;
		DragSpeed += ((touching ? _velocity.Length() : 0f) - DragSpeed) * DragBlend;
		AddContact(deepest, floorAt, wallPoint, wallAt, wallNormal);

		speed = _velocity.Length();
		if (touching)
		{
			_velocity *= MathF.Max(0f, 1f - _s.Drag * dt / MathF.Max(speed, 0.01f));
			_spin *= MathF.Exp(-dt * (speed < _s.SlowSpeed ? _s.SlowSpinDamping : _s.SpinDamping));
		}
		else
			_spin *= MathF.Exp(-dt * _s.AirSpinDamping);

		float spin = _spin.Length();
		if (spin > _s.MaxSpin)
			_spin *= _s.MaxSpin / spin;
		float rise = Vector3.Dot(_velocity, up);
		if (rise > _s.MaxRise && Time > _s.MaxRiseFrom)
			_velocity -= up * (rise - _s.MaxRise);

		if (FeelHit(MathF.Max(floor, wall)) && HitCount < MaxHits)
		{
			bool onWall = wall > floor;
			_hits[HitCount++] = new DestroyedHit(onWall ? wallAt : floorAt, onWall ? wallNormal : up, _velocity,
				Math.Clamp(MathF.Max(floor, wall) / HitFull, 0f, 1f), onWall, ground.Distance);
		}
		Rest(touching, speed, up, dt);
	}

	// El par que la pone de panza. No es una ayuda que se note: rápida, casi no actúa, y casi derecha, tampoco
	private void RightUp(Vector3 normal, float speed, float dt)
	{
		SetAxes();
		float flat = Vector3.Dot(_y, normal);
		Vector3 torque = Vector3.Cross(_y, normal);
		float length = torque.Length();
		if (flat < 0f)
			torque = length < UpsideDown ? -_z : torque / length;
		float share = 1f - RideMotion.SmoothStep(_s.RightingSlow, _s.RightingFast, speed) * (1f - _s.RightingFastShare);
		_spin += torque * (_s.Righting * share * (flat < Upright ? 1f : UprightShare) * dt);
	}

	private void SetAxes()
	{
		_x = Vector3.Transform(Vector3.UnitX, _rotation);
		_y = Vector3.Transform(Vector3.UnitY, _rotation);
		_z = Vector3.Transform(Vector3.UnitZ, _rotation);
	}

	// Un par del mundo, dividido por la inercia de la nave en sus ejes
	private Vector3 OverInertia(Vector3 v) => _x * (Vector3.Dot(v, _x) / _s.PitchInertia) + _y * (Vector3.Dot(v, _y) / _s.YawInertia)
		+ _z * (Vector3.Dot(v, _z) / _s.RollInertia);

	// Un punto metido depth m en algo cuya cara mira hacia normal: rebote, rozamiento y la nave un poco hacia fuera. Devuelve la
	// fuerza del golpe (m/s)
	private float Push(Vector3 arm, Vector3 normal, float depth, float friction)
	{
		_position += normal * MathF.Min(depth * PushShare, MaxPush);
		Vector3 speed = Vector3.Cross(_spin, arm) + _velocity;
		float into = Vector3.Dot(speed, normal);
		if (into >= 0f)
			return 0f;
		float weight = 1f + Vector3.Dot(normal, Vector3.Cross(OverInertia(Vector3.Cross(arm, normal)), arm));
		float hit = -(1f + (into < -_s.BounceFrom ? _s.Bounce : 0f)) * into / weight;
		Vector3 impulse = normal * hit;
		Vector3 slide = speed - normal * into;
		float sliding = slide.Length();
		if (sliding > 0.01f)
		{
			slide /= sliding;
			float slideWeight = 1f + Vector3.Dot(slide, Vector3.Cross(OverInertia(Vector3.Cross(arm, slide)), arm));
			impulse -= slide * MathF.Min(friction * hit, sliding / slideWeight);
		}
		_velocity += impulse;
		_spin += OverInertia(Vector3.Cross(arm, impulse));
		return hit;
	}

	private static readonly float DragBlend = 1f - MathF.Exp(-StepTime / DragTime);

	// Lo que toca en este paso. El segundo punto del suelo, el que más lejos quede del más hundido
	private void AddContact(int deepest, Vector3 floorAt, int wallPoint, Vector3 wallAt, Vector3 wallNormal)
	{
		if (ContactCount >= MaxContacts)
			return;
		if (deepest < 0)
		{
			_contacts[ContactCount++] = new DestroyedContact(wallPoint >= 0, true, wallAt, default, false, wallNormal, _velocity, Ground.Distance);
			return;
		}
		Vector3 up = Ground.Normal, far = default;
		float best = FarFrom * FarFrom;
		bool found = false;
		for (int i = 0; i < _points.Length; i++)
		{
			ref readonly Vector3 p = ref _points[i];
			Vector3 at = _position + _x * p.X + _y * p.Y + _z * p.Z;
			float apart = Vector3.DistanceSquared(at, floorAt);
			if (apart <= best)
				continue;
			Vector3 from = at - Ground.Origin;
			float along = Vector3.Dot(from, Ground.Along);
			from -= Ground.Bend * (0.5f * along * along);
			float height = Vector3.Dot(from, up);
			if (height < TrackVisualSurface.MaxHeight)
				height -= _track.Extra(Ground.Distance + along, Ground.Lateral + Vector3.Dot(from, Ground.Right));
			if (height >= Touch)
				continue;
			best = apart;
			far = at - up * height;
			found = true;
		}
		_contacts[ContactCount++] = new DestroyedContact(true, false, floorAt, far, found, up, _velocity, Ground.Distance);
	}

	// true si se nota: como mucho uno cada HitWait
	private bool FeelHit(float hit)
	{
		if (hit <= HitFrom || _wait > 0f)
			return false;
		_wait = HitWait;
		float strength = Math.Clamp(hit / HitFull, 0f, 1f);
		_kick = _kick.With(new CameraKick(new Vector3(0f, -(KickPush + KickPushHard * strength), 0f),
			(Vector3.Dot(_spin, _z) >= 0f ? 1f : -1f) * KickRoll * strength));
		return true;
	}

	private void Rest(bool touching, float speed, Vector3 normal, float dt)
	{
		bool forced = Time > _s.ForcedStop;
		if (forced)
		{
			_velocity *= MathF.Exp(-ForcedDamping * dt);
			_spin *= MathF.Exp(-ForcedDamping * dt);
		}
		if (touching && speed < _s.RestSpeed && _spin.Length() < _s.RestSpin && (forced || Vector3.Dot(_y, normal) > RestFlat))
		{
			_rest += dt * RestGain;
			_velocity *= MathF.Exp(-Settling * dt);
			_spin *= MathF.Exp(-Settling * dt);
		}
		else
			_rest = MathF.Max(0f, _rest - dt);
		if (_rest < _s.RestTime * RestGain)
			return;
		_stopped = true;
		_velocity = _spin = Vector3.Zero;
	}
}
