using System;

namespace Vectory.Ship;

// El siniestro de una nave (spec docs/naves-12-choques.md, 6): salta, da una vuelta de campana entera en el primer vuelo, cae,
// bota y vuelve a caer; se acaba cuando, ya en el suelo, deja de girar. Lleva la cuenta de las caídas y por dónde va la vuelta.
// El salto es de ShipVertical y el giro, de SpinState. Lógica pura.
public sealed class WreckState
{
	public const int Falls = 2;

	private float _time;

	public bool Active { get; private set; }

	// Caídas del siniestro en curso
	public int Landings { get; private set; }

	// Hacia dónde da la vuelta: +1 se tumba a la izquierda, −1 a la derecha
	public float Side { get; private set; } = 1f;

	// Parte del primer vuelo que lleva, de 0 a 1: justo 1 en el paso en que cae, dure lo que dure. En lo demás, 0
	public float Turn { get; private set; }

	// Siniestros desde que existe (Reset no los quita)
	public int Count { get; private set; }

	public void Start(float side)
	{
		Active = true;
		Landings = 0;
		Side = side < 0f ? -1f : 1f;
		Turn = 0f;
		_time = 0f;
		Count++;
	}

	// Un paso en el aire. height: m que le faltan para tocar; climb: m/s hacia arriba respecto a la pista. La vuelta se reparte
	// entre lo que lleva volando y lo que le queda, así acaba a la vez que el vuelo aunque la pista suba, baje o se incline
	public void Fly(float height, float climb, float gravity, float dt)
	{
		if (!Active || Landings > 0)
		{
			Turn = 0f;
			return;
		}
		_time += dt;
		float g = MathF.Max(0.1f, gravity);
		float left = (climb + MathF.Sqrt(climb * climb + 2f * g * MathF.Max(0f, height))) / g;
		Turn = MathF.Max(Turn, _time / (_time + MathF.Max(0f, left)));
	}

	// Una caída. Devuelve si después bota
	public bool Land()
	{
		Landings++;
		Turn = Landings == 1 ? 1f : 0f;
		return Landings < Falls;
	}

	// En el suelo, un paso
	public void Slide() => Turn = 0f;

	public void End()
	{
		Active = false;
		Turn = 0f;
	}
}
