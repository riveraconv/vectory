using System;

namespace Vectory.Ship;

// Lo que el idle mueve el casco dibujado: metros y radianes, en los ejes de la nave (ladeo positivo = lado derecho arriba,
// cabeceo positivo = morro arriba, como en ShipAttitude)
public readonly record struct IdlePose(float Rise, float Lateral, float Roll, float Pitch, float Yaw)
{
	public static IdlePose operator +(in IdlePose a, in IdlePose b) =>
		new(a.Rise + b.Rise, a.Lateral + b.Lateral, a.Roll + b.Roll, a.Pitch + b.Pitch, a.Yaw + b.Yaw);

	public static IdlePose operator *(in IdlePose a, float f) => new(a.Rise * f, a.Lateral * f, a.Roll * f, a.Pitch * f, a.Yaw * f);

	private const float Reach = 3.5f;             // m del centro de la nave a sus puntas
	private const float VisibleAngle = 0.0004f;   // rad: menos de medio píxel a 1440p

	// Si pasar de una pose a otra se nota a esa distancia, por lo que más se mueve una punta. Volver a quieta, siempre
	public static bool IsVisibleChange(in IdlePose from, in IdlePose to, float distance)
	{
		if (from == to)
			return false;
		if (to == default)
			return true;
		float travel = MathF.Abs(to.Rise - from.Rise) + MathF.Abs(to.Lateral - from.Lateral)
			+ Reach * (MathF.Abs(to.Roll - from.Roll) + MathF.Abs(to.Pitch - from.Pitch) + MathF.Abs(to.Yaw - from.Yaw));
		return travel > distance * VisibleAngle;
	}
}

// Ajustes del idle, los mismos para todas las naves (grupo «Idle» del Inspector del Player). Velocidades en km/h.
public struct IdleSettings
{
	public float FadeStart;     // el movimiento, entero hasta aquí...
	public float FadeEnd;       // ...y apagado desde aquí
	public float FxFadeStart;   // lo mismo para lo que sale de las bocas
	public float FxFadeEnd;
	public float Amount;        // 1 = entero, 0 = nave quieta
	public float Flame;         // intensidad de los thrusters, su luz y su calor: 1 = entera, 0 = apagados del todo
	public float Light;
	public float Heat;
	public float Vapor;         // opacidad del vapor; con 0 no sale

	public static readonly IdleSettings Default = new()
	{
		FadeStart = 40f,
		FadeEnd = 140f,
		FxFadeStart = 20f,
		FxFadeEnd = 110f,
		Amount = 1f,
		Flame = 1f,
		Light = 1f,
		Heat = 1f,
		Vapor = 1f
	};
}

// Cuánto idle hay según la velocidad (spec docs/naves-7-idle.md, 4.1 y 5.1): al acelerar sigue a la velocidad; al frenar
// vuelve poco a poco. Lógica pura.
public sealed class IdleFade
{
	public const float ReturnTime = 0.35f;   // s

	public float Value { get; private set; } = 1f;

	public static float Target(float kmh, float start, float end)
	{
		float t = Math.Clamp((kmh - start) / MathF.Max(end - start, 1e-3f), 0f, 1f);
		return 1f - t * t * (3f - 2f * t);
	}

	public void Update(float kmh, float start, float end, float dt)
	{
		float target = Target(kmh, start, end);
		if (target <= Value)
			Value = target;
		else
			Value += (target - Value) * (1f - MathF.Exp(-dt / ReturnTime));
	}
}

// Movimiento de una nave parada o casi parada (spec docs/naves-7-idle.md, 4), una instancia por nave: el balanceo, las
// correcciones, el ciclo de hundirse y el daño. Solo mueve el casco dibujado. Qué hace cada nave sale de su ficha
// (IdleProfile). Lógica pura; el azar, de un generador inyectado.
public sealed class IdleMotion
{
	// Paso máximo de los muelles y tope de un frame largo (una carga), en s
	private const float MaxStep = 1f / 120f;
	private const float MaxDelta = 0.25f;

	// Temblor que va y viene: q = base ± swing
	private const float TremorBase = 0.6f;
	private const float TremorSwing = 0.4f;
	private const float TremorFrequency = 0.13f;

	// Correcciones: cada cuánto, el muelle con el que vuelve y lo que mueve la deriva a ±1 (m y grados)
	public const float CorrectionMinTime = 1.7f;
	public const float CorrectionMaxTime = 3.6f;
	private const float CorrectionSwitchChance = 0.6f;
	private const float CorrectionSnapTime = 0.6f;
	private const float CorrectionSnapOmega = 15f;
	private const float CorrectionDriftOmega = 3f;
	private const float CorrectionDamping = 0.42f;
	private const float DriftRoll = -1.7f;
	private const float DriftLateral = 0.07f;
	private const float DriftYaw = 0.5f;
	private const float DriftSink = 0.012f;

	// Ciclo de hundirse: hasta SinkEnd se hunde y el resto la levantan (m y grados)
	public const float SinkPeriod = 3.3f;
	public const float SinkEnd = 0.62f;
	private const float SinkTop = 0.045f;
	private const float SinkDepth = 0.13f;
	private const float SinkPitchTop = 0.4f;
	private const float SinkPitchDepth = 1.15f;

	// Daño por nivel (0–3): cuánto más se mueve, escora (grados, hacia la izquierda), lo que baja (m) y tirones
	private static readonly float[] DamageScale = { 1f, 1.15f, 1.35f, 1.6f };
	private static readonly float[] DamageLean = { 0f, 0.5f, 2.4f, 4.6f };
	private static readonly float[] DamageSink = { 0f, 0f, 0.03f, 0.09f };
	private static readonly float[] DropMinTime = { 0f, 0f, 2.6f, 0.9f };
	private static readonly float[] DropMaxTime = { 0f, 0f, 5f, 2.3f };
	private static readonly float[] DropSpeed = { 0f, 0f, 0.75f, 1.35f };
	private const float DropStiffness = 46f;
	private const float DropDamping = 7f;
	private const float DamageBlendTime = 0.35f;   // s: al subir de nivel, la escora no aparece de golpe

	// Lo que quedaba al reiniciar se funde con el movimiento nuevo; por debajo de esto ya no se nota
	private const float CarryTime = 0.35f;
	private const float CarryEnd = 0.001f;

	private const double Turn = Math.PI * 2.0;
	private const float DegToRad = MathF.PI / 180f;
	private const double GoldenRatio = 0.6180339887498949;

	private readonly Random _random;
	private readonly double _phase;   // de 0 a 1: la de esta nave en todas sus ondas y su ciclo
	private readonly IdleFade _fade = new();
	private IdleProfile _profile;
	private double _time;

	private float _drift;
	private float _driftSpeed;
	private int _driftSide = 1;
	private float _driftPeriod;
	private float _driftLeft;
	private bool _snapping;   // tras una corrección, el muelle rápido
	private bool _rising;

	private int _damage;
	private float _damageScale = 1f;
	private float _damageLean;
	private float _damageSink;
	private float _drop;
	private float _dropSpeed;
	private float _dropLeft;

	private IdlePose _full;    // la pose sin Amount
	private IdlePose _carry;
	private float _carryWeight;
	private bool _carryPending;

	public IdleMotion(IdleProfile profile, int participant, Random random)
	{
		_profile = profile ?? IdleProfile.Default;
		_random = random;
		_phase = PhaseOf(participant);
		Reset();   // entra desde la nave quieta, también sin salto
	}

	// Lo que hay que sumar a la pose del casco
	public IdlePose Pose { get; private set; }

	// k: cuánto idle hay según la velocidad (0–1)
	public float K => _fade.Value;

	public IdleProfile Profile => _profile;

	// Segundos desde el último reinicio, con el desfase de la nave
	public double Time => _time + _phase * SinkPeriod;

	// Sucesos del último Update: hacia qué lado se iba al corregirse (−1 izquierda, 1 derecha, 0 nada), si empieza a subir
	// y si ha dado un tirón
	public int Correction { get; private set; }
	public bool Lift { get; private set; }
	public bool Drop { get; private set; }

	// Reparte las naves por la vuelta con la proporción áurea: con las ocho de la parrilla no hay dos a menos de 0,09
	public static double PhaseOf(int participant) => Fraction(participant * GoldenRatio);

	// Semilla del azar de una nave; salt separa el de sus bocas
	public static int SeedFor(int participant, int salt = 0) => 40503 + participant * 7919 + salt * 104729;

	// Recolocación: el movimiento empieza otra vez, sin salto (lo que quedaba se funde con lo nuevo)
	public void Reset()
	{
		Restart();
		CarryOver();
	}

	// Otra nave (F10): como Reset, con su ficha
	public void SetProfile(IdleProfile profile)
	{
		_profile = profile ?? IdleProfile.Default;
		Reset();
	}

	// La velocidad cambia de golpe (salida lanzada): la pose de ahora se va poco a poco en vez de desaparecer
	public void CarryOver() => _carryPending = true;

	// damageLevel: 0–3 (en TIME TRIAL, siempre 0). Con dt 0 (pausa) la pose no cambia.
	public void Update(float kmh, int damageLevel, in IdleSettings settings, float dt)
	{
		Correction = 0;
		Lift = false;
		Drop = false;
		if (!(dt > 0f))
			return;

		dt = MathF.Min(dt, MaxDelta);
		SetDamage(Math.Clamp(damageLevel, 0, 3));
		_fade.Update(kmh, settings.FadeStart, settings.FadeEnd, dt);

		int steps = (int)MathF.Ceiling(dt / MaxStep);
		float h = dt / steps;
		for (int i = 0; i < steps; i++)
			Step(h);

		IdlePose pose = Compute() * _fade.Value;
		if (_carryPending)
		{
			_carryPending = false;
			_carry = _full;
			_carryWeight = 1f;
		}
		_carryWeight *= MathF.Exp(-dt / CarryTime);
		if (_carryWeight < CarryEnd)
			_carryWeight = 0f;

		// Mezcla, no suma: así nunca se sale de las dos poses
		_full = pose * (1f - _carryWeight) + _carry * _carryWeight;
		Pose = _full * settings.Amount;
	}

	private void Restart()
	{
		_time = 0.0;
		_driftSide = _random.NextDouble() < 0.5 ? -1 : 1;
		_driftPeriod = Between(CorrectionMinTime, CorrectionMaxTime);
		_driftLeft = _driftPeriod * (1f - (float)_phase);
		_drift = _driftSide * (float)_phase;
		_driftSpeed = 0f;
		_snapping = false;
		_rising = CyclePosition() > SinkEnd;
		_drop = 0f;
		_dropSpeed = 0f;
		_dropLeft = Between(DropMinTime[_damage], DropMaxTime[_damage]);
		Correction = 0;
		Lift = false;
		Drop = false;
	}

	private void SetDamage(int level)
	{
		if (level == _damage)
			return;
		_damage = level;
		_dropLeft = Between(DropMinTime[level], DropMaxTime[level]);
	}

	private void Step(float h)
	{
		_time += h;
		if (_profile.Corrections)
			StepDrift(h);
		if (_profile.SinkCycle)
		{
			bool rising = CyclePosition() > SinkEnd;
			Lift |= rising && !_rising;
			_rising = rising;
		}

		float blend = 1f - MathF.Exp(-h / DamageBlendTime);
		_damageScale += (DamageScale[_damage] - _damageScale) * blend;
		_damageLean += (DamageLean[_damage] - _damageLean) * blend;
		_damageSink += (DamageSink[_damage] - _damageSink) * blend;
		StepDrop(h);
	}

	private void StepDrift(float h)
	{
		_driftLeft -= h;
		if (_driftLeft <= 0f)
		{
			Correction = _driftSide;
			if (_random.NextDouble() < CorrectionSwitchChance)
				_driftSide = -_driftSide;
			_driftPeriod = Between(CorrectionMinTime, CorrectionMaxTime);
			_driftLeft += _driftPeriod;
			_snapping = true;
		}
		float elapsed = _driftPeriod - _driftLeft;
		if (elapsed > CorrectionSnapTime)
			_snapping = false;
		float omega = _snapping ? CorrectionSnapOmega : CorrectionDriftOmega;
		float target = _driftSide * elapsed / _driftPeriod;
		_driftSpeed += ((target - _drift) * omega * omega - 2f * CorrectionDamping * omega * _driftSpeed) * h;
		_drift += _driftSpeed * h;
	}

	private void StepDrop(float h)
	{
		if (DropSpeed[_damage] > 0f)
		{
			_dropLeft -= h;
			if (_dropLeft <= 0f)
			{
				_dropLeft += Between(DropMinTime[_damage], DropMaxTime[_damage]);
				_dropSpeed -= DropSpeed[_damage];
				Drop = true;
			}
		}
		_dropSpeed += (-_drop * DropStiffness - _dropSpeed * DropDamping) * h;
		_drop += _dropSpeed * h;
	}

	private IdlePose Compute()
	{
		IdleSway sway = _profile.Sway;
		float tremor = TremorBase + TremorSwing * Sine(TremorFrequency, 0f);
		float rise = Sum(sway.Rise, tremor);
		float lateral = Sum(sway.Lateral, tremor);
		float roll = Sum(sway.Roll, tremor);
		float pitch = Sum(sway.Pitch, tremor);
		float yaw = Sum(sway.Yaw, tremor);

		if (_profile.Corrections)
		{
			rise -= DriftSink * MathF.Abs(_drift);
			lateral += DriftLateral * _drift;
			roll += DriftRoll * _drift;
			yaw += DriftYaw * _drift;
		}
		if (_profile.SinkCycle)
		{
			float u = CyclePosition();
			bool up = u > SinkEnd;
			// El morro llega abajo antes que la cola y empieza a subir después
			float sunk = up ? 1f - SmoothStep(SinkEnd, 0.95f, u) : SmoothStep(0f, SinkEnd, u);
			float nose = up ? 1f - SmoothStep(0.66f, 1f, u) : SmoothStep(0f, 0.5f, u);
			rise += SinkTop - SinkDepth * sunk;
			pitch += SinkPitchTop - SinkPitchDepth * nose;
		}

		IdlePose pose = new IdlePose(rise, lateral, roll * DegToRad, pitch * DegToRad, yaw * DegToRad) * _damageScale;
		return pose with { Rise = pose.Rise - _damageSink + _drop, Roll = pose.Roll + _damageLean * DegToRad };
	}

	private float Sum(IdleWave[] waves, float tremor)
	{
		float sum = 0f;
		for (int i = 0; i < waves.Length; i++)
		{
			ref readonly IdleWave w = ref waves[i];
			sum += w.Amplitude * (w.Tremor ? tremor : 1f) * Sine(w.Frequency, w.Phase);
		}
		return sum;
	}

	private float Sine(float frequency, float phase) => (float)Math.Sin(Turn * (frequency * _time + _phase) + phase);

	// Por dónde va del ciclo de hundirse (0–1)
	private float CyclePosition() => (float)Fraction(_time / SinkPeriod + _phase);

	private float Between(float min, float max) => min + (max - min) * (float)_random.NextDouble();

	private static double Fraction(double v) => v - Math.Floor(v);

	private static float SmoothStep(float from, float to, float v)
	{
		float t = Math.Clamp((v - from) / (to - from), 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}
