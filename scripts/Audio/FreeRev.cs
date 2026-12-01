using System;

namespace Vectory.Audio;

// Revolucionar parado (decisión del usuario, adelanta parte de «arranque en parrilla» de docs/sonido-1c-motor-5b.md, 7):
// con W y la nave parada o casi, los motores suben de vueltas como si fuera a RevSpeed de la punta, y bajan al soltar.
// Desde FadeFrom de la punta se funde con el tono de la velocidad y desde FadeTo ya no cuenta. Se oye sobre todo en la
// cuenta atrás de RACE (la nave no se mueve, pero W llega al motor). Del Inspector (subgrupo «Revoluciones parado» del
// Player). Datos puros.
public sealed class FreeRevSettings
{
	public bool On = true;
	public float RevSpeed = 0.6f;   // a fondo, suena como a esta fracción de la punta
	public float Rise = 0.3f;       // s: τ al pisar
	public float Fall = 0.6f;       // s: τ al soltar
	public float FadeFrom = 0.05f;  // fracción de la punta: desde aquí se va fundiendo…
	public float FadeTo = 0.15f;    // …y desde aquí ya no cuenta
}

public static class FreeRevMath
{
	// Peso de las vueltas propias según la velocidad s: 1 parado, 0 desde FadeTo, suave entre medias
	public static double Weight(double s, FreeRevSettings r)
	{
		double span = r.FadeTo - r.FadeFrom;
		if (span <= 0)
			return s < r.FadeTo ? 1 : 0;
		return 1 - SynthMath.Smooth((s - r.FadeFrom) / span);
	}

	// La velocidad con la que suenan los motores: la real, o la de las vueltas (revs 0–1) si es mayor
	public static double EngineSpeed(double s, double revs, FreeRevSettings r) =>
		r.On ? Math.Max(s, r.RevSpeed * revs * Weight(s, r)) : s;
}
