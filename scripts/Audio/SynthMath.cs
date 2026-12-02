using System;

namespace Vectory.Audio;

// Funciones sueltas del sintetizador (blep, smf y los suavizados de las maquetas). Lógica pura.
public static class SynthMath
{
	public const double Tau = 6.2832;   // 2π redondeado, como la maqueta

	// Corrección polyBLEP de una sierra en la fase t (0–1) con paso dt
	public static double Blep(double t, double dt)
	{
		if (t < dt)
		{
			t /= dt;
			return t + t - t * t - 1;
		}
		if (t > 1 - dt)
		{
			t = (t - 1) / dt;
			return t * t + t + t + 1;
		}
		return 0;
	}

	// smoothstep con x limitado a 0–1
	public static double Smooth(double x)
	{
		x = x < 0 ? 0 : x > 1 ? 1 : x;
		return x * x * (3 - 2 * x);
	}

	// Suavizado con constante de tiempo τ: x + (objetivo − x) · (1 − e^(−dt/τ))
	public static double Follow(double x, double target, double tau, double dt) => x + (target - x) * (1 - Math.Exp(-dt / tau));
}
