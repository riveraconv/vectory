using System;

namespace Vectory.Audio;

// Generador del aterrizaje (spec docs/sonido-7-aterrizaje.md v2.0, 3; genLanding de la maqueta designs/sonido-aterrizaje.html,
// pasado casi línea a línea): calcula el sonido entero, muestra a muestra, en un búfer. Siete capas, en el orden de la
// maqueta (así una semilla da siempre el mismo sonido): golpe de chasis, portazo, gonk de casco, crujido y, en medio y
// fuerte, roce, granos de rascado y chispas de soldadura. Salida: tanh(1,3·x)/tanh(1,3), paso bajo 7500 Hz, × 0,87 y
// los últimos 60 ms a 0 en línea recta. Mono, como la maqueta. Búferes y filtros reservados al crearlo: Render no
// reserva memoria. Lógica pura.
public sealed class LandingGenerator
{
	public const double MaxSeconds = 2;    // búfer reservado (el fuerte dura 1,54 s)

	// LAND de la maqueta
	private const double Pf = 1.2, DurMul = 1.4, Out = 0.87;
	private const double Thud = 1.35, Crunch = 0.8, Scrape = 0.85, Grains = 0.8, Rumble = 1.7;
	private const double BandLo = 500, BandHi = 3200, GrainLo = 700, GrainHi = 2800, GrainQLo = 1.5, GrainQHi = 3;
	private const double Slip = 45, SlipLo = 0.35, SlipMs = 4;
	private const double GonkF0 = 72, GonkGain = 240;
	private static readonly double[] GonkR = { 1, 1.5, 2.3, 3.1 }, GonkT = { 0.45, 0.3, 0.18, 0.1 }, GonkG = { 1, 0.6, 0.4, 0.25 };
	private const double SzDens = 900, SzCrack = 1.5, SzFizz = 0.45, SzPops = 7, SzTail = 0.25, SzFlick = 45, SzLo = 2600,
		SzHi = 7000, SzAmp = 2.6;
	private static readonly double[] PlateR = { 1, 1.47, 1.81, 2.33, 2.65, 3.03, 3.62, 4.17 };
	private const double MinSeconds = 1.2, TailSeconds = 0.45, FadeSeconds = 0.06;

	private readonly double _fs;
	private readonly float[] _buf;
	private float[] _out;   // el búfer del aterrizaje que se está calculando
	private readonly SynthRandom _rng = new(1);
	// Filtros, reservados una vez: golpe (2), portazo (2 + 2 + panel 8), gonk (5 + 1), grano (1), roce (4), chispas (4), salida (1)
	private readonly Biquad _thudA = new(), _thudB = new();
	private readonly Biquad _doorW1 = new(), _doorW2 = new(), _doorB1 = new(), _doorB2 = new();
	private readonly Biquad[] _plate = new Biquad[8];
	private readonly double[] _plateG = new double[8];
	private readonly Biquad[] _gonk = new Biquad[5];
	private readonly double[] _gonkG = new double[5];
	private readonly Biquad _gonkExcite = new(), _grain = new();
	private readonly Biquad _scHp = new(), _scLp = new(), _scR1 = new(), _scR2 = new();
	private readonly Biquad _szFz = new(), _szH1 = new(), _szH2 = new(), _szL1 = new(), _final = new();

	public LandingGenerator(double sampleRate)
	{
		_fs = sampleRate;
		_buf = new float[Capacity(sampleRate)];
		_out = _buf;
		for (int i = 0; i < 8; i++)
			_plate[i] = new Biquad();
		for (int i = 0; i < 5; i++)
			_gonk[i] = new Biquad();
	}

	public double SampleRate => _fs;
	// Muestras del búfer que hay que reservar para un aterrizaje (2 s)
	public static int Capacity(double sampleRate) => (int)Math.Ceiling(sampleRate * MaxSeconds);
	public int Length { get; private set; }
	// Cuentas del último, para las pruebas
	public int CrunchGrains { get; private set; }
	public int ScrapeGrains { get; private set; }
	public int Pops { get; private set; }
	public bool HasScrape { get; private set; }
	public double ScrapeHighPass { get; private set; }
	public double ThudLowPass { get; private set; }
	public double GonkFrequency { get; private set; }   // la primera, sin la variación al azar

	// Duración del búfer (2.2): max(1,2 s, roce + 0,25 + 0,45 s)
	public static double Seconds(double sc) => Math.Max(MinSeconds, (sc > 0 ? sc * DurMul + SzTail : 0) + TailSeconds);

	// Calcula un aterrizaje en buffer (de Capacity muestras o más) con volumen g, brillo k y roce base sc (0: sin roce, granos ni chispas) y su semilla.
	// Devuelve las muestras que tiene
	public int Render(double g, double k, double sc, int seed, float[] buffer)
	{
		_out = buffer;
		_rng.Reseed(seed);
		return RenderWith(g, k, sc);
	}

	// Lo mismo con el nivel y los ajustes de la receta
	public int Render(LandingSoundLevel level, EngineRecipe r, int seed, float[] buffer)
	{
		if (level == LandingSoundLevel.None)
		{
			Length = 0;
			return 0;
		}
		int li = (int)level - 1;
		double sc = level == LandingSoundLevel.Soft ? 0 : Math.Max(0, (double)r.LandingScrape[li]);
		return Render(r.LandingG[li], r.LandingK[li], sc, seed, buffer);
	}

	private int RenderWith(double g, double k, double sc)
	{
		double fs = _fs;
		double d = sc * DurMul;
		int n = Math.Min(_out.Length, (int)Math.Floor(fs * Seconds(sc)));
		Array.Clear(_out, 0, n);
		Length = n;
		HasScrape = sc > 0;
		CrunchGrains = ScrapeGrains = Pops = 0;

		ThudLayer(n, g);
		DoorLayer(n, g, k);
		GonkLayer(n, g, k);
		CrunchLayer(n, g, k);
		if (sc > 0)
		{
			ScrapeLayer(n, g, d);
			ScrapeGrainsLayer(n, g, k, d);
			Sizzle(n, (int)Math.Floor(fs * 0.015), d, g, k);
		}

		// Salida: recorte suave y paso bajo; los últimos 60 ms a 0 en línea recta
		_final.Clear();
		_final.Set(BiquadType.LowPass, 7500, 0.7, 0, fs);
		double kk = Math.Tanh(1.3);
		for (int i = 0; i < n; i++)
			_out[i] = (float)(Out * _final.Process(Math.Tanh(1.3 * _out[i]) / kk));
		int fade = (int)Math.Floor(fs * FadeSeconds);
		for (int i = 0; i < fade && i < n; i++)
			_out[n - 1 - i] *= (float)i / fade;
		return n;
	}

	private double R() => _rng.Next();
	private double Noise() => _rng.Next() * 2 - 1;
	private double Rr(double x, double y) => x + (y - x) * _rng.Next();
	private static int Round(double x) => (int)Math.Floor(x + 0.5);   // Math.round de JS (el ,5 sube)

	private void Set(Biquad b, BiquadType type, double f, double q)
	{
		b.Clear();
		b.Set(type, f, q, 0, _fs);
	}

	// Grano (2, 4 y 6): ruido por un paso banda, envolvente min(1, t/0,5 ms)·exp(−t/(dur·0,5)), dura dur·3, × 2·amp
	private void Grain(int n, int i0, double dur, double f, double q, double amp)
	{
		Set(_grain, BiquadType.BandPass, f, q);
		int length = (int)Math.Floor(_fs * dur * 3);
		for (int j = 0; j < length && i0 + j < n; j++)
		{
			double t = j / _fs;
			double e = Math.Min(1, t / 0.0005) * Math.Exp(-t / (dur * 0.5));
			_out[i0 + j] += (float)(amp * 2 * _grain.Process(Noise()) * e);
		}
	}

	// 1 · Golpe de chasis: ruido muy grave + seno corto
	private void ThudLayer(int total, double g)
	{
		double fs = _fs;
		ThudLowPass = 260 * Pf;
		Set(_thudA, BiquadType.LowPass, 260 * Pf, 0.7);
		Set(_thudB, BiquadType.LowPass, 260 * Pf, 0.7);
		int n = Math.Min(total, (int)Math.Floor(fs * 0.3));
		for (int i = 0; i < n; i++)
		{
			double t = i / fs;
			double e = t < 0.002 ? t / 0.002 : Math.Exp(-(t - 0.002) / 0.025);
			double s = Math.Sin(2 * Math.PI * 68 * Pf * t) * Math.Exp(-t / 0.05) * Math.Min(1, t / 0.002);
			_out[i] += (float)(Thud * g * (_thudB.Process(_thudA.Process(Noise())) * e * 1.6 + 0.35 * s));
		}
	}

	// 2 · Portazo: golpe de aire, cuerpo de puerta, panel amortiguado y el doble chasquido del cierre
	private void DoorLayer(int total, double g, double k)
	{
		double fs = _fs;
		int n = Math.Min(total, (int)Math.Floor(fs * 0.35));
		Set(_doorW1, BiquadType.LowPass, 90 * Pf, 0.7);
		Set(_doorW2, BiquadType.LowPass, 90 * Pf, 0.7);
		Set(_doorB1, BiquadType.BandPass, 180 * Pf, 1.2);
		Set(_doorB2, BiquadType.BandPass, 330 * Pf, 1.5);
		// Panel (plateColor): ocho paso banda a 220·pf × PlateR, τ = 0,025·(1/r)^0,4, Q = π·f·τ, ganancia 1/√(i+1)
		for (int i = 0; i < 8; i++)
		{
			double f = 220 * Pf * PlateR[i], tau = 0.025 * Math.Pow(1 / PlateR[i], 0.4);
			Set(_plate[i], BiquadType.BandPass, f, Math.PI * f * tau);
			_plateG[i] = 1 / Math.Sqrt(i + 1);
		}
		double level = g * (0.75 + 0.25 * k);
		for (int i = 0; i < n; i++)
		{
			double t = i / fs, x = Noise();
			double ew = t < 0.003 ? t / 0.003 : Math.Exp(-(t - 0.003) / 0.06);
			double eb = t < 0.001 ? t / 0.001 : Math.Exp(-(t - 0.001) / 0.045);
			double ex = t < 0.0005 ? t / 0.0005 : Math.Exp(-(t - 0.0005) / 0.004);
			double whump = _doorW2.Process(_doorW1.Process(x)) * ew * 1.5
				+ Math.Sin(2 * Math.PI * 52 * Pf * t) * Math.Exp(-t / 0.07) * Math.Min(1, t / 0.003) * 0.35;
			double body = (_doorB1.Process(x) * 2.4 + _doorB2.Process(x) * 1.7) * eb;
			double px = x * ex, panel = 0;
			for (int p = 0; p < 8; p++)
				panel += _plateG[p] * _plate[p].Process(px);
			panel *= 8.5 * 0.5;
			_out[i] += (float)(level * (whump + body + panel));
		}
		double sp = Math.Sqrt(Pf);
		double f1 = Rr(2000, 2400) * sp;
		Grain(total, (int)Math.Floor(fs * 0.004), 0.003, f1, 6, g * 0.35);
		int at = (int)Math.Floor(fs * Rr(0.016, 0.022));
		double f2 = Rr(3100, 3600) * sp;
		Grain(total, at, 0.0025, f2, 6, g * 0.25);
	}

	// 3 · Gonk de casco: pocas resonancias graves, con un toque blando. Sin el tono pf
	private void GonkLayer(int total, double g, double k)
	{
		double fs = _fs;
		int n = Math.Min(total, (int)Math.Floor(fs * (GonkT[0] * 6 + 0.05)));
		GonkFrequency = GonkF0;
		int m = 0;
		for (int i = 0; i < 4; i++)
		{
			double f = GonkF0 * GonkR[i] * (1 + (R() - 0.5) * 0.01);
			Set(_gonk[m], BiquadType.BandPass, f, Math.PI * f * GonkT[i]);
			_gonkG[m++] = GonkG[i];
			if (i == 0)
			{
				double f2 = f + 0.35;
				Set(_gonk[m], BiquadType.BandPass, f2, Math.PI * f2 * GonkT[i]);
				_gonkG[m++] = GonkG[i] * 0.6;
			}
		}
		Set(_gonkExcite, BiquadType.LowPass, 900, 0.7);
		double level = g * (0.7 + 0.3 * k) * GonkGain;
		for (int i = 0; i < n; i++)
		{
			double t = i / fs;
			double ex = _gonkExcite.Process(Noise()) * (t < 0.001 ? t / 0.001 : Math.Exp(-(t - 0.001) / 0.003));
			double y = 0;
			for (int j = 0; j < 5; j++)
				y += _gonkG[j] * _gonk[j].Process(ex);
			_out[i] += (float)(level * y);
		}
	}

	// 4 · Crujido: granos cortos de metal en los primeros 40 ms
	private void CrunchLayer(int total, double g, double k)
	{
		double sp = Math.Sqrt(Pf);
		int c = Round((5 + 5 * k) * Crunch);
		CrunchGrains = c;
		for (int i = 0; i < c; i++)
		{
			int at = (int)Math.Floor(_fs * Rr(0, 0.04));
			double dur = Rr(0.002, 0.006), f = Rr(1500, 4000) * sp, q = Rr(1.2, 2.2), amp = Crunch * g * Rr(0.25, 0.5);
			Grain(total, at, dur, f, q, amp);
		}
	}

	// 5 · Roce: ruido áspero con agarrones + vibración grave del chasis
	private void ScrapeLayer(int total, double g, double d)
	{
		double fs = _fs;
		ScrapeHighPass = BandLo * Pf;
		Set(_scHp, BiquadType.HighPass, BandLo * Pf, 0.7);
		Set(_scLp, BiquadType.LowPass, Math.Min(6500, BandHi * Pf), 0.7);
		Set(_scR1, BiquadType.LowPass, 320 * Pf, 0.7);
		Set(_scR2, BiquadType.LowPass, 320 * Pf, 0.7);
		double m = 1, mt = 1, sm = 1 - Math.Exp(-1 / (fs * SlipMs / 1000));
		int next = 0;
		int i0 = (int)Math.Floor(fs * 0.008), n = (int)Math.Floor(fs * d);
		for (int j = 0; j < n && i0 + j < total; j++)
		{
			double t = j / fs, u = t / d;
			double e = Math.Min(1, t / 0.015) * (u < 0.3 ? 1 : Math.Exp(-(u - 0.3) * 4)) * (u > 0.97 ? 0 : 1);
			if (j >= next)
			{
				mt = Rr(SlipLo, 1);
				next = j + (int)Math.Floor(fs / Slip * Rr(0.5, 1.5));
			}
			m += (mt - m) * sm;
			double rasp = Scrape * g * 0.55 * _scLp.Process(_scHp.Process(Noise()));
			double rumble = Rumble * g * 0.9 * _scR2.Process(_scR1.Process(Noise()));
			_out[i0 + j] += (float)(e * m * (rasp + rumble));
		}
	}

	// 6 · Granos de rascado, más densos al principio
	private void ScrapeGrainsLayer(int total, double g, double k, double d)
	{
		int count = Round(d * 90 * Grains * (0.6 + 0.6 * k));
		ScrapeGrains = count;
		for (int i = 0; i < count; i++)
		{
			double u = Math.Pow(R(), 1.5), t = 0.008 + u * d * 0.95;
			double dur = Rr(0.003, 0.014), f = Rr(GrainLo, GrainHi) * Pf, q = Rr(GrainQLo, GrainQHi);
			double amp = Grains * g * Rr(0.15, 0.45) * (1 - u * 0.7);
			Grain(total, (int)Math.Floor(_fs * t), dur, f, q, amp);
		}
	}

	// 7 · Chispas de soldadura: micro-chasquidos sobre un siseo que parpadea y chispazos gordos; duran el roce y un poco más
	private void Sizzle(int total, int i0, double d, double g, double k)
	{
		double fs = _fs, dd = d + SzTail;
		int n = Math.Min(_buf.Length, (int)Math.Floor(fs * dd));
		if (n <= 0)
			return;
		Array.Clear(_buf, 0, n);
		double fl = 1, ft = 1, fsm = 1 - Math.Exp(-1 / (fs * 0.006));
		int next = 0;
		Set(_szFz, BiquadType.BandPass, 5000, 0.6);
		double rate = SzDens * (0.5 + 0.5 * k) / fs;
		for (int j = 0; j < n; j++)
		{
			double t = j / fs;
			double e = Math.Min(1, t / 0.02) * (t < d * 0.4 ? 1 : Math.Exp(-(t - d * 0.4) / (dd * 0.28)));
			if (j >= next)
			{
				ft = Rr(0.3, 1);
				next = j + (int)Math.Floor(fs / SzFlick * Rr(0.5, 1.5));
			}
			fl += (ft - fl) * fsm;
			if (R() < rate * e)
			{
				double a = -Math.Log(1 - R() + 1e-9) * 0.18 * SzCrack;
				a *= R() < 0.5 ? -1 : 1;
				_buf[j] += (float)a;
				if (j + 1 < n)
					_buf[j + 1] -= (float)(a * 0.6);
			}
			_buf[j] += (float)(SzFizz * 0.07 * e * fl * _szFz.Process(Noise()));
		}
		int pops = Round(SzPops * (0.5 + 0.5 * k));
		Pops = pops;
		for (int p = 0; p < pops; p++)
		{
			int j = (int)Math.Floor(fs * Rr(0, d * 0.8)), length = (int)Math.Floor(fs * Rr(0.001, 0.003));
			double a = Rr(0.25, 0.5);
			for (int q = 0; q < length && j + q < n; q++)
				_buf[j + q] += (float)(Noise() * a * Math.Exp(-q / (length * 0.3)));
		}
		Set(_szH1, BiquadType.HighPass, SzLo, 0.7);
		Set(_szH2, BiquadType.HighPass, SzLo, 0.7);
		Set(_szL1, BiquadType.LowPass, SzHi, 0.7);
		for (int j = 0; j < n && i0 + j < total; j++)
			_out[i0 + j] += (float)(SzAmp * g * _szL1.Process(_szH2.Process(_szH1.Process(_buf[j]))));
	}
}
