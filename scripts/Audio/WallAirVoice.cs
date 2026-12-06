using System;

namespace Vectory.Audio;

// Ajustes del soplido de muros (spec docs/sonido-10-muros.md, 9; subgrupo «Muros» del Inspector). Si queda fuerte o flojo,
// los dos volúmenes, no los valores de la voz
public sealed class WallAirSettings
{
	public float VolumeChase = 0.10f;   // persecución
	public float VolumeCabin = 0.20f;   // cabina
	public float Range = 6f;            // m: empieza a sonar
	public float Full = 0.6f;           // m: a tope
	public float MinKmh = 60f;          // km/h de VECTOR (se escalan con la punta)
	public float FullKmh = 330f;
}

// El soplido de muros (spec docs/sonido-10-muros.md, 4; WallAir de designs/sonido-muros.html con AIR = B3 · Silbido de ala):
// ruido blanco por dos paso banda en paralelo (aire y silbido), con la ganancia según la cercanía al muro y la velocidad y,
// para tu nave, el lado. Update pone los objetivos (cada trozo); Mix los sigue por bloque de 128 (τ de la spec, como
// setTargetAtTime) con la ganancia y el reparto en rampa dentro del bloque. Con ganancia 0 no calcula nada (ni gasta
// aleatorios): solo avanzan los suavizados. Sin basura. Lógica pura.
public sealed class WallAirVoice
{
	public const int BlockSize = 128;

	// 4.1: aire y silbido (Hz parado → en punta), Q y ganancia
	public const double AirLow = 450, AirHigh = 1700, AirQ = 1, AirGain = 0.8;
	public const double WhistleLow = 1400, WhistleHigh = 3200, WhistleQ = 14, WhistleGain = 0.35 * 4;
	public const double MaxFrequency = 18000;   // la de la maqueta (Biquad además limita a 0,45·fs)
	public const double BoostPitch = 0.12;      // kf = (1 + 0,12·bo)·fac
	public const double BoostSpeed = 0.15;      // spd = … + 0,15·bo
	public const double BoostKmh = 100;         // exceso de boost completo (km/h de VECTOR)
	public const double VoiceGain = 0.9 * 2.5;  // AIR.gain × 2,5
	public const double FrequencyTau = 0.05, GainTau = 0.04, PanTau = 0.05;   // s
	public const double PanBase = 0.35, PanNear = 0.55;
	private const double SilentGain = 1e-4;

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly Biquad _air = new(), _whistle = new();
	private double _airTarget = AirLow, _whistleTarget = WhistleLow, _gainTarget, _panTarget;
	private bool _running;   // con sonido: los filtros llevan estado

	public WallAirVoice(double sampleRate, int seed)
	{
		_sr = sampleRate;
		_rng = new SynthRandom(seed);
		Reset();
	}

	public double AirFrequency { get; private set; }
	public double WhistleFrequency { get; private set; }
	public double Gain { get; private set; }
	public double Pan { get; private set; }
	public bool Active => _running;

	// ---- Cuentas de la spec (2.2, 4.1 a 4.3) ----

	// t² · (3 − 2t) con t = clamp((x − a) / (b − a)); a puede ser mayor que b (la cercanía va al revés)
	public static double Smoothstep(double a, double b, double x)
	{
		double t = Math.Clamp((x - a) / (b - a), 0, 1);
		return t * t * (3 - 2 * t);
	}

	// Exceso de boost: 0 sin boost, 1 con el boost completo (+100 km/h escalados)
	public static double BoostExcess(double v, double top) =>
		Math.Clamp((v - top) / (BoostKmh * CoreMath.Scale(top)), 0, 1);

	public static double Proximity(double gap, WallAirSettings s) => Smoothstep(s.Range, s.Full, gap);

	public static double SpeedFactor(double v, double top, WallAirSettings s)
	{
		double k = CoreMath.Scale(top);
		return Smoothstep(s.MinKmh * k, s.FullKmh * k, v) + BoostSpeed * BoostExcess(v, top);
	}

	public static double PitchFactor(double v, double top, double fac) => (1 + BoostPitch * BoostExcess(v, top)) * fac;

	public static double AirTarget(double v, double top, double fac) =>
		Math.Min(MaxFrequency, (AirLow + (AirHigh - AirLow) * SpeedRatio(v, top)) * PitchFactor(v, top, fac));

	public static double WhistleTarget(double v, double top, double fac) =>
		(WhistleLow + (WhistleHigh - WhistleLow) * SpeedRatio(v, top)) * PitchFactor(v, top, fac);

	public static double Volume(double cabS, WallAirSettings s) => s.VolumeChase + (s.VolumeCabin - s.VolumeChase) * cabS;

	public static double GainTarget(double v, double top, double gap, double cabS, double volume, WallAirSettings s) =>
		Volume(cabS, s) * VoiceGain * Proximity(gap, s) * SpeedFactor(v, top, s) * volume;

	public static double PanTarget(int side, double proximity) => Math.Clamp(side * (PanBase + PanNear * proximity), -1, 1);

	// Reparto de potencia constante, como el StereoPanner de Web Audio con entrada mono
	public static void PanGains(double pan, out double left, out double right)
	{
		double x = (pan + 1) * 0.5 * Math.PI * 0.5;
		left = Math.Cos(x);
		right = Math.Sin(x);
	}

	private static double SpeedRatio(double v, double top) => top > 0 ? Math.Min(1, Math.Max(0, v) / top) : 0;

	// ---- Voz ----

	// Objetivos de este trozo: v y top en km/h (top, la punta base de la nave), gap en m, side ±1, cabS de 0 (persecución) a
	// 1 (cabina), fac el Doppler (1 en tu nave) y volume un factor más (la capa de los rivales; 1 en tu nave)
	public void Update(double v, double top, double gap, int side, double cabS, double fac, double volume, WallAirSettings s)
	{
		top = Math.Max(1, top);
		_airTarget = AirTarget(v, top, fac);
		_whistleTarget = WhistleTarget(v, top, fac);
		_gainTarget = Math.Max(0, GainTarget(v, top, gap, cabS, volume, s));
		_panTarget = PanTarget(side, Proximity(gap, s));
	}

	// En reposo y sin sonido desde el bloque siguiente (F10, salir)
	public void Reset()
	{
		_airTarget = AirLow;
		_whistleTarget = WhistleLow;
		_gainTarget = 0;
		_panTarget = 0;
		AirFrequency = AirLow;
		WhistleFrequency = WhistleLow;
		Gain = 0;
		Pan = 0;
		_air.Clear();
		_whistle.Clear();
		_running = false;
	}

	// Mono (los rivales): output[offset..offset+frames) con la voz, o ceros si está callada. Devuelve si ha sonado algo
	public bool Mix(float[] output, int offset, int frames) => Render(output, null, offset, frames);

	// Repartida en L y R según Pan (tu nave)
	public bool MixStereo(float[] left, float[] right, int offset, int frames) => Render(left, right, offset, frames);

	private bool Render(float[] a, float[] b, int offset, int frames)
	{
		bool any = false;
		int done = 0;
		while (done < frames)
		{
			int n = Math.Min(BlockSize, frames - done);
			any |= Block(a, b, offset + done, n);
			done += n;
		}
		return any;
	}

	private bool Block(float[] a, float[] b, int offset, int n)
	{
		double dt = n / _sr;
		AirFrequency = SynthMath.Follow(AirFrequency, _airTarget, FrequencyTau, dt);
		WhistleFrequency = SynthMath.Follow(WhistleFrequency, _whistleTarget, FrequencyTau, dt);
		double g0 = Gain, p0 = Pan;
		Gain = SynthMath.Follow(Gain, _gainTarget, GainTau, dt);
		Pan = SynthMath.Follow(Pan, _panTarget, PanTau, dt);
		if (_gainTarget <= 0 && Gain < SilentGain)
		{
			Gain = 0;
			if (g0 <= 0)
			{
				// Callada: no se calcula nada; los filtros, vacíos para cuando vuelva
				if (_running)
				{
					_air.Clear();
					_whistle.Clear();
					_running = false;
				}
				Array.Clear(a, offset, n);
				if (b != null)
					Array.Clear(b, offset, n);
				return false;
			}
		}
		_running = true;

		_air.Set(BiquadType.BandPass, AirFrequency, AirQ, 0, _sr);
		_whistle.Set(BiquadType.BandPass, WhistleFrequency, WhistleQ, 0, _sr);
		double gStep = (Gain - g0) / n;
		if (b == null)
		{
			for (int i = 0; i < n; i++)
			{
				double w = _rng.NextSigned();
				double s = _air.Process(w) * AirGain + _whistle.Process(w) * WhistleGain;
				a[offset + i] = (float)(s * (g0 + gStep * (i + 1)));
			}
			return true;
		}

		PanGains(p0, out double l0, out double r0);
		PanGains(Pan, out double l1, out double r1);
		double lStep = (l1 - l0) / n, rStep = (r1 - r0) / n;
		for (int i = 0; i < n; i++)
		{
			double w = _rng.NextSigned();
			double s = (_air.Process(w) * AirGain + _whistle.Process(w) * WhistleGain) * (g0 + gStep * (i + 1));
			a[offset + i] = (float)(s * (l0 + lStep * (i + 1)));
			b[offset + i] = (float)(s * (r0 + rStep * (i + 1)));
		}
		return true;
	}
}
