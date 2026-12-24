using System;

namespace Vectory.Ship;

public enum HeadlightMode
{
	Low,    // cortas
	High,   // largas
	Off     // apagadas
}

// Los faros de una nave (spec docs/luces-faros.md, 3): en automático, cortas de noche y apagadas de día, que se encienden en
// los túneles; al tocar el botón, manda lo elegido hasta el final de la carrera. Los rivales no lo tocan nunca. Puro.
public sealed class Headlights
{
	public const float FadeTime = 0.15f;   // s de apagado a encendido, y de cortas a largas

	// Ambientación de noche
	public bool Night { get; set; } = true;
	// 0 fuera de los túneles, 1 dentro, con la rampa de TunnelZone.Inside
	public float Tunnel { get; set; }

	// Lo elegido con el botón; null, en automático
	public HeadlightMode? Chosen { get; private set; }
	public HeadlightMode Mode => Chosen ?? (Night || Tunnel > 0.5f ? HeadlightMode.Low : HeadlightMode.Off);

	// Con los fundidos: 0 apagados – 1 encendidos, y 0 cortas – 1 largas
	public float On { get; private set; }
	public float High { get; private set; }

	private bool _started;

	// El botón: cortas → largas → apagadas → cortas, desde lo que se ve ahora
	public void Next() => Chosen = Mode switch
	{
		HeadlightMode.Low => HeadlightMode.High,
		HeadlightMode.High => HeadlightMode.Off,
		_ => HeadlightMode.Low
	};

	public void Update(float dt)
	{
		float on = Chosen.HasValue ? (Chosen == HeadlightMode.Off ? 0f : 1f) : Night ? 1f : Math.Clamp(Tunnel, 0f, 1f);
		// apagadas desde las largas: se van sin pasar por las cortas
		float high = Chosen == HeadlightMode.High ? 1f : Chosen == HeadlightMode.Off ? High : 0f;
		// la primera vez, sin fundido: la carrera empieza ya con ellos puestos
		float step = _started ? MathF.Max(0f, dt) / FadeTime : 1f;
		_started = true;
		On = Toward(On, on, step);
		High = On <= 0f ? 0f : Toward(High, high, step);
	}

	private static float Toward(float value, float target, float step) =>
		value + Math.Clamp(target - value, -step, step);
}
