using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Una voz de núcleo «soplo» (spec docs/sonido-3-motores-naves.md, 4.2; blowVoice de la maqueta
// designs/sonido-motores-naves.html): ruido blanco por las bandas afinadas a la nota, cuerpo de ruido marrón en paso
// bajo y, si la nave lo lleva, tono de dos osciladores desafinados ±7 cents. SetRate fija, una vez por bloque, el factor
// de tono y el desafinado del bamboleo; Sample da la muestra. Cada ruido lleva su propio generador con semilla (en la
// maqueta son bucles aparte). La usan tu nave, el golpe al retomar y los rivales. Sin basura. Lógica pura.
public sealed class BlowCore
{
	private const double BodyRatio = 0.6;
	private const double BodyQ = 1.08;   // 0,7 dB de Web Audio
	private const double ToneGain = 0.22;
	private const double ToneDetune = 7;   // cents

	// Suma de senos de los armónicos 1–4 (1 · 0,35 · 0,15 · 0,06), normalizada a pico 1 como un PeriodicWave
	public static readonly double ToneNorm = ComputeToneNorm();

	private readonly ShipCore _core;
	private readonly double _sr;
	private readonly SynthRandom _white, _brown;
	private readonly Biquad[] _bands;
	private readonly double[] _bandGain;
	private readonly Biquad _body = new();
	private double _br, _ph1, _ph2, _inc1, _inc2;

	public BlowCore(ShipCore core, double sampleRate, int seed)
	{
		_core = core;
		_sr = sampleRate;
		_white = new SynthRandom(seed * 7919 + 1);
		_brown = new SynthRandom(seed * 7919 + 2);
		_bands = new Biquad[core.Bands.Length];
		_bandGain = new double[core.Bands.Length];
		for (int i = 0; i < _bands.Length; i++)
		{
			_bands[i] = new Biquad();
			_bandGain[i] = BandGain(core.F0 * core.Bands[i].Ratio, core.Bands[i].Amp, core.Bands[i].Q, sampleRate);
		}
		SetRate(1, 0);
	}

	public ShipCore Core => _core;

	// Ganancia fija de una banda (4.2): iguala el nivel de bandas de distinta anchura, con la frecuencia de reposo
	public static double BandGain(double f, double amp, double q, double sampleRate) =>
		amp * 0.13 / (0.29 * Math.Sqrt(f / q / (sampleRate / 2)));

	// Factor de tono y desafinado del bamboleo (cents, a las bandas y al tono); una vez por bloque
	public void SetRate(double rate, double cents)
	{
		ShipCore c = _core;
		double f = c.F0 * rate, det = Math.Pow(2, cents / 1200);
		for (int i = 0; i < _bands.Length; i++)
			_bands[i].Set(BiquadType.BandPass, f * c.Bands[i].Ratio * det, c.Bands[i].Q, 0, _sr);
		_body.Set(BiquadType.LowPass, BodyRatio * f, BodyQ, 0, _sr);
		if (c.Tone > 0)
		{
			double t = Math.Pow(2, ToneDetune / 1200);
			_inc1 = f * det / t / _sr;
			_inc2 = f * det * t / _sr;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample()
	{
		ShipCore c = _core;
		double wh = 0.5 * _white.NextSigned();
		double x = 0;
		for (int i = 0; i < _bands.Length; i++)
			x += _bands[i].Process(wh) * _bandGain[i];
		_br = (_br + 0.02 * _brown.NextSigned()) / 1.02;
		x += _body.Process(_br * 3.5) * c.Body;
		if (c.Tone > 0)
		{
			_ph1 += _inc1;
			if (_ph1 >= 1)
				_ph1 -= 1;
			_ph2 += _inc2;
			if (_ph2 >= 1)
				_ph2 -= 1;
			x += (Harmonics(_ph1) + Harmonics(_ph2)) * ToneNorm * c.Tone * ToneGain;
		}
		return x;
	}

	// sen φ + 0,35·sen 2φ + 0,15·sen 3φ + 0,06·sen 4φ, con un solo seno y un solo coseno
	private static double Harmonics(double phase)
	{
		double a = 2 * Math.PI * phase, s = Math.Sin(a), co = Math.Cos(a);
		double s2 = 2 * s * co, c2 = 1 - 2 * s * s;
		return s + 0.35 * s2 + 0.15 * (3 * s - 4 * s * s * s) + 0.06 * (2 * s2 * c2);
	}

	private static double ComputeToneNorm()
	{
		double peak = 0;
		for (int i = 0; i < 8192; i++)
			peak = Math.Max(peak, Math.Abs(Harmonics(i / 8192.0)));
		return 1 / peak;
	}
}
