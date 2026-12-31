using System;

namespace Vectory.Menu;

// Cuándo sale el aviso de nave destruida y cuándo se le puede elegir algo (spec docs/naves-13-destruccion.md, 8.2): sale Delay
// segundos después de pararse la chatarra, con un fundido, y una tecla que ya estuviera pulsada al salir no elige nada hasta
// que se suelta. Lógica pura.
public sealed class DestroyedNotice
{
	public const float FadeTime = 0.45f;   // s
	private const float Rounding = 1e-4f;

	private readonly float _delay;
	private bool _released;   // la tecla de elegir se ha visto suelta desde que salió
	private float _elapsed;

	public DestroyedNotice(float delay) => _delay = MathF.Max(0f, delay);

	public bool Shown { get; private set; }
	public float Opacity => Shown ? Math.Clamp(_elapsed / FadeTime, 0f, 1f) : 0f;

	// Cada frame. stopped: s que lleva parada la chatarra (0 si aún se mueve). Devuelve si acaba de salir
	public bool Update(float stopped, float dt)
	{
		if (Shown)
		{
			_elapsed += dt;
			return false;
		}
		if (stopped <= 0f || stopped + Rounding < _delay)
			return false;
		Shown = true;
		return true;
	}

	// Cada frame, con la tecla de elegir. True si se acaba de pulsar con el aviso ya puesto
	public bool Accept(bool pressed)
	{
		if (!Shown)
			return false;
		if (!pressed)
		{
			_released = true;
			return false;
		}
		bool chosen = _released;
		_released = false;
		return chosen;
	}
}
