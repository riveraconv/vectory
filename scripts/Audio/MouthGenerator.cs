using System;

namespace Vectory.Audio;

// Golpe de aire en la boca de un túnel (spec docs/sonido-9-tuneles.md, 5): genMouth de la maqueta
// designs/sonido-tuneles.html, entero en un búfer. Grave por dos paso bajo de 170 Hz más un soplo por paso banda que
// sube al entrar (220 → 880 Hz) y baja al salir (900 → 252 Hz). Sin basura (el búfer es de quien llama). Lógica pura.
public sealed class MouthGenerator
{
	public const double EnterSeconds = 0.55, ExitSeconds = 0.7;
	public const double BufferSeconds = 0.75;
	public const double TopSpeed = 110;       // m/s (396 km/h): k = v / 110…
	public const double MaxK = 1.25;          // …hasta 1,25 con boost
	public const double MouthAmp = 1.2;       // TV[1].mouth

	private const double LowPass = 170, LowPassQ = 0.7, BandQ = 1.4;
	private const double Attack = 0.035, Sweep = 0.35, FadeOut = 0.03;
	private const int BandStep = 32;          // el paso banda se recalcula cada 32 muestras

	private readonly double _sr;
	private readonly Biquad _l1 = new(), _l2 = new(), _bp = new();
	private readonly SynthRandom _rng = new(1);

	public MouthGenerator(double sampleRate)
	{
		_sr = sampleRate;
	}

	public static int Capacity(double sampleRate) => (int)Math.Ceiling(sampleRate * BufferSeconds);

	// k de una nave a v m/s
	public static double K(double speed) => Math.Min(Math.Max(speed, 0) / TopSpeed, MaxK);

	// El golpe de entrada (enter) o de salida con k y amplitud amp, con su semilla, en buffer; devuelve sus muestras
	public int Render(bool enter, double k, double amp, int seed, float[] buffer)
	{
		double fs = _sr;
		int n = Math.Min((int)Math.Floor(fs * (enter ? EnterSeconds : ExitSeconds)), buffer.Length);
		_l1.Clear();
		_l2.Clear();
		_bp.Clear();
		_l1.Set(BiquadType.LowPass, LowPass, LowPassQ, 0, fs);
		_l2.Set(BiquadType.LowPass, LowPass, LowPassQ, 0, fs);
		_rng.Reseed(seed);
		double a = amp * (0.35 + 0.65 * k) * (enter ? 1 : 0.7);
		double tau = enter ? 0.13 : 0.2;
		for (int j = 0; j < n; j++)
		{
			double t = j / fs;
			if (j % BandStep == 0)
			{
				double u = Math.Min(1, t / Sweep);
				_bp.Set(BiquadType.BandPass, enter ? 220 * Math.Pow(4, u) : 900 * Math.Pow(0.28, u), BandQ, 0, fs);
			}
			double e = t < Attack ? t / Attack : Math.Exp(-(t - Attack) / tau);
			double w = _rng.NextSigned();
			buffer[j] = (float)(a * e * (3 * _l2.Process(_l1.Process(w)) + 0.8 * _bp.Process(w)));
		}
		int f = (int)Math.Floor(fs * FadeOut);
		for (int i = 0; i < f && i < n; i++)
			buffer[n - 1 - i] *= (float)i / f;
		return n;
	}
}
