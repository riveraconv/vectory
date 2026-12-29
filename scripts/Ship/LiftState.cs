using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Ship;

// Una boca de sustentación en carrera (spec docs/naves-7-idle.md, 4.5): lo que empuja y si está soplando. La mueve
// LiftState. Lógica pura.
public sealed class LiftNozzle
{
	public const float RestLoad = 0.5f;

	public LiftNozzle(HullManifestLift mouth)
	{
		Name = mouth.Name;
		Position = mouth.Point;
		Radius = mouth.R;
		SlotRadius = mouth.SlotRadius;
	}

	public string Name { get; }
	public Vector3 Position { get; }     // en los ejes de la nave
	public float Radius { get; }
	public float SlotRadius { get; }     // radio de la ranura del vapor

	// L: cuánto empuja (0,12–1,25), sin contar el fallo del daño
	public float Load { get; internal set; } = RestLoad;
	// 1, o FailedOutput mientras falla con el daño
	public float Output { get; internal set; } = 1f;
	// T: potencia de su llama
	public float Power { get; internal set; }
	// Lo que sube (m) con el idle, respecto a la nave quieta
	public float Height { get; internal set; }

	// Soplo en curso (s que le quedan) y si ha empezado en el último Update
	public float PuffLeft { get; internal set; }
	public bool PuffStarted { get; internal set; }
	public bool Puffing => PuffLeft > 0f;

	internal float NextPuff;
}

// Las bocas de una nave (spec docs/naves-7-idle.md, 4.2–4.6), de la lista lift de su manifiesto: la carga de cada una según
// lo que baja o sube, sus soplos y la que falla con el daño. Sin bocas no hace nada. Lógica pura.
public sealed class LiftState
{
	public const float MinLoad = 0.12f;
	public const float MaxLoad = 1.25f;
	private const float LoadRate = 18f;   // 1/s
	public const float AirTime = 0.1f;    // s: al despegar; al volver al suelo, IdleFade.ReturnTime
	private const float GroundEnd = 0.002f;

	// Soplos sueltos: cada cuánto (÷ (PuffLoadBase + L)) y cuánto duran; los de los sucesos (s)
	private const float PuffMinInterval = 0.55f;
	private const float PuffMaxInterval = 1.30f;
	private const float PuffLoadBase = 0.6f;
	private const float PuffMinTime = 0.13f;
	private const float PuffMaxTime = 0.22f;
	public const float CorrectionPuffTime = 0.17f;
	public const float LiftPuffTime = 0.95f;
	public const float DropPuffTime = 0.3f;

	// La boca trasera izquierda falla por debajo de este valor de su vaivén: un 30 % del tiempo en el nivel 2 y un 47 % en el 3
	public const float FailedOutput = 0.08f;
	private const float FailLevel2 = -0.6f;
	private const float FailLevel3 = -0.1f;

	private readonly LiftNozzle[] _nozzles;
	private readonly int _failing;
	private readonly Random _random;
	private readonly IdleFade _fade = new();
	// En el aire se apagan: 1 en el suelo, 0 volando; negativo, sin empezar
	private float _ground = -1f;

	public LiftState(IReadOnlyList<HullManifestLift> mouths, Random random)
	{
		_random = random;
		_nozzles = new LiftNozzle[mouths?.Count ?? 0];
		for (int i = 0; i < _nozzles.Length; i++)
			_nozzles[i] = new LiftNozzle(mouths[i]);
		_failing = RearLeft(_nozzles);
		Reset();
	}

	public int Count => _nozzles.Length;
	public LiftNozzle this[int i] => _nozzles[i];

	// fx: cuánto sale de las bocas según la velocidad y si la nave va por el aire (0–1)
	public float Fx => _fade.Value * MathF.Max(0f, _ground);

	// La suma de las T de sus bocas
	public float TotalPower { get; private set; }

	// Para el sonido: la carga media de sus bocas, con la que falla, y si alguna ha empezado a soplar en el último Update
	public float MeanLoad { get; private set; } = LiftNozzle.RestLoad;
	public bool AnyPuffStarted { get; private set; }

	// Recolocación: sin soplos en curso. La carga sigue desde donde está, sin salto.
	public void Reset()
	{
		for (int i = 0; i < _nozzles.Length; i++)
		{
			LiftNozzle n = _nozzles[i];
			n.PuffLeft = 0f;
			n.PuffStarted = false;
			n.Output = 1f;
			n.NextPuff = Between(0f, PuffMaxInterval);
		}
	}

	// Después de motion.Update, con los mismos datos
	public void Update(IdleMotion motion, float kmh, int damageLevel, in IdleSettings settings, float dt, bool airborne = false)
	{
		for (int i = 0; i < _nozzles.Length; i++)
			_nozzles[i].PuffStarted = false;
		AnyPuffStarted = false;
		if (!(dt > 0f))
			return;

		_fade.Update(kmh, settings.FxFadeStart, settings.FxFadeEnd, dt);
		UpdateGround(airborne, dt);
		float fx = Fx;
		IdlePose pose = motion.Pose;
		IdleProfile profile = motion.Profile;
		float follow = 1f - MathF.Exp(-LoadRate * dt);
		bool blowing = fx > 0f;
		TotalPower = 0f;
		float load = 0f;
		for (int i = 0; i < _nozzles.Length; i++)
		{
			LiftNozzle n = _nozzles[i];
			// La boca que baja, empuja más
			float height = pose.Rise + n.Position.X * pose.Roll - n.Position.Z * pose.Pitch;
			n.Height = height;
			n.Load += (Math.Clamp(LiftNozzle.RestLoad - height * profile.LoadGain, MinLoad, MaxLoad) - n.Load) * follow;
			n.Output = i == _failing && Fails(damageLevel, motion.Time) ? FailedOutput : 1f;

			n.PuffLeft = MathF.Max(0f, n.PuffLeft - dt);
			if (blowing)
				Blow(n, motion, profile.VaporStyle, dt);
			n.Power = LiftFlame.Power(fx, n.Output, n.Load, n.Puffing);
			TotalPower += n.Power;
			load += n.Load * n.Output;
			AnyPuffStarted |= n.PuffStarted;
		}
		if (_nozzles.Length > 0)
			MeanLoad = load / _nozzles.Length;
	}

	private void UpdateGround(bool airborne, float dt)
	{
		float target = airborne ? 0f : 1f;
		if (_ground < 0f)
			_ground = target;
		_ground += (target - _ground) * (1f - MathF.Exp(-dt / (airborne ? AirTime : IdleFade.ReturnTime)));
		if (MathF.Abs(target - _ground) < GroundEnd)
			_ground = target;
	}

	private void Blow(LiftNozzle n, IdleMotion motion, VaporStyle style, float dt)
	{
		switch (style)
		{
			case VaporStyle.Puffs:
				n.NextPuff -= dt * (PuffLoadBase + n.Load);
				if (n.NextPuff <= 0f)
				{
					n.NextPuff = Between(PuffMinInterval, PuffMaxInterval);
					Puff(n, Between(PuffMinTime, PuffMaxTime));
				}
				break;
			case VaporStyle.Correction:
				if (motion.Correction != 0 && n.Position.X * motion.Correction > 0f)
					Puff(n, CorrectionPuffTime);
				break;
			case VaporStyle.Lift:
				if (motion.Lift)
					Puff(n, LiftPuffTime);
				break;
		}
		if (motion.Drop)
			Puff(n, DropPuffTime);
	}

	private static void Puff(LiftNozzle n, float time)
	{
		n.PuffLeft = MathF.Max(n.PuffLeft, time);
		n.PuffStarted = true;
	}

	// A ratos, con un vaivén irregular
	private static bool Fails(int damageLevel, double time) =>
		damageLevel >= 2 && Math.Sin(time * 23.0 + Math.Sin(time * 7.0) * 3.0) <= (damageLevel == 2 ? FailLevel2 : FailLevel3);

	// La más atrasada del lado izquierdo; −1 si no hay ninguna
	private static int RearLeft(LiftNozzle[] nozzles)
	{
		int found = -1;
		for (int i = 0; i < nozzles.Length; i++)
		{
			if (nozzles[i].Position.X < 0f && (found < 0 || nozzles[i].Position.Z > nozzles[found].Position.Z))
				found = i;
		}
		return found;
	}

	private float Between(float min, float max) => min + (max - min) * (float)_random.NextDouble();
}
