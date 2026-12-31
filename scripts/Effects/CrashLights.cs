using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Effects;

// La luz de los golpes medios y fuertes de todas las naves (spec docs/naves-12-choques.md, 10.1): dónde va cada una y cuánta
// fuerza le queda. Una por golpe (dos naves que chocan, también una), que se apaga sola; sin ninguna libre, se reutiliza la
// más floja. Lógica pura: quien dibuja es CrashLightPool.
public sealed class CrashLights
{
	public const float Medium = 1.3f, Strong = 2.5f, Wreck = 3.6f;
	public const float WallShare = 0.45f;   // contra el muro: con más, la barrera se quema
	public const float Distance = 1.7f;     // m del punto de contacto
	public const float FadeTime = 0.12f;    // s
	private const float Off = 0.02f;        // por debajo, apagada

	private readonly float[] _strength;
	private readonly Vector3[] _position;

	public CrashLights(int count)
	{
		_strength = new float[Math.Max(1, count)];
		_position = new Vector3[_strength.Length];
	}

	public int Count => _strength.Length;
	public float StrengthOf(int i) => _strength[i];
	public Vector3 PositionOf(int i) => _position[i];

	// amount: 1 = la de la spec. Los roces no encienden nada
	public void Hit(in CrashEvent e, float amount)
	{
		if (!e.IsStart || !(amount > 0f))
			return;
		bool wall = e.Kind == CrashKind.Barrier;
		int slot = Weakest();
		_strength[slot] = (e.Wreck ? Wreck : e.Level == ImpactLevel.Strong ? Strong : Medium) * (wall ? WallShare : 1f) * amount;
		// Contra el muro, hacia dentro de la pista; entre naves, hacia arriba: de lado quedaría dentro de un casco
		_position[slot] = e.Point + (wall ? e.Normal : e.Up) * Distance;
	}

	// Una luz suelta (la nave destruida; spec docs/naves-13-destruccion.md, 7). La de un rival no quita otra más fuerte
	public void Add(Vector3 position, float strength, bool own = true)
	{
		if (!(strength > 0f))
			return;
		int slot = Weakest();
		if (!own && _strength[slot] >= strength)
			return;
		_strength[slot] = strength;
		_position[slot] = position;
	}

	private int Weakest()
	{
		int slot = 0;
		for (int i = 1; i < _strength.Length; i++)
			if (_strength[i] < _strength[slot])
				slot = i;
		return slot;
	}

	public void Update(float dt)
	{
		if (!(dt > 0f))
			return;
		float keep = MathF.Exp(-dt / FadeTime);
		for (int i = 0; i < _strength.Length; i++)
		{
			_strength[i] *= keep;
			if (_strength[i] < Off)
				_strength[i] = 0f;
		}
	}
}
