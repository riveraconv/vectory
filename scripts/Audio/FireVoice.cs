using System;

namespace Vectory.Audio;

// Bucle del fuego (spec docs/naves-13-destruccion.md, 9; DS.fi de la maqueta designs/naves-destruccion.html): un fondo grave
// que respira y un crepitar blando, de medios, con el final fundido con el principio. Se calcula una vez, al montar la primera
// nave, y lo comparten todas. Lógica pura.
public static class FireLoop
{
	public const double Seconds = 6, SeamSeconds = 0.25;
	private const int Crackles = 95;
	private const int Seed = 0x0F13E;

	private static readonly object Lock = new();
	private static float[] _shared;
	private static double _sharedRate;

	public static float[] For(double sampleRate)
	{
		lock (Lock)
		{
			if (_shared == null || _sharedRate != sampleRate)
			{
				_shared = Render(sampleRate);
				_sharedRate = sampleRate;
			}
			return _shared;
		}
	}

	public static float[] Render(double fs)
	{
		var rng = new SynthRandom(Seed);
		int n = (int)Math.Floor(fs * Seconds), seam = (int)Math.Floor(fs * SeamSeconds);
		var t = new double[n + seam];

		// Fondo: ruido con dos pasos bajos y algo de medios, con un volumen que va cambiando
		var band = new Biquad();
		var band2 = new Biquad();
		band.Set(BiquadType.BandPass, 480, 0.6, 0, fs);
		band2.Set(BiquadType.BandPass, 1500, 0.5, 0, fs);
		double low = 0, low2 = 0, breath = 1, breathTo = 1, next = 0;
		for (int i = 0; i < t.Length; i++)
		{
			if (i >= next)
			{
				breathTo = 0.45 + 0.75 * rng.Next();
				next = i + fs * (0.08 + 0.2 * rng.Next());
			}
			breath += (breathTo - breath) * 0.0007;
			double x = rng.NextSigned();
			low += (x - low) * 0.014;
			low2 += (low - low2) * 0.05;
			t[i] = breath * (low2 * 2.7 + 0.13 * band.Process(x) + 0.045 * band2.Process(x));
		}

		var crackle = new Biquad();
		for (int k = 0; k < Crackles; k++)
		{
			int from = (int)(rng.Next() * (t.Length - fs * 0.05));
			double size = rng.Next(), length = fs * (0.004 + 0.018 * size * rng.Next());
			crackle.Clear();
			crackle.Set(BiquadType.BandPass, 500 + 1500 * rng.Next(), 1, 0, fs);
			double gain = 4 * (0.08 + 0.3 * Math.Pow(rng.Next(), 3));
			for (int i = 0; i < length * 3 && from + i < t.Length; i++)
				t[from + i] += gain * crackle.Process(rng.NextSigned()) * Math.Min(1, i / 20.0) * Math.Exp(-i / length * 1.6);
		}

		// Costura: el principio se funde con lo que sigue al final, a potencia constante
		var loop = new float[n];
		for (int i = 0; i < n; i++)
		{
			double u = i < seam ? (double)i / seam : 1;
			loop[i] = (float)(u < 1 ? t[i] * Math.Sqrt(u) + t[n + i] * Math.Sqrt(1 - u) : t[i]);
		}
		return loop;
	}
}

// El fuego de una nave: el bucle común, desde un punto distinto en cada una. Update pone el volumen (cada trozo) y Mix lo
// sigue por bloque de 128, en rampa: entra y sale sin clic. Con volumen 0 no calcula nada. Mono: el lado de los rivales lo
// pone su reproductor 3D. Sin basura. Lógica pura.
public sealed class FireVoice
{
	public const int BlockSize = 128;
	public const double SevereVolume = 0.18;   // en daño 3, con el 70 % de la maqueta
	public const double Tau = 0.15;            // s
	private const double SilentGain = 1e-4;

	private readonly double _sr;
	private readonly float[] _loop;
	private double _target, _factor = 1, _position;

	public FireVoice(double sampleRate, int seed)
	{
		_sr = sampleRate;
		_loop = FireLoop.For(sampleRate);
		_position = Math.Floor(new SynthRandom(seed).Next() * _loop.Length);
	}

	public double Gain { get; private set; }
	public bool Active => Gain > 0 || _target > 0;

	// amount: 1, el del daño 3; 0, sin fuego. factor: el Doppler (1 en tu nave)
	public void Update(double amount, double factor)
	{
		_target = SevereVolume * Math.Max(0, amount);
		_factor = factor;
	}

	// Callada desde el bloque siguiente (F10, lejos, salir)
	public void Reset() => _target = Gain = 0;

	// output[offset..offset+frames) con la voz, o ceros si está callada. Devuelve si ha sonado algo
	public bool Mix(float[] output, int offset, int frames)
	{
		bool any = false;
		for (int done = 0; done < frames; done += BlockSize)
			any |= Block(output, offset + done, Math.Min(BlockSize, frames - done));
		return any;
	}

	private bool Block(float[] output, int offset, int n)
	{
		double g = Gain;
		Gain = SynthMath.Follow(g, _target, Tau, n / _sr);
		if (_target <= 0 && Gain < SilentGain)
		{
			Gain = 0;
			if (g <= 0)
			{
				Array.Clear(output, offset, n);
				return false;
			}
		}
		double step = (Gain - g) / n;
		float[] loop = _loop;
		for (int i = 0; i < n; i++)
		{
			int k = (int)_position;
			double a = loop[k], b = loop[k + 1 < loop.Length ? k + 1 : 0];
			output[offset + i] = (float)((a + (b - a) * (_position - k)) * (g + step * (i + 1)));
			_position += _factor;
			if (_position >= loop.Length)
				_position -= loop.Length;
		}
		return true;
	}
}
