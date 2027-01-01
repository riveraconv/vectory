using System;
using System.Threading.Tasks;

namespace Vectory.Audio;

public enum BurstSoundKind
{
	Water,
	Dust,
	Sparks
}

// Las explosiones del rastro, calculadas enteras (spec docs/naves-10-rastro.md, 8.2; golpe() de designs/naves-rastro.html, portada
// tal cual). Lógica pura.
public static class BurstGenerator
{
	public const double Peak = 0.85, FadeSeconds = 0.08;

	public static double Seconds(BurstSoundKind kind) => kind switch
	{
		BurstSoundKind.Water => 1.5,
		BurstSoundKind.Dust => 1.3,
		_ => 1.15
	};

	public static float[] Render(BurstSoundKind kind, double fs, int seed)
	{
		var x = new double[(int)(fs * Seconds(kind))];
		var rng = new SynthRandom(seed);
		switch (kind)
		{
			case BurstSoundKind.Water:
				Water(x, fs, rng);
				break;
			case BurstSoundKind.Dust:
				Dust(x, fs, rng);
				break;
			default:
				Sparks(x, fs, rng);
				break;
		}
		double peak = 0;
		for (int i = 0; i < x.Length; i++)
			peak = Math.Max(peak, Math.Abs(x[i]));
		double gain = peak > 0 ? Peak / peak : 0, cut = Math.Floor(fs * FadeSeconds);
		var y = new float[x.Length];
		for (int i = 0; i < y.Length; i++)
			y[i] = (float)(x[i] * gain * Math.Min(1, (x.Length - 1 - i) / cut));
		return y;
	}

	// Sube en a s y cae con d
	private static double At(double t, double a, double d) => Math.Min(1, t / a) * Math.Exp(-Math.Max(0, t - a) / d);

	private static Biquad Filter(BiquadType type, double hz, double q, double fs)
	{
		var b = new Biquad();
		b.Set(type, hz, q, 0, fs);
		return b;
	}

	// Bofetada grave y blanda, cortina que se abre y lluvia fina que cae después
	private static void Water(double[] o, double fs, SynthRandom rng)
	{
		Biquad l = Filter(BiquadType.LowPass, 420, 0.7, fs), l2 = Filter(BiquadType.LowPass, 700, 0.7, fs);
		Biquad b1 = Filter(BiquadType.BandPass, 1500, 0.6, fs), b2 = Filter(BiquadType.BandPass, 3300, 0.6, fs);
		Biquad h = Filter(BiquadType.HighPass, 4200, 0.7, fs), lp = Filter(BiquadType.LowPass, 8500, 0.7, fs);
		double m = 1, target = 1, next = 0;
		for (int i = 0; i < o.Length; i++)
		{
			double t = i / fs;
			if (i >= next)
			{
				target = 0.45 + rng.Next() * 0.55;
				next = i + fs / 38 * (0.5 + rng.Next());
			}
			m += (target - m) * 0.006;
			double x = rng.NextSigned();
			o[i] = l.Process(x) * 3.2 * At(t, 0.006, 0.07) + l2.Process(rng.NextSigned()) * 1.1 * At(t, 0.02, 0.14)
				+ m * (b1.Process(x) * 1.5 * At(t, 0.018, 0.2) + b2.Process(x) * 1.25 * At(t, 0.035, 0.3))
				+ lp.Process(h.Process(rng.NextSigned())) * 0.24 * m * At(t, 0.12, 0.4);
		}
	}

	// Golpe de aire sordo y soplo arenoso
	private static void Dust(double[] o, double fs, SynthRandom rng)
	{
		Biquad l = Filter(BiquadType.LowPass, 210, 0.8, fs), b = Filter(BiquadType.BandPass, 620, 0.5, fs);
		Biquad b2 = Filter(BiquadType.BandPass, 1700, 0.5, fs);
		Biquad h = Filter(BiquadType.HighPass, 2600, 0.7, fs), lp = Filter(BiquadType.LowPass, 6000, 0.7, fs);
		double m = 1, target = 1, next = 0;
		for (int i = 0; i < o.Length; i++)
		{
			double t = i / fs;
			if (i >= next)
			{
				target = 0.3 + rng.Next() * 0.7;
				next = i + fs / 60 * (0.5 + rng.Next());
			}
			m += (target - m) * 0.01;
			double x = rng.NextSigned();
			o[i] = l.Process(x) * 5 * At(t, 0.014, 0.11) + b.Process(x) * 2 * At(t, 0.02, 0.2)
				+ m * (b2.Process(rng.NextSigned()) * 0.8 * At(t, 0.03, 0.28)
					+ lp.Process(h.Process(rng.NextSigned())) * 0.14 * At(t, 0.05, 0.3));
		}
	}

	// Roce de los bajos con agarrones, vibración de chasis y siseo: sin chasquidos ni notas
	private static void Sparks(double[] o, double fs, SynthRandom rng)
	{
		const double T = 0.3;
		Biquad h = Filter(BiquadType.HighPass, 700, 0.7, fs), l = Filter(BiquadType.LowPass, 4200, 0.7, fs);
		Biquad r1 = Filter(BiquadType.LowPass, 300, 0.7, fs), r2 = Filter(BiquadType.LowPass, 300, 0.7, fs);
		Biquad g = Filter(BiquadType.LowPass, 150, 0.8, fs);
		Biquad s1 = Filter(BiquadType.HighPass, 3000, 0.7, fs), s2 = Filter(BiquadType.HighPass, 3000, 0.7, fs);
		Biquad s3 = Filter(BiquadType.LowPass, 9000, 0.7, fs);
		double m = 1, target = 1, next = 0, f = 1, fizz = 1, nextFizz = 0;
		for (int i = 0; i < o.Length; i++)
		{
			double t = i / fs;
			if (i >= next)
			{
				target = 0.3 + rng.Next() * 0.7;
				next = i + fs / 45 * (0.5 + rng.Next());
			}
			m += (target - m) * 0.006;
			if (i >= nextFizz)
			{
				fizz = 0.45 + rng.Next() * 0.55;
				nextFizz = i + fs / 30 * (0.5 + rng.Next());
			}
			f += (fizz - f) * 0.003;
			double u = t / T, e = Math.Min(1, t / 0.008) * (u < 0.45 ? 1 : Math.Exp(-(u - 0.45) * 4));
			o[i] = g.Process(rng.NextSigned()) * 5.5 * At(t, 0.004, 0.05)
				+ m * e * (0.62 * l.Process(h.Process(rng.NextSigned())) + 2.1 * r2.Process(r1.Process(rng.NextSigned())))
				+ 0.34 * f * s3.Process(s2.Process(s1.Process(rng.NextSigned()))) * Math.Min(1, t / 0.012)
					* (t < T * 0.6 ? 1 : Math.Exp(-(t - T * 0.6) / 0.24));
		}
	}
}

// Las variantes de cada explosión. Se calculan una vez, en otro hilo, al montar la primera carrera, y valen para todas las naves:
// al sonar no se calcula ni se reserva nada. Lógica pura.
public sealed class BurstSoundBank
{
	public const int Kinds = 3, Variants = 3;
	private const int Seed = 0x0B457;

	private static readonly object Lock = new();
	private static BurstSoundBank _shared;
	private static double _sharedRate;

	private readonly float[][] _sounds = new float[Kinds * Variants][];
	private volatile bool _ready;

	public bool Ready => _ready;

	public float[] Get(BurstSoundKind kind, int variant) => _sounds[(int)kind * Variants + variant];

	// El de esta frecuencia, que quizá aún se esté calculando (Ready)
	public static BurstSoundBank For(double sampleRate)
	{
		lock (Lock)
		{
			if (_shared != null && _sharedRate == sampleRate)
				return _shared;
			var bank = new BurstSoundBank();
			_shared = bank;
			_sharedRate = sampleRate;
			Task.Run(() =>
			{
				try
				{
					bank.Render(sampleRate);
				}
				catch (Exception e)
				{
					Console.Error.WriteLine($"[Audio] burst sounds failed: {e}");   // las explosiones irán sin sonido
				}
			});
			return bank;
		}
	}

	// Calculado aquí mismo (pruebas)
	public static BurstSoundBank Rendered(double sampleRate)
	{
		var bank = new BurstSoundBank();
		bank.Render(sampleRate);
		return bank;
	}

	private void Render(double fs)
	{
		for (int k = 0; k < Kinds; k++)
			for (int v = 0; v < Variants; v++)
				_sounds[k * Variants + v] = BurstGenerator.Render((BurstSoundKind)k, fs, Seed + 101 * k + 11 * v);
		_ready = true;
	}
}

// Las explosiones de una nave: variante al azar y velocidad × 0,92–1,08. Caben varias a la vez, que se montan unas sobre otras; si no
// hay sitio, sale la más antigua. Mono. Sin basura. Lógica pura.
public sealed class BurstVoice
{
	public const double WaterGain = 0.31, DustGain = 0.30, SparksGain = 0.25;
	public const double MaxStrength = 1.2, MinRate = 0.92, RateRange = 0.16;
	private const int Places = 6;   // las dos a la vez, cada 0,7 s, con colas de 1,4 s

	private readonly BurstSoundBank _bank;
	private readonly SynthRandom _rng;
	private readonly LandingVoice[] _voices = new LandingVoice[Places];
	private readonly long[] _order = new long[Places];
	private long _played;
	private double _volume;

	public BurstVoice(double sampleRate, int seed, BurstSoundBank bank)
	{
		_bank = bank;
		_rng = new SynthRandom(seed);
		for (int i = 0; i < Places; i++)
			_voices[i] = new LandingVoice(sampleRate);
	}

	public long Played => _played;

	public bool Active
	{
		get
		{
			for (int i = 0; i < Places; i++)
				if (_voices[i].Active)
					return true;
			return false;
		}
	}

	public static double Gain(BurstSoundKind kind, double k) => (kind switch
	{
		BurstSoundKind.Water => WaterGain,
		BurstSoundKind.Dust => DustGain,
		_ => SparksGain
	}) * (0.45 + 0.55 * Math.Min(MaxStrength, Math.Max(0, k)));

	// Lo que puede durar, a la velocidad más lenta
	public static double LongestSeconds(BurstSoundKind kind) => BurstGenerator.Seconds(kind) / MinRate;

	// k: la fuerza de la explosión (BurstSettings.Strength)
	public void Play(BurstSoundKind kind, double k)
	{
		if (!_bank.Ready)
			return;
		int place = 0;
		for (int i = 0; i < Places; i++)
		{
			if (!_voices[i].Active)
			{
				place = i;
				break;
			}
			if (_order[i] < _order[place])
				place = i;
		}
		float[] sound = _bank.Get(kind, Math.Min(BurstSoundBank.Variants - 1, (int)(_rng.Next() * BurstSoundBank.Variants)));
		_voices[place].Play(sound, sound.Length, Gain(kind, k), MinRate + RateRange * _rng.Next());
		_order[place] = ++_played;
	}

	// Fundido de 5 ms
	public void Cut()
	{
		for (int i = 0; i < Places; i++)
			_voices[i].Cut();
	}

	// Callada al momento
	public void Stop()
	{
		for (int i = 0; i < Places; i++)
			_voices[i].Stop();
	}

	// output[offset..offset+n) con lo que suena, × volume (en rampa), o ceros. Devuelve si ha sonado algo
	public bool Mix(float[] output, int offset, int n, double volume)
	{
		Array.Clear(output, offset, n);
		double from = _volume, step = (volume - from) / n;
		_volume = volume;
		bool any = false;
		for (int v = 0; v < Places; v++)
		{
			LandingVoice voice = _voices[v];
			if (!voice.Active)
				continue;
			any = true;
			voice.AddTo(output, offset, n, from, step);
		}
		return any;
	}
}

// Las explosiones de los rivales que suenan a la vez: como mucho Max. Si no hay sitio, entra la nueva solo si está más cerca que la
// más lejana de las que suenan, que se corta. Lógica pura.
public sealed class BurstSoundLimit
{
	public const int Max = 3;

	private readonly int[] _ship = new int[Max];
	private readonly double[] _left = new double[Max];
	private readonly float[] _distance = new float[Max];

	public int Count
	{
		get
		{
			int n = 0;
			for (int i = 0; i < Max; i++)
				if (_left[i] > 0)
					n++;
			return n;
		}
	}

	public void Step(double dt)
	{
		for (int i = 0; i < Max; i++)
			_left[i] -= dt;
	}

	// Si puede sonar la de ship, a distance m y de como mucho seconds s. cut: la nave cuya explosión hay que cortar, o −1
	public bool TryStart(int ship, float distance, double seconds, out int cut)
	{
		cut = -1;
		int place = -1, farthest = 0;
		for (int i = 0; i < Max; i++)
		{
			if (_left[i] <= 0)
				place = i;
			else if (_distance[i] > _distance[farthest])
				farthest = i;
		}
		if (place < 0)
		{
			if (distance >= _distance[farthest])
				return false;
			place = farthest;
			cut = _ship[place];
			for (int i = 0; i < Max; i++)   // cortarla calla todo lo de esa nave
				if (_ship[i] == cut)
					_left[i] = 0;
		}
		_ship[place] = ship;
		_distance[place] = distance;
		_left[place] = seconds;
		return true;
	}
}
