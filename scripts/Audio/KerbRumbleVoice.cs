using System;
using Vectory.Ship;

namespace Vectory.Audio;

// Ajustes del sonido de los pianos (spec docs/circuito-suelo-pianos-barrera.md, 15.2; subgrupo «Pianos» del Inspector).
// Si queda fuerte o flojo, los volúmenes, no los valores de la voz
public sealed class KerbRumbleSettings
{
	public float VolumeChase = 3.0f;    // persecución (la spec decía 0,45: no se oía; valor del usuario jugando)
	public float VolumeCabin = 4.0f;    // cabina (la spec decía 0,60)
	public float Stereo = 0.55f;        // pan = lado del piano × esto (tu nave)
	public float CabinBodyDb = 4f;      // cuerpo extra en cabina (lowshelf, × cabS)
	public float CabinBodyHz = 90f;
	public float MinKmh = 20f;          // km/h de VECTOR (se escalan con la punta): empieza a sonar
	public float FullKmh = 180f;        // a tope
}

// El «brrrr-rrr» sordo de los pianos (spec docs/circuito-suelo-pianos-barrera.md, 15.2.2; KerbVoice de la maqueta
// designs/circuito-suelo-pianos-barrera.html con KS0): un golpe por placa de 2,5 m (ruido por paso banda), un cuerpo grave
// (seno que cae de tono) y un retumbo (ruido marrón por paso bajo, con la fase de las placas), todo por dos paso bajo en
// serie, × el nivel L (sigue al hit del piano), × la velocidad y × el volumen. Update pone lo de este trozo; Mix lo
// calcula muestra a muestra con el hit y el lado en rampa dentro de la llamada, y los filtros cada 32 muestras. Callada
// (hit y L por debajo de 1e-4) no calcula nada. Sin basura. Lógica pura.
public sealed class KerbRumbleVoice
{
	// 15.2.2 (KS0)
	public const double PlateLength = 2.5;        // m
	public const double Timbre = 560;             // Hz del golpe
	public const double Brightness = 0.65;        // brillo con la velocidad
	public const double Roughness = 0.75;         // aspereza (golpe)
	public const double BodyHz = 140;             // cuerpo
	public const double Bass = 0.70;              // nivel del cuerpo
	public const double Rumble = 1.05;            // retumbo
	public const double HitMs = 5;                // duración del golpe
	public const double Accent = 0.22;            // acento alterno de placas
	public const double Irregularity = 0.50;
	public const double Release = 0.05;           // s: τ de bajada de L
	public const double Attack = 0.005;           // s: τ de subida de L
	public const double DarkOnExit = 0;           // oscuro al salir (0: no se oscurece)
	public const double ClickQ = 1.2, LowQ = 0.7;
	public const int CoefficientEvery = 32;
	public const double ReferenceTopKmh = 396;
	private const double Silent = 1e-4;
	private const double Tau = 2 * Math.PI;

	private readonly double _sr;
	private readonly int _seed;
	private readonly SynthRandom _rng;
	private readonly Biquad _click = new(), _low1 = new(), _low2 = new(), _bed = new();
	private double _ph, _e, _e2, _bph, _br, _pan;
	private int _parity, _count;
	private bool _quiet = true;
	// Lo de este trozo
	private double _v, _hit, _top = ReferenceTopKmh, _fac = 1, _gain, _panTarget;

	public KerbRumbleVoice(double sampleRate, int seed)
	{
		_sr = sampleRate;
		_seed = seed;
		_rng = new SynthRandom(seed);
		Reset();
	}

	public double Level { get; private set; }   // L × velocidad × volumen del último Mix
	public double L { get; private set; }
	public double Hit { get; private set; }
	public bool Active => !_quiet;
	public int Seed => _seed;
	public long Plates { get; private set; }   // golpes desde el último Reset (para las pruebas)

	// ---- Cuentas de la spec ----

	// 15.2.5: id de nave × 16 + puesto (1 tu nave, 2 + índice para un rival)
	public const int VectorId = 0x5645, BladeId = 0x424C, HammerId = 0x484D;

	public static int SeedFor(int shipId, int slot) => shipId * 16 + slot;

	public static int ShipId(string shipDesignId) => shipDesignId switch
	{
		ShipCatalog.Ship02 => BladeId,
		ShipCatalog.Ship03 => HammerId,
		_ => VectorId
	};

	public static int SeedFor(string shipDesignId, int slot) => SeedFor(ShipId(shipDesignId), slot);

	// Golpes por segundo: v / 2,5 · fac (v en km/h)
	public static double PlateRate(double vKmh, double fac) => Math.Max(0, vKmh / 3.6) / PlateLength * fac;

	// smoothstep(20·k, 180·k, km/h), k = top / 396
	public static double SpeedGate(double vKmh, double top, KerbRumbleSettings s)
	{
		double k = top / ReferenceTopKmh;
		double a = s.MinKmh * k;
		return WallAirVoice.Smoothstep(a, Math.Max(a + 1, s.FullKmh * k), vKmh);
	}

	public static double Volume(double cabS, KerbRumbleSettings s) => s.VolumeChase + (s.VolumeCabin - s.VolumeChase) * cabS;

	public static double CabinBody(double cabS, KerbRumbleSettings s) => s.CabinBodyDb * cabS;

	// ---- Voz ----

	// v y top en km/h (top, la punta base de la nave), hit 0–1 (el de la junta, 8.3), fac el Doppler (1 en tu nave), volume
	// el volumen ya hecho (Volume × capa), pan de −1 a 1 (solo tu nave) y s los umbrales de velocidad
	public void Update(double vKmh, double top, double hit, double fac, double volume, double pan, KerbRumbleSettings s)
	{
		_v = vKmh;
		_top = Math.Max(1, top);
		_hit = Math.Clamp(hit, 0, 1);
		_fac = fac;
		_gain = SpeedGate(vKmh, _top, s) * Math.Max(0, volume);
		_panTarget = Math.Clamp(pan, -1, 1);
	}

	// En reposo y sin sonido desde la llamada siguiente (F10, RESTART, salir, lejos)
	public void Reset()
	{
		_rng.Reseed(_seed);
		_ph = _e = _e2 = _bph = _br = _pan = 0;
		_parity = 0;
		Plates = 0;
		_count = 0;
		L = 0;
		Hit = 0;
		Level = 0;
		_hit = 0;
		_click.Clear();
		_low1.Clear();
		_low2.Clear();
		_bed.Clear();
		_quiet = true;
	}

	// Mono (los rivales): escribe output[offset..offset+frames) con la voz, o ceros callada. Devuelve si ha sonado algo
	public bool Mix(float[] output, int offset, int frames) => Render(output, null, offset, frames);

	// Repartida en L y R según el lado (tu nave), con reparto de potencia constante
	public bool MixStereo(float[] left, float[] right, int offset, int frames) => Render(left, right, offset, frames);

	private bool Render(float[] a, float[] b, int offset, int n)
	{
		double h0 = Hit, h1 = _hit;
		Hit = h1;
		double p0 = _pan, p1 = _panTarget;
		_pan = p1;
		if (n <= 0)
			return false;
		if (h1 < Silent && L < Silent)
		{
			L = 0;
			Level = 0;
			_quiet = true;
			Array.Clear(a, offset, n);
			if (b != null)
				Array.Clear(b, offset, n);
			return false;
		}
		if (_quiet)
		{
			// Sale de silencio: fase al azar y filtros a cero
			_quiet = false;
			_ph = _rng.Next();
			_click.Clear();
			_low1.Clear();
			_low2.Clear();
			_bed.Clear();
			_count = 0;
		}

		double sr = _sr, fac = _fac;
		double u = Math.Min(1, Math.Max(0, _v) / _top);
		double g = _gain;
		double fp = PlateRate(_v, fac);
		double fpSafe = Math.Max(fp, 1);
		double dur = Math.Min(HitMs / 1000, 0.5 / fpSafe), dur2 = Math.Min(HitMs * 2.5 / 1000, 0.8 / fpSafe);
		double dk = Math.Exp(-1 / (sr * dur)), dk2 = Math.Exp(-1 / (sr * dur2));
		double aU = 1 - Math.Exp(-1 / (sr * Attack)), aD = 1 - Math.Exp(-1 / (sr * Math.Max(0.02, Release)));
		double level = L;
		for (int i = 0; i < n; i++)
		{
			double t = (i + 1) / (double)n;
			double h = h0 + (h1 - h0) * t;
			level += (h - level) * (h > level ? aU : aD);
			if ((_count++ & (CoefficientEvery - 1)) == 0)
			{
				double lift = 1 - DarkOnExit * (1 - Math.Min(1, h / Math.Max(level, Silent)));
				_click.Set(BiquadType.BandPass, Timbre * fac * (1 + 0.5 * Brightness * u), ClickQ, 0, sr);
				double fc = Math.Max(120, (600 + 2600 * Brightness * u) * fac * lift);
				_low1.Set(BiquadType.LowPass, fc, LowQ, 0, sr);
				_low2.Set(BiquadType.LowPass, fc, LowQ, 0, sr);
				_bed.Set(BiquadType.LowPass, BodyHz * fac, LowQ, 0, sr);
			}
			_ph += fp / sr;
			if (_ph >= 1)
			{
				_ph -= 1;
				_parity ^= 1;
				Plates++;
				double amp = (1 + Accent * (_parity != 0 ? 1 : -1)) * (1 + Irregularity * (_rng.Next() * 2 - 1));
				_e = amp;
				_e2 = amp;
				_bph = 0;
			}
			_e *= dk;
			_e2 *= dk2;
			double w = _rng.Next() * 2 - 1;
			_br = (_br + 0.02 * w) / 1.02;
			double click = _click.Process(w) * _e;
			_bph += BodyHz * fac * (1 + 0.5 * _e2) / sr;
			if (_bph >= 1)
				_bph -= 1;
			double body = Math.Sin(Tau * _bph) * _e2;
			double am = 0.5 + 0.5 * Math.Cos(Tau * _ph);
			double bed = _bed.Process(_br * 3.5) * am * am;
			double y = _low2.Process(_low1.Process(Roughness * click * 2.2 + Bass * body * 0.7 + Rumble * bed * 1.6)) * level * g;
			if (b == null)
				a[offset + i] = (float)y;
			else
			{
				double x = (p0 + (p1 - p0) * t + 1) * (Math.PI * 0.25);
				a[offset + i] = (float)(y * Math.Cos(x));
				b[offset + i] = (float)(y * Math.Sin(x));
			}
		}
		L = level;
		Level = level * g;
		return true;
	}
}
