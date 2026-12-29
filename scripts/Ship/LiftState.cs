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

	// fx: cuánto sale de las bocas según la velocidad (0–1)
	public float Fx => _fade.Value;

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
	public void Update(IdleMotion motion, float kmh, int damageLevel, in IdleSettings settings, float dt)
	{
		for (int i = 0; i < _nozzles.Length; i++)
			_nozzles[i].PuffStarted = false;
		if (!(dt > 0f))
			return;

		_fade.Update(kmh, settings.FxFadeStart, settings.FxFadeEnd, dt);
		IdlePose pose = motion.Pose;
		IdleProfile profile = motion.Profile;
		float follow = 1f - MathF.Exp(-LoadRate * dt);
		bool blowing = _fade.Value > 0f;
		for (int i = 0; i < _nozzles.Length; i++)
		{
			LiftNozzle n = _nozzles[i];
			// La boca que baja, empuja más
			float height = pose.Rise + n.Position.X * pose.Roll - n.Position.Z * pose.Pitch;
			n.Load += (Math.Clamp(LiftNozzle.RestLoad - height * profile.LoadGain, MinLoad, MaxLoad) - n.Load) * follow;
			n.Output = i == _failing && Fails(damageLevel, motion.Time) ? FailedOutput : 1f;

			n.PuffLeft = MathF.Max(0f, n.PuffLeft - dt);
			if (blowing)
				Blow(n, motion, profile.VaporStyle, dt);
		}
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
