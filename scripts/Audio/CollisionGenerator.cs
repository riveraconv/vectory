using System;

namespace Vectory.Audio;

// Contra qué es el golpe (spec docs/sonido-8-choques.md): la barrera o entre naves
public enum HitSoundKind
{
	Barrier,
	Ships
}

// Nivel del golpe que suena (el roce no es un golpe: sección 4)
public enum HitSoundLevel
{
	Medium,
	Strong
}

// Golpe de choque entero en un búfer (spec docs/sonido-8-choques.md, 3): el genHit de la maqueta designs/sonido-choques.html
// casi línea a línea, con las variantes elegidas (barrera B · pesado; naves A · dos cascos, y en el fuerte, desde la 1.2, F3 · chapa hundida con la vista fuera y F2 · choque de coches en cabina) y la duración × 2 ya
// aplicada en las constantes (2.3; las multiplicaciones se dejan escritas como en la maqueta). Capas en el orden de la
// maqueta, que es el orden en que gastan aleatorios: golpe de chasis, portazo (y su gemelo), gonk (uno por casco),
// crujido, crash, roce corto, granos de rascado y chispas (de soldadura en la barrera; entre naves, un siseo sin chasquidos,
// spec 1.1, 3.5); luego tanh(1,3·x)/tanh(1,3), paso bajo 7500 Hz, × 0,87 y los
// últimos 60 ms a 0. Desde la sonido-7 v3.0 también calcula el aterrizaje
// (RenderLanding): la forma del medio entre naves con G y k de su nivel. Comparte Biquad y SynthRandom. Calcula en un
// búfer que no es suyo (CollisionRenderer, en su hilo); sin basura. Lógica pura.
public sealed class CollisionGenerator
{
	public const double MaxSeconds = 4;      // búfer reservado (el más largo, la barrera, dura 3,69 s)
	public const double DefaultMediumG = 0.5, DefaultMediumK = 0.6, DefaultStrongG = 0.72, DefaultStrongK = 0.8;   // HV
	private const double Out = 0.87, FadeSeconds = 0.06, MinSeconds = 1, TailSeconds = 0.45;
	private const int MaxGonks = 2;

	// Una variante de HIT con len = 2 aplicado (genHit: thud.tau × 1,4, door.ptau × 1,5, gonk.tm × 1,35, crash.tau × 1,6,
	// scr, spk y sz.tail × 2)
	private sealed class Hit
	{
		public double ThudAmp, ThudLp, ThudSine, ThudTau;
		public double DoorAmp, DoorPf, DoorPanel, DoorPtau, DoorTwin;
		public double[] GonkF0, GonkTm, GonkGn, GonkDt;
		public int[] CrunchN;
		public double CrunchWin, CrunchLo, CrunchHi, CrunchAmp;
		public double[] CrashF, CrashG, CrashAmp, CrashTau;
		public double CrashQ, CrashDrive, CrashLp;
		public double[] CrashBend;                     // banda que baja de tono: desde, hasta, s, ganancia (null sin ella)
		public double[] CrashXDt, CrashXM, CrashXT;   // crash de más (crashX): a dt s, × m de amp y × t de τ (null sin ellos)
		public double[] Scr, Spk;
		public double ScHp, ScLp, ScSc, ScRum, ScGr, ScGrLo, ScGrHi;
		public double SzDens = 900, SzCrack = 1.5, SzFizz = 0.45, SzPops = 7, SzTail, SzFlick = 45, SzLo = 2600, SzHi = 7000, SzAmp;
	}

	// HIT.wall[1] · B · Pesado
	private static readonly Hit Wall = new()
	{
		ThudAmp = 2.1, ThudLp = 220, ThudSine = 60, ThudTau = 0.035 * 1.4,
		DoorAmp = 1, DoorPf = 1, DoorPanel = 4.25, DoorPtau = 0.03 * 1.5, DoorTwin = 0,
		GonkF0 = new[] { 62.0 }, GonkTm = new[] { 1 * 1.35 }, GonkGn = new[] { 185.0 }, GonkDt = new[] { 0.0 },
		CrunchN = new[] { 6, 9 }, CrunchWin = 0.035, CrunchLo = 1200, CrunchHi = 3200, CrunchAmp = 0.7,
		CrashF = new[] { 300.0, 500, 820, 1150, 1630, 2300 }, CrashG = new[] { 1, 0.85, 0.7, 0.5, 0.35, 0.25 },
		CrashQ = 3, CrashDrive = 2.6, CrashLp = 4200, CrashAmp = new[] { 0.35, 0.75 }, CrashTau = new[] { 0.05 * 1.6, 0.09 * 1.6 },
		Scr = new[] { 0.25 * 2, 0.45 * 2 },
		ScHp = 380, ScLp = 2600, ScSc = 0.7, ScRum = 2.3, ScGr = 60, ScGrLo = 600, ScGrHi = 2400,
		Spk = new[] { 0.2 * 2, 0.35 * 2 },
		SzTail = 0.2 * 2, SzAmp = 2
	};

	// HIT.ship[0] · A · Dos cascos
	private static readonly Hit Ship = new()
	{
		ThudAmp = 1.3, ThudLp = 300, ThudSine = 80, ThudTau = 0.022 * 1.4,
		DoorAmp = 0.9, DoorPf = 1.2, DoorPanel = 4.25, DoorPtau = 0.025 * 1.5, DoorTwin = 0.009,
		GonkF0 = new[] { 72.0, 84.5 }, GonkTm = new[] { 0.8 * 1.35, 0.8 * 1.35 }, GonkGn = new[] { 150.0, 120 }, GonkDt = new[] { 0.0, 0.005 },
		CrunchN = new[] { 6, 10 }, CrunchWin = 0.03, CrunchLo = 1500, CrunchHi = 4000, CrunchAmp = 0.7,
		CrashF = new[] { 430.0, 710, 1150, 1620, 2290, 3240 }, CrashG = new[] { 1, 0.8, 0.7, 0.55, 0.4, 0.3 },
		CrashQ = 3.5, CrashDrive = 2, CrashLp = 5000, CrashAmp = new[] { 0.15, 0.5 }, CrashTau = new[] { 0.03 * 1.6, 0.05 * 1.6 },
		Scr = new[] { 0.08 * 2, 0.15 * 2 },
		ScHp = 600, ScLp = 3600, ScSc = 0.7, ScRum = 1.2, ScGr = 60, ScGrLo = 840, ScGrHi = 3360,
		Spk = new[] { 0.12 * 2, 0.25 * 2 },
		SzTail = 0.15 * 2, SzAmp = 1.8
	};

	// HIT.ship[9] · el aterrizaje suave (sonido-7 v3.0): A sin roce corto, granos ni siseo (scr, spk y cola a 0)
	private static readonly Hit LandingSoft = new()
	{
		ThudAmp = 1.3, ThudLp = 300, ThudSine = 80, ThudTau = 0.022 * 1.4,
		DoorAmp = 0.9, DoorPf = 1.2, DoorPanel = 4.25, DoorPtau = 0.025 * 1.5, DoorTwin = 0.009,
		GonkF0 = new[] { 72.0, 84.5 }, GonkTm = new[] { 0.8 * 1.35, 0.8 * 1.35 }, GonkGn = new[] { 150.0, 120 }, GonkDt = new[] { 0.0, 0.005 },
		CrunchN = new[] { 6, 10 }, CrunchWin = 0.03, CrunchLo = 1500, CrunchHi = 4000, CrunchAmp = 0.7,
		CrashF = new[] { 430.0, 710, 1150, 1620, 2290, 3240 }, CrashG = new[] { 1, 0.8, 0.7, 0.55, 0.4, 0.3 },
		CrashQ = 3.5, CrashDrive = 2, CrashLp = 5000, CrashAmp = new[] { 0.15, 0.5 }, CrashTau = new[] { 0.03 * 1.6, 0.05 * 1.6 },
		Scr = new[] { 0.0, 0 },
		ScHp = 600, ScLp = 3600, ScSc = 0.7, ScRum = 1.2, ScGr = 60, ScGrLo = 840, ScGrHi = 3360,
		Spk = new[] { 0.0, 0 },
		SzTail = 0, SzAmp = 1.8
	};

	// HIT.ship[8] · F3 · Chapa hundida (fuerte entre naves con la vista en persecución, 1.2): la barrera B con dos cascos, un
	// crash con una banda que baja de 900 a 240 Hz y otro crash a los 30 ms
	private static readonly Hit ShipF3 = new()
	{
		ThudAmp = 2.1, ThudLp = 220, ThudSine = 60, ThudTau = 0.035 * 1.4,
		DoorAmp = 1, DoorPf = 1, DoorPanel = 4.25, DoorPtau = 0.03 * 1.5, DoorTwin = 0.009,
		GonkF0 = new[] { 62.0, 73 }, GonkTm = new[] { 1 * 1.35, 1 * 1.35 }, GonkGn = new[] { 132.0, 106 }, GonkDt = new[] { 0.0, 0.006 },
		CrunchN = new[] { 6, 9 }, CrunchWin = 0.04, CrunchLo = 1000, CrunchHi = 2800, CrunchAmp = 0.7,
		CrashF = new[] { 300.0, 500, 820, 1150, 1630, 2300 }, CrashG = new[] { 1, 0.85, 0.7, 0.5, 0.35, 0.25 },
		CrashQ = 3, CrashDrive = 2.6, CrashLp = 3600, CrashAmp = new[] { 0.35, 0.7 }, CrashTau = new[] { 0.05 * 1.6, 0.09 * 1.6 },
		CrashBend = new[] { 900.0, 240, 0.18, 3 },
		CrashXDt = new[] { 0.03 }, CrashXM = new[] { 0.5 }, CrashXT = new[] { 1.4 },
		Scr = new[] { 0.25 * 2, 0.45 * 2 },
		ScHp = 380, ScLp = 2600, ScSc = 0.7, ScRum = 2.3, ScGr = 60, ScGrLo = 600, ScGrHi = 2400,
		Spk = new[] { 0.12 * 2, 0.25 * 2 },
		SzTail = 0.15 * 2, SzAmp = 1.4
	};

	// HIT.ship[7] · F2 · Choque de coches (fuerte entre naves en cabina, 1.2): como F3 sin la banda que baja, con la chapa que
	// se va aplastando: dos crash más a los 22 y 55 ms
	private static readonly Hit ShipF2 = new()
	{
		ThudAmp = 2.1, ThudLp = 220, ThudSine = 60, ThudTau = 0.035 * 1.4,
		DoorAmp = 1, DoorPf = 1, DoorPanel = 4.25, DoorPtau = 0.03 * 1.5, DoorTwin = 0.009,
		GonkF0 = new[] { 62.0, 73 }, GonkTm = new[] { 1 * 1.35, 1 * 1.35 }, GonkGn = new[] { 132.0, 106 }, GonkDt = new[] { 0.0, 0.006 },
		CrunchN = new[] { 8, 12 }, CrunchWin = 0.06, CrunchLo = 900, CrunchHi = 2600, CrunchAmp = 0.75,
		CrashF = new[] { 260.0, 430, 700, 1000, 1420, 2000 }, CrashG = new[] { 1, 0.9, 0.75, 0.55, 0.4, 0.25 },
		CrashQ = 3, CrashDrive = 2.8, CrashLp = 3200, CrashAmp = new[] { 0.35, 0.7 }, CrashTau = new[] { 0.05 * 1.6, 0.085 * 1.6 },
		CrashXDt = new[] { 0.022, 0.055 }, CrashXM = new[] { 0.7, 0.5 }, CrashXT = new[] { 1.3, 1.6 },
		Scr = new[] { 0.3 * 2, 0.55 * 2 },
		ScHp = 350, ScLp = 2400, ScSc = 0.7, ScRum = 2.4, ScGr = 50, ScGrLo = 500, ScGrHi = 2000,
		Spk = new[] { 0.12 * 2, 0.25 * 2 },
		SzTail = 0.15 * 2, SzAmp = 1.4
	};

	private static readonly double[] PlateR = { 1, 1.47, 1.81, 2.33, 2.65, 3.03, 3.62, 4.17 };
	private static readonly double[] GonkR = { 1, 1.5, 2.3, 3.1 }, GonkT = { 0.45, 0.3, 0.18, 0.1 }, GonkG = { 1, 0.6, 0.4, 0.25 };

	private readonly double _fs;
	private readonly float[] _spark;   // las chispas antes de sus filtros (sizzle: buf)
	private float[] _out;
	private int _n;
	private readonly SynthRandom _rng = new(1);

	private readonly Biquad _thudA = new(), _thudB = new();
	private readonly Biquad _doorW1 = new(), _doorW2 = new(), _doorB1 = new(), _doorB2 = new();
	private readonly Biquad[] _plate = new Biquad[8];
	private readonly double[] _plateG = new double[8];
	private readonly Biquad[] _gonk = new Biquad[5];
	private readonly double[] _gonkG = new double[5];
	private readonly Biquad _gonkExcite = new(), _grain = new();
	private readonly Biquad[] _crash = new Biquad[6];
	private readonly double[] _crashG = new double[6];
	private readonly Biquad _crashLp = new(), _crashHp = new(), _crashBend = new();
	private readonly Biquad _scHp = new(), _scLp = new(), _scR1 = new(), _scR2 = new();
	private readonly Biquad _szFz = new(), _szH1 = new(), _szH2 = new(), _szL1 = new(), _final = new();

	public CollisionGenerator(double sampleRate)
	{
		_fs = sampleRate;
		_spark = new float[(int)Math.Ceiling(sampleRate * MaxSeconds)];
		_out = _spark;
		for (int i = 0; i < 8; i++)
			_plate[i] = new Biquad();
		for (int i = 0; i < 5; i++)
			_gonk[i] = new Biquad();
		for (int i = 0; i < 6; i++)
			_crash[i] = new Biquad();
	}

	public double SampleRate => _fs;

	public static int Capacity(double sampleRate) => (int)Math.Ceiling(sampleRate * MaxSeconds);

	// Duración del golpe (3.1): max(1 s, cola del gonk más larga, spk + sz.tail + 0,45 s); barrera 3,69 s, naves 2,97 s
	// (fuerte entre naves, 1.2: 3,70 s)
	public static double Seconds(HitSoundKind kind, HitSoundLevel level, bool cockpit = false)
	{
		return Duration(Pick(kind, level, cockpit), level == HitSoundLevel.Strong ? 1 : 0);
	}

	private static double Duration(Hit h, int f)
	{
		double gonk = 0;
		for (int i = 0; i < h.GonkTm.Length; i++)
			gonk = Math.Max(gonk, 0.45 * h.GonkTm[i] * 6 + 0.05 + h.GonkDt[i]);
		return Math.Max(MinSeconds, Math.Max(gonk, h.Spk[f] + h.SzTail + TailSeconds));
	}

	// La variante que suena (3.6, 1.2): el fuerte entre naves, F2 en cabina y F3 fuera; lo demás, B en la barrera y A entre naves
	private static Hit Pick(HitSoundKind kind, HitSoundLevel level, bool cockpit) =>
		kind == HitSoundKind.Barrier ? Wall : level == HitSoundLevel.Medium ? Ship : cockpit ? ShipF2 : ShipF3;

	// Lo del último golpe, para las pruebas
	public int Length { get; private set; }
	public int CrunchGrains { get; private set; }
	public int Gonks { get; private set; }
	public double[] GonkFrequencies { get; } = new double[MaxGonks];   // sin la variación al azar
	public int[] GonkOffsets { get; } = new int[MaxGonks];             // muestra en la que empieza cada gonk
	public int DoorTwinOffset { get; private set; }                    // −1 sin gemelo
	public bool HasSizzle { get; private set; }                        // chispas de soldadura (barrera); si no, siseo (naves)
	public bool HasScrape { get; private set; }                        // roce corto, granos y chispas (el aterrizaje suave no)
	public int Crashes { get; private set; }                           // crash principal y los de más
	public bool HasBend { get; private set; }                          // crash con la banda que baja (F3)

	// Solo el siseo del golpe entre naves (3.5), sin el resto ni la salida, para las pruebas: con G del nivel, desde 10 ms
	public int RenderHiss(HitSoundLevel level, int seed, float[] buffer)
	{
		_out = buffer;
		_rng.Reseed(seed);
		int f = level == HitSoundLevel.Strong ? 1 : 0;
		int n = Math.Min(buffer.Length, (int)Math.Floor(_fs * Seconds(HitSoundKind.Ships, level)));
		_n = n;
		Array.Clear(buffer, 0, n);
		Hiss((int)Math.Floor(_fs * 0.01), Ship.Spk[f], f == 1 ? DefaultStrongG : DefaultMediumG, Ship);
		return n;
	}

	// Calcula en buffer (al menos Capacity muestras) el golpe con G y k del nivel (HV, 2.2) y su semilla; devuelve cuántas
	// muestras ocupa. cockpit: tu vista al pedirlo (el fuerte entre naves, F2 en cabina y F3 fuera; 3.6)
	public int Render(HitSoundKind kind, HitSoundLevel level, int seed, float[] buffer, bool cockpit = false) =>
		Render(kind, level, level == HitSoundLevel.Strong ? DefaultStrongG : DefaultMediumG,
			level == HitSoundLevel.Strong ? DefaultStrongK : DefaultMediumK, seed, buffer, cockpit);

	public int Render(HitSoundKind kind, HitSoundLevel level, double g, double k, int seed, float[] buffer, bool cockpit = false) =>
		RenderHit(Pick(kind, level, cockpit), level == HitSoundLevel.Strong ? 1 : 0, kind == HitSoundKind.Barrier, g, k, seed, buffer);

	// Aterrizaje (spec docs/sonido-7-aterrizaje.md v3.0, 2.1): el golpe medio entre naves (A · dos cascos con siseo, la forma del
	// medio en los tres niveles) con G y k del nivel; el suave, sin roce corto, granos ni siseo (HIT.ship[9] de la maqueta:
	// con duración 0 no gastan aleatorios). Dura 2,97 s; None no calcula nada
	public int RenderLanding(LandingSoundLevel level, double g, double k, int seed, float[] buffer) =>
		level == LandingSoundLevel.None ? 0 : RenderHit(level == LandingSoundLevel.Soft ? LandingSoft : Ship, 0, false, g, k, seed, buffer);

	// Lo mismo con G y k del nivel en la receta (LandingG, LandingK)
	public int RenderLanding(LandingSoundLevel level, EngineRecipe r, int seed, float[] buffer)
	{
		if (level == LandingSoundLevel.None)
			return 0;
		int li = (int)level - 1;
		return RenderLanding(level, r.LandingG[li], r.LandingK[li], seed, buffer);
	}

	public static double LandingSeconds(LandingSoundLevel level) => Duration(level == LandingSoundLevel.Soft ? LandingSoft : Ship, 0);

	private int RenderHit(Hit h, int f, bool sizzle, double g, double k, int seed, float[] buffer)
	{
		if (buffer == null)
			return 0;
		_out = buffer;
		_rng.Reseed(seed);
		double fs = _fs;
		int n = Math.Min(buffer.Length, (int)Math.Floor(fs * Duration(h, f)));
		_n = n;
		Array.Clear(buffer, 0, n);
		Length = n;
		double scr = h.Scr[f], spk = h.Spk[f];

		ThudLayer(0, g, h);
		DoorTwinOffset = -1;
		DoorLayer(0, g, k, h);
		if (h.DoorTwin > 0)
		{
			DoorTwinOffset = (int)Math.Floor(fs * h.DoorTwin);
			DoorLayer(DoorTwinOffset, g * 0.7, k, h);
		}
		Gonks = h.GonkF0.Length;
		for (int i = 0; i < h.GonkF0.Length; i++)
		{
			GonkFrequencies[i] = h.GonkF0[i];
			GonkOffsets[i] = (int)Math.Floor(fs * h.GonkDt[i]);
			GonkLayer(GonkOffsets[i], g, k, h.GonkF0[i], h.GonkTm[i], h.GonkGn[i]);
		}
		CrunchLayer(0, g, h, f);
		CrashLayer(0, g, k, h, h.CrashAmp[f], h.CrashTau[f]);
		Crashes = 1;
		HasBend = h.CrashBend != null;
		if (h.CrashXDt != null)
			for (int i = 0; i < h.CrashXDt.Length; i++, Crashes++)
				CrashLayer((int)Math.Floor(fs * h.CrashXDt[i]), g, k, h, h.CrashAmp[f] * h.CrashXM[i], h.CrashTau[f] * h.CrashXT[i]);
		ScrapeLayer((int)Math.Floor(fs * 0.006), g, scr, h);
		ScrapeGrainsLayer(g, k, scr, h);
		// Chispas: entre naves, el siseo (v1.1: las de soldadura sonaban a «caja de caramelos»); en la barrera, las de soldadura
		HasSizzle = sizzle;
		HasScrape = scr > 0;
		if (HasSizzle)
			Sizzle((int)Math.Floor(fs * 0.01), spk, g, k, h);
		else
			Hiss((int)Math.Floor(fs * 0.01), spk, g, h);

		// Salida: recorte suave, paso bajo 7500 Hz y × 0,87; los últimos 60 ms a 0 en línea recta
		_final.Clear();
		_final.Set(BiquadType.LowPass, 7500, 0.7, 0, fs);
		double kk = Math.Tanh(1.3);
		for (int i = 0; i < n; i++)
			buffer[i] = (float)(Out * _final.Process(Math.Tanh(1.3 * buffer[i]) / kk));
		int fade = (int)Math.Floor(fs * FadeSeconds);
		for (int i = 0; i < fade && i < n; i++)
			buffer[n - 1 - i] *= (float)i / fade;
		return n;
	}

	private double R() => _rng.Next();
	private double Noise() => _rng.Next() * 2 - 1;
	private double Rr(double x, double y) => x + (y - x) * _rng.Next();
	private static int Round(double x) => (int)Math.Floor(x + 0.5);   // Math.round de JS (el ,5 sube)
	private static double Env(double t, double a, double tau) => t < a ? t / a : Math.Exp(-(t - a) / tau);

	private void Set(Biquad b, BiquadType type, double f, double q)
	{
		b.Clear();
		b.Set(type, f, q, 0, _fs);
	}

	// Grano: ruido por un paso banda, envolvente min(1, t/0,5 ms)·exp(−t/(dur·0,5)), dura dur·3, × 2·amp
	private void Grain(int i0, double dur, double f, double q, double amp)
	{
		Set(_grain, BiquadType.BandPass, f, q);
		int length = (int)Math.Floor(_fs * dur * 3);
		for (int j = 0; j < length && i0 + j < _n; j++)
		{
			double t = j / _fs;
			double e = Math.Min(1, t / 0.0005) * Math.Exp(-t / (dur * 0.5));
			_out[i0 + j] += (float)(amp * 2 * _grain.Process(Noise()) * e);
		}
	}

	// Golpe de chasis (thud): ruido muy grave por dos paso bajo + seno corto
	private void ThudLayer(int i0, double g, Hit h)
	{
		double fs = _fs, tau = h.ThudTau;
		Set(_thudA, BiquadType.LowPass, h.ThudLp, 0.7);
		Set(_thudB, BiquadType.LowPass, h.ThudLp, 0.7);
		int n = (int)Math.Floor(fs * (tau * 12 + 0.05));
		for (int j = 0; j < n && i0 + j < _n; j++)
		{
			double t = j / fs, e = Env(t, 0.002, tau);
			double s = Math.Sin(2 * Math.PI * h.ThudSine * t) * Math.Exp(-t / (tau * 2)) * Math.Min(1, t / 0.002);
			_out[i0 + j] += (float)(h.ThudAmp * g * (_thudB.Process(_thudA.Process(Noise())) * e * 1.6 + 0.35 * s));
		}
	}

	// Portazo (door): golpe de aire, cuerpo, panel amortiguado (plateColor) y doble chasquido de cierre
	private void DoorLayer(int i0, double g, double k, Hit h)
	{
		double fs = _fs, pf = h.DoorPf;
		int n = (int)Math.Floor(fs * 0.35);
		Set(_doorW1, BiquadType.LowPass, 90 * pf, 0.7);
		Set(_doorW2, BiquadType.LowPass, 90 * pf, 0.7);
		Set(_doorB1, BiquadType.BandPass, 180 * pf, 1.2);
		Set(_doorB2, BiquadType.BandPass, 330 * pf, 1.5);
		for (int i = 0; i < 8; i++)
		{
			double f = 220 * pf * PlateR[i], tau = h.DoorPtau * Math.Pow(1 / PlateR[i], 0.4);
			Set(_plate[i], BiquadType.BandPass, f, Math.PI * f * tau);
			_plateG[i] = 1 / Math.Sqrt(i + 1);
		}
		double level = h.DoorAmp * g * (0.75 + 0.25 * k);
		for (int j = 0; j < n && i0 + j < _n; j++)
		{
			double t = j / fs, x = Noise();
			double whump = _doorW2.Process(_doorW1.Process(x)) * Env(t, 0.003, 0.06) * 1.5
				+ Math.Sin(2 * Math.PI * 52 * pf * t) * Math.Exp(-t / 0.07) * Math.Min(1, t / 0.003) * 0.35;
			double body = (_doorB1.Process(x) * 2.4 + _doorB2.Process(x) * 1.7) * Env(t, 0.001, 0.045);
			double px = x * Env(t, 0.0005, 0.004), panel = 0;
			for (int p = 0; p < 8; p++)
				panel += _plateG[p] * _plate[p].Process(px);
			_out[i0 + j] += (float)(level * (whump + body + panel * h.DoorPanel));
		}
		double sp = Math.Sqrt(pf);
		double f1 = Rr(2000, 2400) * sp;
		Grain(i0 + (int)Math.Floor(fs * 0.004), 0.003, f1, 6, g * 0.35 * h.DoorAmp);
		int at = i0 + (int)Math.Floor(fs * Rr(0.016, 0.022));
		double f2 = Rr(3100, 3600) * sp;
		Grain(at, 0.0025, f2, 6, g * 0.25 * h.DoorAmp);
	}

	// Gonk de casco: cuatro resonancias graves (la primera, doble) con un toque blando
	private void GonkLayer(int i0, double g, double k, double f0, double tm, double gn)
	{
		double fs = _fs;
		int n = (int)Math.Floor(fs * (GonkT[0] * tm * 6 + 0.05));
		int m = 0;
		for (int i = 0; i < 4; i++)
		{
			double f = f0 * GonkR[i] * (1 + (R() - 0.5) * 0.01), t = GonkT[i] * tm;
			Set(_gonk[m], BiquadType.BandPass, f, Math.PI * f * t);
			_gonkG[m++] = GonkG[i];
			if (i == 0)
			{
				double f2 = f + 0.35;
				Set(_gonk[m], BiquadType.BandPass, f2, Math.PI * f2 * t);
				_gonkG[m++] = GonkG[i] * 0.6;
			}
		}
		Set(_gonkExcite, BiquadType.LowPass, 900, 0.7);
		double level = g * (0.7 + 0.3 * k) * gn;
		for (int j = 0; j < n && i0 + j < _n; j++)
		{
			double t = j / fs;
			double ex = _gonkExcite.Process(Noise()) * Env(t, 0.001, 0.003);
			double y = 0;
			for (int q = 0; q < 5; q++)
				y += _gonkG[q] * _gonk[q].Process(ex);
			_out[i0 + j] += (float)(level * y);
		}
	}

	// Crujido: granos cortos de metal al principio
	private void CrunchLayer(int i0, double g, Hit h, int f)
	{
		int c = h.CrunchN[f];
		CrunchGrains = c;
		for (int i = 0; i < c; i++)
		{
			int at = i0 + (int)Math.Floor(_fs * Rr(0, h.CrunchWin));
			double dur = Rr(0.002, 0.006), fr = Rr(h.CrunchLo, h.CrunchHi), q = Rr(1.2, 2.2), amp = h.CrunchAmp * g * Rr(0.25, 0.5);
			Grain(at, dur, fr, q, amp);
		}
	}

	// Crash (3.4): ruido por seis bandas metálicas sin afinar, saturado y recortado por arriba
	private void CrashLayer(int i0, double g, double k, Hit h, double amount, double tau)
	{
		double fs = _fs;
		for (int i = 0; i < 6; i++)
		{
			Set(_crash[i], BiquadType.BandPass, h.CrashF[i] * (1 + (R() - 0.5) * 0.03), h.CrashQ);
			_crashG[i] = h.CrashG[i] * Math.Pow(k, i * 0.25);
		}
		Set(_crashLp, BiquadType.LowPass, h.CrashLp * (0.55 + 0.45 * k), 0.5);
		Set(_crashHp, BiquadType.HighPass, 150, 0.7);
		double drive = h.CrashDrive * (0.6 + 0.6 * k);
		int n = (int)Math.Floor(fs * (tau * 8 + 0.05));
		// Banda que baja de tono (bend, 3.6): su frecuencia cada 32 muestras, sin vaciar el filtro
		double[] bend = h.CrashBend;
		if (bend != null)
			_crashBend.Clear();
		for (int j = 0; j < n && i0 + j < _n; j++)
		{
			double t = j / fs, x = Noise() * Env(t, 0.0015, tau);
			double y = 0;
			for (int b = 0; b < 6; b++)
				y += _crashG[b] * _crash[b].Process(x);
			if (bend != null)
			{
				if (j % 32 == 0)
				{
					double u = Math.Min(1, t / bend[2]);
					_crashBend.Set(BiquadType.BandPass, bend[0] * Math.Pow(bend[1] / bend[0], u), 5, 0, fs);
				}
				y += bend[3] * _crashBend.Process(x);
			}
			_out[i0 + j] += (float)(amount * g * _crashHp.Process(_crashLp.Process(Math.Tanh(drive * y))));
		}
	}

	// Roce corto tras el golpe (scrapeB): ruido áspero con agarrones + vibración grave
	private void ScrapeLayer(int i0, double g, double d, Hit h)
	{
		double fs = _fs;
		Set(_scHp, BiquadType.HighPass, h.ScHp, 0.7);
		Set(_scLp, BiquadType.LowPass, Math.Min(6500, h.ScLp), 0.7);
		Set(_scR1, BiquadType.LowPass, 384, 0.7);
		Set(_scR2, BiquadType.LowPass, 384, 0.7);
		double m = 1, mt = 1, sm = 1 - Math.Exp(-1 / (fs * 0.004));
		int next = 0, n = (int)Math.Floor(fs * d);
		for (int j = 0; j < n && i0 + j < _n; j++)
		{
			double t = j / fs, u = t / d;
			double e = Math.Min(1, t / 0.008) * (u < 0.3 ? 1 : Math.Exp(-(u - 0.3) * 4)) * (u > 0.97 ? 0 : 1);
			if (j >= next)
			{
				mt = Rr(0.35, 1);
				next = j + (int)Math.Floor(fs / 45 * Rr(0.5, 1.5));
			}
			m += (mt - m) * sm;
			double rasp = h.ScSc * g * 0.55 * _scLp.Process(_scHp.Process(Noise()));
			double rumble = h.ScRum * g * 0.9 * _scR2.Process(_scR1.Process(Noise()));
			_out[i0 + j] += (float)(e * m * (rasp + rumble));
		}
	}

	// Granos de rascado (grainsB), más densos al principio
	private void ScrapeGrainsLayer(double g, double k, double d, Hit h)
	{
		int count = Round(d * h.ScGr * 0.8 * (0.6 + 0.6 * k));
		for (int i = 0; i < count; i++)
		{
			double u = Math.Pow(R(), 1.5);
			int at = (int)Math.Floor(_fs * (0.006 + u * d * 0.95));
			double dur = Rr(0.003, 0.014), f = Rr(h.ScGrLo, h.ScGrHi), q = Rr(1.5, 3), amp = 0.8 * g * Rr(0.15, 0.45) * (1 - u * 0.7);
			Grain(at, dur, f, q, amp);
		}
	}

	// Siseo de chispas entre naves (3.5, sparkSpray en modo 'siseo'): ruido agudo que parpadea y se apaga, sin chasquidos ni
	// chispazos; dura d y su cola
	private void Hiss(int i0, double d, double g, Hit h)
	{
		double fs = _fs, dd = d + h.SzTail;
		int n = (int)Math.Floor(fs * dd);
		if (n <= 0)
			return;
		Set(_szH1, BiquadType.HighPass, 3000, 0.7);
		Set(_szH2, BiquadType.HighPass, 3000, 0.7);
		Set(_szL1, BiquadType.LowPass, 9000, 0.7);
		double fl = 1, ft = 1, fsm = 1 - Math.Exp(-1 / (fs * 0.008)), amp = h.SzAmp * g;
		int next = 0;
		for (int j = 0; j < n && i0 + j < _n; j++)
		{
			double t = j / fs;
			double e = Math.Min(1, t / 0.008) * (t < d * 0.3 ? 1 : Math.Exp(-(t - d * 0.3) / (dd * 0.3)));
			if (j >= next)
			{
				ft = Rr(0.45, 1);
				next = j + (int)Math.Floor(fs / 30 * Rr(0.5, 1.5));
			}
			fl += (ft - fl) * fsm;
			double s = 0.15 * e * fl * Noise();
			_out[i0 + j] += (float)(amp * _szL1.Process(_szH2.Process(_szH1.Process(s))));
		}
	}

	// Chispas de soldadura (sizzle): micro-chasquidos, siseo que parpadea y chispazos; duran d y su cola
	private void Sizzle(int i0, double d, double g, double k, Hit h)
	{
		double fs = _fs, dd = d + h.SzTail;
		int n = Math.Min(_spark.Length, (int)Math.Floor(fs * dd));
		if (n <= 0)
			return;
		Array.Clear(_spark, 0, n);
		double fl = 1, ft = 1, fsm = 1 - Math.Exp(-1 / (fs * 0.006));
		int next = 0;
		Set(_szFz, BiquadType.BandPass, 5000, 0.6);
		double rate = h.SzDens * (0.5 + 0.5 * k);
		for (int j = 0; j < n; j++)
		{
			double t = j / fs;
			double e = Math.Min(1, t / 0.01) * (t < d * 0.4 ? 1 : Math.Exp(-(t - d * 0.4) / (dd * 0.28)));
			if (j >= next)
			{
				ft = Rr(0.3, 1);
				next = j + (int)Math.Floor(fs / h.SzFlick * Rr(0.5, 1.5));
			}
			fl += (ft - fl) * fsm;
			if (R() < rate * e / fs)
			{
				double a = -Math.Log(1 - R() + 1e-9) * 0.18 * h.SzCrack;
				a *= R() < 0.5 ? -1 : 1;
				_spark[j] += (float)a;
				if (j + 1 < n)
					_spark[j + 1] -= (float)(a * 0.6);
			}
			_spark[j] += (float)(h.SzFizz * 0.07 * e * fl * _szFz.Process(Noise()));
		}
		int pops = Round(h.SzPops * (0.5 + 0.5 * k));
		for (int p = 0; p < pops; p++)
		{
			int j = (int)Math.Floor(fs * Rr(0, d * 0.8)), length = (int)Math.Floor(fs * Rr(0.001, 0.003));
			double a = Rr(0.25, 0.5);
			for (int q = 0; q < length && j + q < n; q++)
				_spark[j + q] += (float)(Noise() * a * Math.Exp(-q / (length * 0.3)));
		}
		Set(_szH1, BiquadType.HighPass, h.SzLo, 0.7);
		Set(_szH2, BiquadType.HighPass, h.SzLo, 0.7);
		Set(_szL1, BiquadType.LowPass, h.SzHi, 0.7);
		for (int j = 0; j < n && i0 + j < _n; j++)
			_out[i0 + j] += (float)(h.SzAmp * g * _szL1.Process(_szH2.Process(_szH1.Process(_spark[j]))));
	}
}
