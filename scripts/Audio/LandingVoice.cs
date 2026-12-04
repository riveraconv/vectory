using System;
using System.Runtime.CompilerServices;
using Vectory.Ship;

namespace Vectory.Audio;

// Nivel del sonido de aterrizaje (spec docs/sonido-7-aterrizaje.md, 3.1 y 4): None no suena (por debajo del mínimo)
public enum LandingSoundLevel
{
	None,
	Soft,
	Medium,
	Strong
}

// Cuentas del aterrizaje que no dependen de la voz (spec docs/sonido-7-aterrizaje.md). Lógica pura.
public static class LandingSound
{
	// Nivel por la velocidad de caída: los umbrales de pista-3d (LandingImpact, sin duplicarlos); por debajo de su media,
	// suave; por debajo de minSpeed, nada (el aviso sale también en saltos mínimos)
	public static LandingSoundLevel Level(float fallSpeed, float minSpeed, in LandingSettings thresholds)
	{
		if (!(fallSpeed >= minSpeed))
			return LandingSoundLevel.None;
		return LandingImpact.Level(fallSpeed, thresholds) switch
		{
			LandingLevel.Strong => LandingSoundLevel.Strong,
			LandingLevel.Medium => LandingSoundLevel.Medium,
			_ => LandingSoundLevel.Soft
		};
	}

	// Chasquidos de la chatarra (3.4): Math.round de la maqueta (el ,5 sube; Math.Round de C# redondea al par)
	public static int DebrisCount(double k) => (int)Math.Floor(10 * (0.4 + 0.6 * k) + 0.5);

	// Saturación del WaveShaper de la maqueta (2): recorta la entrada a −1…1, sin dividir por tanh(2,5)
	public static double Saturate(double x) => Math.Tanh(2.5 * Math.Clamp(x, -1, 1));
}

// Aterrizaje (spec docs/sonido-7-aterrizaje.md, 3; landSound de la maqueta designs/sonido-aterrizaje.html): crash de metal
// contra metal que pasa a roce arrastrado, con chisporroteo. Cinco partes: masa (seno grave que cae), crash (ruido por cinco
// bandas metálicas, saturado), chatarra (chasquidos sueltos), roce (ruido que tiembla por cuatro bandas que bajan, solo
// medio y fuerte) y chispas (chasquidos finos y siseo, solo medio y fuerte). Un solo sonido para todas las naves. Una sola
// voz: si aterriza otra vez, empieza de nuevo. Frecuencias que bajan, por bloque; envolventes, por muestra. Donde la
// maqueta para el ruido de una parte antes de que acabe su envolvente, aquí también (chatarra a los 50 ms, chispas a los
// 20 ms). Cut la funde en 10 ms; Stop la calla al momento (recolocación, F10). Sorteos iguales en los dos canales (seed);
// ruidos distintos (noiseSeed), cada parte con el suyo. Sin basura. Lógica pura.
public sealed class LandingVoice
{
	public const int MaxDebris = 16, MaxSparks = 128;
	public const int CurvePoints = 600;   // temblor del roce (3.5)

	private const double CutTime = 0.01;
	// Q de Web Audio en dB pasada a lineal (2): 0,5 dB y 1 dB (la de serie)
	private static readonly double Q05 = Math.Pow(10, 0.5 / 20), Q1 = Math.Pow(10, 1 / 20.0);
	private static readonly double[] CrashFreq = { 620, 980, 1450, 2200, 3100 };
	private static readonly double[] CrashGain = { 0.8, 1, 0.9, 0.75, 0.55 };
	private static readonly double[] DebrisFreq = { 900, 1500, 2300 };
	private static readonly double[] ScrapeFreq = { 1250, 2050, 3000, 4200 };
	private static readonly double[] ScrapeGain = { 0.8, 1, 0.85, 0.55 };
	private const double MassFreq = 58, MassRise = 1.15, MassDrop = 0.04, MassAttack = 0.004;
	private const double CrashAttack = 0.0015, CrashTau = 0.09, CrashLife = CrashTau * 8 + 0.1;
	private const double DebrisStart = 0.015, DebrisWindow = 0.22, DebrisAttack = 0.0008, DebrisNoise = 0.05;
	private const double ScrapeStart = 0.01, ScrapeDrop = 0.82, ScrapeTail = 0.1;
	private const double SparksStart = 0.03, ClickAttack = 0.0005, ClickNoise = 0.02, HissAttack = 0.03, HissPeak = 0.09;
	private const double HissTail = 0.3;

	// Envolvente de golpe (2): de 0 a pico en línea recta en a s, luego hacia 0 con τ (por muestra, multiplicando)
	private struct HitEnv
	{
		public double Start, Attack, Peak, Tau, Decay, End, Value;
		public bool Falling;

		public void Set(double start, double peak, double attack, double tau, double end, double sr)
		{
			Start = start;
			Peak = peak;
			Attack = attack;
			Tau = tau;
			Decay = Math.Exp(-1 / (tau * sr));
			End = end;
			Value = 0;
			Falling = false;
		}

		// Su valor en x s desde su inicio (x crece una muestra en cada llamada)
		public double Next(double x)
		{
			if (x < Attack)
				return Peak * x / Attack;
			if (!Falling)
			{
				Falling = true;
				Value = Peak * Math.Exp(-(x - Attack) / Tau);
				return Value;
			}
			Value *= Decay;
			return Value;
		}
	}

	private readonly double _sr, _dt;
	private readonly SynthRandom _pick;
	private readonly SynthRandom _crashNoise, _debrisNoise, _scrapeNoise, _clickNoise, _hissNoise;

	// Masa
	private HitEnv _mass;
	private double _massPh, _massInc, _massEnd;
	// Crash
	private HitEnv _crashEnv;
	private readonly Biquad[] _crashBP = new Biquad[5];
	private readonly double[] _crashG = new double[5];
	private readonly Biquad _crashLP = new(), _crashHP = new();
	private double _crashDrive, _crashOut;
	// Chatarra
	private readonly HitEnv[] _debris = new HitEnv[MaxDebris];
	private readonly Biquad[] _debrisBP = new Biquad[MaxDebris], _debrisLP = new Biquad[MaxDebris];
	private int _debrisCount;
	// Roce
	private readonly double[] _curve = new double[CurvePoints];
	private readonly Biquad[] _scrapeBP = new Biquad[4];
	private readonly double[] _scrapeF = new double[4];
	private readonly Biquad _scrapeHP = new(), _scrapeLP = new();
	private double _sc, _scrapeOut;
	// Chispas
	private readonly HitEnv[] _clicks = new HitEnv[MaxSparks];
	private readonly int[] _live = new int[Math.Max(MaxDebris, MaxSparks)];
	private readonly int[] _liveDebris = new int[MaxDebris];
	private int _liveCount, _liveDebrisCount;
	private HitEnv _hiss;
	private readonly Biquad _hissBP = new(), _sparkHP = new(), _sparkLP = new();
	private int _sparkCount;
	private double _w;

	private double _t, _life, _vol, _cutT;
	private bool _cutting;

	// seed: los sorteos de cada aterrizaje, iguales en los dos canales; noiseSeed: sus ruidos, distintos en cada canal
	public LandingVoice(double sampleRate, int seed, int noiseSeed)
	{
		_sr = sampleRate;
		_dt = 1 / sampleRate;
		_pick = new SynthRandom(seed * 69621 + 3);
		_crashNoise = new SynthRandom(noiseSeed * 69621 + 11);
		_debrisNoise = new SynthRandom(noiseSeed * 69621 + 12);
		_scrapeNoise = new SynthRandom(noiseSeed * 69621 + 13);
		_clickNoise = new SynthRandom(noiseSeed * 69621 + 14);
		_hissNoise = new SynthRandom(noiseSeed * 69621 + 15);
		for (int i = 0; i < 5; i++)
			_crashBP[i] = new Biquad();
		for (int i = 0; i < 4; i++)
			_scrapeBP[i] = new Biquad();
		for (int i = 0; i < MaxDebris; i++)
		{
			_debrisBP[i] = new Biquad();
			_debrisLP[i] = new Biquad();
		}
	}

	private static bool _warmed;

	// Una vez por proceso, al crear el sintetizador (en la carga): compila ya Start, Block y Sample y el filtro de cabina con una
	// voz y un filtro de usar y tirar. Si no, el JIT lo hacía en el primer aterrizaje: unos 2,5 ms de golpe en plena carrera
	public static void Warm()
	{
		if (_warmed)
			return;
		_warmed = true;
		var voice = new LandingVoice(48000, 1, 1);
		var cabin = new CabinFilter(48000);
		voice.Start(LandingSoundLevel.Strong, new EngineRecipe());
		for (int b = 0; b < 8; b++)
		{
			voice.Block(EngineSynth.BlockSize);
			cabin.Block(EngineSynth.BlockSize, true, 2200, 5);
			for (int i = 0; i < EngineSynth.BlockSize; i++)
				cabin.Process(voice.Sample(), i);
		}
		cabin.Idle();
		voice.Cut();
		voice.Stop();
	}

	public bool Active { get; private set; }
	public bool Cutting => _cutting;
	public LandingSoundLevel Level { get; private set; }
	public double Time => _t;
	public double Lifetime => _life;              // se quita aquí (s desde el aterrizaje)
	public int DebrisCount => _debrisCount;
	public int SparkCount => _sparkCount;
	public double ScrapeDuration => _sc;          // sc (0 en suave: sin roce ni chispas)
	public double ScrapeFrequency(int band) => _scrapeF[band];   // la del último bloque
	public double CurvePoint(int i) => _curve[i];
	// Lo que dio cada parte en la última muestra (ya × el volumen), para las pruebas
	public double LastMass { get; private set; }
	public double LastCrash { get; private set; }
	public double LastDebris { get; private set; }
	public double LastScrape { get; private set; }
	public double LastSparks { get; private set; }

	// Empieza un aterrizaje del nivel con los ajustes de r; gain, lo que multiplica su volumen (el de un rival). Con None, nada.
	// Si ya sonaba uno, empieza de nuevo
	public void Start(LandingSoundLevel level, EngineRecipe r, double gain = 1)
	{
		if (level == LandingSoundLevel.None)
			return;
		int li = (int)level - 1;
		double sr = _sr;
		double g = r.LandingG[li], k = Math.Clamp((double)r.LandingK[li], 0, 1);
		double sc = level == LandingSoundLevel.Soft ? 0 : Math.Max(0, (double)r.LandingScrape[li]);
		Level = level;
		_vol = gain * r.LandingVolume;
		_t = 0;
		_cutting = false;

		// Masa (3.2): 58·1,15 → 58 Hz en 0,04 s
		double mt = 0.035 + 0.02 * k;
		_massEnd = mt * 8 + 0.05;
		_mass.Set(0, 0.5 * g, MassAttack, mt, _massEnd, sr);
		_massPh = 0;
		_massInc = MassFreq * MassRise / sr;
		double life = _massEnd;

		// Crash (3.3)
		_crashEnv.Set(0, 1, CrashAttack, CrashTau, CrashLife, sr);
		for (int i = 0; i < 5; i++)
		{
			_crashBP[i].Clear();
			_crashBP[i].Set(BiquadType.BandPass, CrashFreq[i] * (1 + (_pick.Next() - 0.5) * 0.03), 4, 0, sr);
			_crashG[i] = CrashGain[i] * Math.Pow(k, 0.25 * i);
		}
		_crashDrive = 4.5 * (0.6 + 0.6 * k);
		_crashLP.Clear();
		_crashLP.Set(BiquadType.LowPass, 6000 * (0.55 + 0.45 * k), Q05, 0, sr);
		_crashHP.Clear();
		_crashHP.Set(BiquadType.HighPass, 160, Q1, 0, sr);
		_crashOut = 0.85 * g * 0.6;
		life = Math.Max(life, CrashLife);

		// Chatarra (3.4)
		_debrisCount = Math.Clamp(LandingSound.DebrisCount(k), 0, MaxDebris);
		for (int i = 0; i < _debrisCount; i++)
		{
			double u = Math.Pow(_pick.Next(), 1.6), start = DebrisStart + u * DebrisWindow;
			int band = Math.Min(DebrisFreq.Length - 1, (int)(_pick.Next() * DebrisFreq.Length));
			double f = DebrisFreq[band] * (0.9 + _pick.Next() * 0.2);
			double peak = 0.7 * g * 0.2 * (1 - u) * (0.5 + _pick.Next() * 0.5);
			double tau = 0.006 + _pick.Next() * 0.008;
			double end = start + Math.Max(DebrisNoise, DebrisAttack + 8 * tau);
			_debris[i].Set(start, peak, DebrisAttack, tau, end, sr);
			_debrisBP[i].Clear();
			_debrisBP[i].Set(BiquadType.BandPass, f, 4, 0, sr);
			_debrisLP[i].Clear();
			_debrisLP[i].Set(BiquadType.LowPass, 4500, Q1, 0, sr);
			life = Math.Max(life, end);
		}

		// Roce y chispas (3.5 y 3.6), solo medio y fuerte
		_sc = sc;
		_sparkCount = 0;
		if (sc > 0)
		{
			for (int i = 0; i < CurvePoints; i++)
			{
				double x = (double)i / (CurvePoints - 1) * sc, u = x / sc;
				double e = Math.Min(1, x / 0.012) * (u < 0.25 ? 1 : Math.Exp(-(u - 0.25) * 4.2)) * (u > 0.97 ? 0 : 1);
				_curve[i] = e * (0.45 + 0.55 * _pick.Next());
			}
			for (int b = 0; b < 4; b++)
			{
				_scrapeBP[b].Clear();
				_scrapeF[b] = ScrapeFreq[b];
				_scrapeBP[b].Set(BiquadType.BandPass, ScrapeFreq[b], 6, 0, sr);
			}
			_scrapeHP.Clear();
			_scrapeHP.Set(BiquadType.HighPass, 700, Q1, 0, sr);
			_scrapeLP.Clear();
			_scrapeLP.Set(BiquadType.LowPass, 6500 + 1500 * k, Q05, 0, sr);
			_scrapeOut = 0.7 * g;
			life = Math.Max(life, ScrapeStart + sc + ScrapeTail);

			double w = 0.9 * sc;
			_w = w;
			_sparkCount = Math.Clamp(r.LandingSparks[li], 0, MaxSparks);
			for (int i = 0; i < _sparkCount; i++)
			{
				double u = Math.Pow(_pick.Next(), 1.3), start = u * w;
				double peak = (0.25 + _pick.Next() * 0.35) * (1 - u * 0.8);
				double tau = 0.0012 + _pick.Next() * 0.002;
				_clicks[i].Set(start, peak, ClickAttack, tau, start + ClickNoise, sr);
			}
			_hiss.Set(0, HissPeak, HissAttack, w / 3, w + HissTail, sr);
			_hissBP.Clear();
			_hissBP.Set(BiquadType.BandPass, 5200, 0.8, 0, sr);
			_sparkHP.Clear();
			_sparkHP.Set(BiquadType.HighPass, 2400, Q1, 0, sr);
			_sparkLP.Clear();
			_sparkLP.Set(BiquadType.LowPass, 7000, Q05, 0, sr);
			life = Math.Max(life, SparksStart + w + HissTail);
		}
		else
			Array.Clear(_scrapeF);
		_life = life;
		_liveCount = 0;
		_liveDebrisCount = 0;
		LastMass = LastCrash = LastDebris = LastScrape = LastSparks = 0;
		Active = true;
	}

	// Corta el aterrizaje que suene: se funde en 10 ms y no vuelve
	public void Cut()
	{
		if (!Active || _cutting)
			return;
		_cutting = true;
		_cutT = _t;
	}

	// Recolocación y F10: callado al momento
	public void Stop()
	{
		Active = false;
		_cutting = false;
	}

	// Una vez por bloque de n muestras: tono de la masa y bandas del roce a mitad de bloque, y qué chasquidos suenan en él
	public void Block(int n)
	{
		if (!Active)
			return;
		if (_cutting ? _t >= _cutT + CutTime : _t >= _life)
		{
			Active = false;
			return;
		}
		double sr = _sr, t0 = _t, t1 = t0 + n * _dt, tm = t0 + 0.5 * n * _dt;

		// Masa: planeo exponencial de 58·1,15 a 58 Hz en 0,04 s
		_massInc = MassFreq * MassRise * Math.Pow(1 / MassRise, Math.Min(1, tm / MassDrop)) / sr;

		_liveDebrisCount = 0;
		for (int i = 0; i < _debrisCount; i++)
			if (_debris[i].Start < t1 && _debris[i].End > t0)
				_liveDebris[_liveDebrisCount++] = i;

		_liveCount = 0;
		if (_sc > 0)
		{
			// Roce: cada banda baja en exponencial hasta el 82 % en sc
			double x = tm - ScrapeStart;
			if (x > -n * _dt && x < _sc + ScrapeTail)
			{
				double ratio = Math.Pow(ScrapeDrop, Math.Clamp(x / _sc, 0, 1));
				for (int b = 0; b < 4; b++)
				{
					_scrapeF[b] = ScrapeFreq[b] * ratio;
					_scrapeBP[b].Set(BiquadType.BandPass, _scrapeF[b], 6, 0, sr);
				}
			}
			double s0 = t0 - SparksStart, s1 = t1 - SparksStart;
			for (int i = 0; i < _sparkCount; i++)
				if (_clicks[i].Start < s1 && _clicks[i].End > s0)
					_live[_liveCount++] = i;
		}
	}

	// Temblor del roce en x s desde su inicio: los 600 puntos repartidos en sc, en línea recta entre ellos; luego, el último
	public double ScrapeCurve(double x)
	{
		if (x <= 0)
			return _curve[0];
		double p = x / _sc * (CurvePoints - 1);
		if (p >= CurvePoints - 1)
			return _curve[CurvePoints - 1];
		int i = (int)p;
		return _curve[i] + (_curve[i + 1] - _curve[i]) * (p - i);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample()
	{
		if (!Active)
			return 0;
		double t = _t;
		_t = t + _dt;
		double vol = _vol;
		if (_cutting)
			vol *= Math.Max(0, 1 - (t - _cutT) / CutTime);

		// Masa
		double mass = 0;
		if (t < _massEnd)
		{
			mass = Math.Sin(SynthMath.Tau * _massPh) * _mass.Next(t);
			_massPh += _massInc;
			if (_massPh >= 1)
				_massPh -= 1;
		}

		// Crash
		double crash = 0;
		if (t < CrashLife)
		{
			double x = _crashNoise.NextSigned() * _crashEnv.Next(t);
			double s = 0;
			for (int i = 0; i < 5; i++)
				s += _crashBP[i].Process(x) * _crashG[i];
			s = LandingSound.Saturate(s * _crashDrive);
			crash = _crashHP.Process(_crashLP.Process(s)) * _crashOut;
		}

		// Chatarra: el ruido para a los 50 ms; sus filtros y su envolvente siguen hasta que se apaga
		double debris = 0;
		for (int j = 0; j < _liveDebrisCount; j++)
		{
			int i = _liveDebris[j];
			ref HitEnv e = ref _debris[i];
			double x = t - e.Start;
			if (x < 0 || t >= e.End)
				continue;
			double input = x < DebrisNoise ? _debrisNoise.NextSigned() : 0;
			debris += _debrisLP[i].Process(_debrisBP[i].Process(input)) * e.Next(x);
		}

		double scrape = 0, sparks = 0;
		if (_sc > 0)
		{
			// Roce
			double x = t - ScrapeStart;
			if (x >= 0 && x < _sc + ScrapeTail)
			{
				double input = _scrapeNoise.NextSigned() * ScrapeCurve(x);
				double s = 0;
				for (int b = 0; b < 4; b++)
					s += _scrapeBP[b].Process(input) * ScrapeGain[b];
				s = LandingSound.Saturate(s * 2.2);
				scrape = _scrapeLP.Process(_scrapeHP.Process(s)) * _scrapeOut;
			}

			// Chispas: chasquidos (el ruido para a los 20 ms) y siseo, por el paso alto y el paso bajo
			double y = t - SparksStart;
			if (y >= 0 && y < _hiss.End)
			{
				double s = _hissBP.Process(_hissNoise.NextSigned()) * _hiss.Next(y);
				for (int j = 0; j < _liveCount; j++)
				{
					ref HitEnv e = ref _clicks[_live[j]];
					double xc = y - e.Start;
					if (xc < 0 || xc >= ClickNoise)
						continue;
					s += _clickNoise.NextSigned() * e.Next(xc);
				}
				sparks = _sparkLP.Process(_sparkHP.Process(s)) * 1.1;
			}
		}

		LastMass = mass * vol;
		LastCrash = crash * vol;
		LastDebris = debris * vol;
		LastScrape = scrape * vol;
		LastSparks = sparks * vol;
		return (mass + crash + debris + scrape + sparks) * vol;
	}
}
