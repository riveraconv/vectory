using System;

namespace Vectory.Circuit;

// Cuenta lo que una nave pasa atascada: en contacto con el muro o con otra nave y a menos de MaxSpeed (spec
// docs/naves-9-colision.md, 5.3). Solo mide: no mueve la nave. En el aire no cuenta. Lógica pura: no depende de Godot.
public sealed class StuckDetector
{
	public const float MaxSpeed = 10f / 3.6f;   // m/s
	public const float Limit = 3f;              // s seguidos: más, una tanda del simulador no vale

	public float Current { get; private set; }   // s seguidos que lleva atascada
	public float Longest { get; private set; }   // la racha más larga
	public float Total { get; private set; }     // s en toda la carrera

	public void Update(float dt, bool contact, float speed, bool airborne = false)
	{
		if (airborne || !contact || speed >= MaxSpeed)
		{
			Current = 0f;
			return;
		}
		Current += dt;
		Total += dt;
		Longest = MathF.Max(Longest, Current);
	}
}
