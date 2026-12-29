using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Capas de tu nave (spec docs/sonido-3-motores-naves.md, 5 y 11), con los índices del Inspector
public static class EngineLayer
{
	public const int Core = 0;      // núcleo
	public const int Rumble = 1;    // rugido grave
	public const int Thrust = 2;    // empuje
	public const int Air = 3;       // aire de velocidad
	public const int Boost = 4;     // rugido sostenido y soplido al encender
	public const int Turbine = 5;   // turbina alta (> 300 km/h)
	public const int Jet = 6;       // propulsor de caza (> 290 km/h)
	public const int AntiGrav = 7;  // núcleo 2 antigravedad (spec docs/sonido-4-nucleo2-firma.md, 2)
	public const int Signature = 8; // firma de la nave (sonido-4, 4)
	public const int Count = 9;
}

// Cuánto suena cada capa que entra con la velocidad (5.5 y 5.6), sin el volumen. v y top en km/h; los umbrales son
// los de VECTOR, escalados por la punta. Lógica pura.
public static class LayerMath
{
	public static double TurbineAmount(double v, double top)
	{
		double k = CoreMath.Scale(top);
		return SynthMath.Smooth((v - 300 * k) / (96 * k));
	}

	// Frecuencia de la turbina, Hz: 2300 a 300 km/h y 3800 a 496
	public static double TurbineFrequency(double v, double top)
	{
		double k = CoreMath.Scale(top);
		return 2300 + 1500 * Math.Clamp((v - 300 * k) / (196 * k), 0, 1);
	}

	public static double JetAmount(double v, double top)
	{
		double k = CoreMath.Scale(top);
		return SynthMath.Smooth((v - 290 * k) / (110 * k));
	}

	// Ganancia del aire de velocidad (5.3), sin el volumen: va² · 0,22, a la mitad en persecución
	public static double AirGain(double v, double top, bool cockpit)
	{
		double va = Math.Min(1.3, v / top);
		return va * va * 0.22 * (cockpit ? 1 : 0.5);
	}
}

// Las seis capas encima del núcleo (5; maqueta designs/sonido-motores-naves.html, initAudio, initTurb, initJet y
// audio): rugido grave, empuje, aire, boost, turbina alta y propulsor de caza. Block fija una vez por bloque los
// suavizados, filtros y ganancias con v, la punta, g, b y la cabina; Sample da la suma de una muestra. Las ganancias
// van en rampa lineal dentro del bloque. Cada ruido tiene su propio generador con semilla. Una capa apagada vale 0 y
// no se calcula. Sin basura. Lógica pura.
public sealed class EngineLayers
{
	private const double Cents9 = 1.0052115;    // 2^(9/1200)
	private const double WhooshTime = 1.2;      // s: se quita
	private const double CrackleRate = 288;     // impulsos por s

	private readonly double _sr;
	private readonly SynthRandom _rumbleN, _thrustN, _airN, _boostN, _whooshN, _turbN, _jetN, _jetBodyN, _crackleN;
	private readonly Biquad _rumLP = new(), _thrBP = new(), _airHP = new(), _bstLP = new(), _whBP = new(),
		_turbBP = new(), _turbHP = new(), _jetBP = new(), _jetSB = new(), _jetCH = new(), _jetLP = new(), _jetHP = new();
	private double _rumBr, _bstBr, _jetBr;
	private readonly double[] _turbPh = new double[5];   // cuatro senos y el vibrato
	private readonly double[] _jetPh = new double[3];
	private double _whooshT = -1;
	private double _turbF = 2400, _jetF = 1250, _jetBPF = 1700, _jetSBF = 2600, _airF = 2600;
	private double _rumF = 160, _thrF = 1600;

	// Ganancias actuales (al final del bloque), para las pruebas
	public double RumbleGain { get; private set; }
	public double ThrustGain { get; private set; }
	public double AirGain { get; private set; }
	public double BoostGain { get; private set; }
	public double TurbineGain { get; private set; }
	public double JetGain { get; private set; }
	// Cuánto suena el rugido: 1 en marcha; menos con la nave parada sin gas (docs/naves-7-idle.md, 6.2)
	public double RumbleScale { get; set; } = 1;
	public bool WhooshActive => _whooshT >= 0;

	// Valores del bloque
	private double _r0, _r1, _t0, _t1, _a0, _a1, _b0, _b1, _u0, _u1, _j0, _j1, _whVol;
	private int _n;

	// seed: el chisporroteo del propulsor, igual en los dos canales (en la maqueta es un búfer mono); noiseSeed: los demás
	// ruidos, distintos en cada canal (sonido-4: estéreo como la maqueta)
	public EngineLayers(double sampleRate, int seed, int noiseSeed)
	{
		_sr = sampleRate;
		_rumbleN = new SynthRandom(noiseSeed * 104729 + 11);
		_thrustN = new SynthRandom(noiseSeed * 104729 + 12);
		_airN = new SynthRandom(noiseSeed * 104729 + 13);
		_boostN = new SynthRandom(noiseSeed * 104729 + 14);
		_whooshN = new SynthRandom(noiseSeed * 104729 + 15);
		_turbN = new SynthRandom(noiseSeed * 104729 + 16);
		_jetN = new SynthRandom(noiseSeed * 104729 + 17);
		_jetBodyN = new SynthRandom(noiseSeed * 104729 + 18);
		_crackleN = new SynthRandom(seed * 104729 + 19);
		_bstLP.Set(BiquadType.LowPass, 650, 1.11, 0, sampleRate);
		_turbHP.Set(BiquadType.HighPass, 1400, 1.08, 0, sampleRate);
		_jetCH.Set(BiquadType.HighPass, 1800, 1.08, 0, sampleRate);
		_jetLP.Set(BiquadType.LowPass, 700, 1.08, 0, sampleRate);
		_jetHP.Set(BiquadType.HighPass, 600, 1.08, 0, sampleRate);
	}

	// El soplido del boost al encenderlo (5.4): empieza de nuevo
	public void TriggerWhoosh()
	{
		_whooshT = 0;
	}

	// Recolocación: sin soplido del boost
	public void Reset()
	{
		_whooshT = -1;
	}

	private static double Follow(double x, double target, double tau, double dt) => SynthMath.Follow(x, target, tau, dt);

	// Una vez por bloque de n muestras. fade: difuminado en punta (CoreMath.TopFade) de rugido, empuje, aire, turbina y
	// propulsor; el boost no. on y vol: encendido y volumen de cada capa (EngineLayer)
	public void Block(int n, double v, double top, double g, double b, bool cab, double fade, bool[] on, float[] vol)
	{
		double sr = _sr, dt = n / sr, k = CoreMath.Scale(top);
		double vr = v / top, u = Math.Min(1, vr);
		_n = n;

		// Rugido grave (5.1)
		double cR = on[EngineLayer.Rumble] ? vol[EngineLayer.Rumble] : 0;
		_r0 = RumbleGain;
		RumbleGain = cR > 0 ? Follow(RumbleGain, cR * (0.25 + 0.75 * g) * 0.9 * fade * RumbleScale, 0.05, dt) : 0;
		_r1 = RumbleGain;
		if (cR > 0)
		{
			_rumF = Follow(_rumF, 110 + 120 * g + 80 * b, 0.05, dt);
			_rumLP.Set(BiquadType.LowPass, _rumF, 1.10, 0, sr);
		}

		// Empuje (5.2)
		double cT = on[EngineLayer.Thrust] ? vol[EngineLayer.Thrust] : 0;
		_t0 = ThrustGain;
		ThrustGain = cT > 0 ? Follow(ThrustGain, cT * g * 0.28 * (0.35 + 0.65 * u) * (cab ? 0.6 : 1) * fade, 0.05, dt) : 0;
		_t1 = ThrustGain;
		if (cT > 0)
		{
			_thrF = Follow(_thrF, 900 + 1400 * vr + 800 * b, 0.05, dt);
			_thrBP.Set(BiquadType.BandPass, _thrF, 0.8, 0, sr);
		}

		// Aire de velocidad (5.3)
		double cA = on[EngineLayer.Air] ? vol[EngineLayer.Air] : 0;
		_a0 = AirGain;
		AirGain = cA > 0 ? Follow(AirGain, cA * LayerMath.AirGain(v, top, cab) * fade, 0.1, dt) : 0;
		_a1 = AirGain;
		if (cA > 0)
		{
			_airF = Follow(_airF, 2000 + 2500 * Math.Min(1.3, vr), 0.1, dt);
			_airHP.Set(BiquadType.HighPass, _airF, 1.08, 0, sr);
		}

		// Boost (5.4): rugido sostenido y soplido al encender
		double cB = on[EngineLayer.Boost] ? vol[EngineLayer.Boost] : 0;
		_b0 = BoostGain;
		BoostGain = cB > 0 ? Follow(BoostGain, cB * b * 0.55, 0.05, dt) : 0;
		_b1 = BoostGain;
		_whVol = cB;
		if (_whooshT >= 0)
		{
			if (_whooshT >= WhooshTime || cB <= 0)
				_whooshT = -1;
			else
				_whBP.Set(BiquadType.BandPass, 250 * Math.Pow(2800.0 / 250, Math.Min(1, _whooshT / 0.66)), 1.2, 0, sr);
		}

		// Turbina alta (5.5)
		double cU = on[EngineLayer.Turbine] ? vol[EngineLayer.Turbine] : 0;
		_u0 = TurbineGain;
		double uT = cU * LayerMath.TurbineAmount(v, top) * 0.05 * (0.55 + 0.45 * g) * fade;
		TurbineGain = cU > 0 ? Follow(TurbineGain, uT, 0.1, dt) : 0;
		if (TurbineGain < 1e-6 && uT <= 0)
			TurbineGain = 0;
		_u1 = TurbineGain;
		if (_u0 > 0 || _u1 > 0)
		{
			_turbF = Follow(_turbF, LayerMath.TurbineFrequency(v, top), 0.12, dt);
			_turbBP.Set(BiquadType.BandPass, _turbF, 9, 0, sr);
		}

		// Propulsor de caza (5.6)
		double cJ = on[EngineLayer.Jet] ? vol[EngineLayer.Jet] : 0;
		_j0 = JetGain;
		double jT = cJ * LayerMath.JetAmount(v, top) * 0.09 * (0.35 + 0.65 * g) * (1 + 0.5 * b) * (cab ? 0.6 : 1) * fade;
		JetGain = cJ > 0 ? Follow(JetGain, jT, 0.12, dt) : 0;
		if (JetGain < 1e-6 && jT <= 0)
			JetGain = 0;
		_j1 = JetGain;
		if (_j0 > 0 || _j1 > 0)
		{
			double vj = Math.Min(1.25, vr);
			_jetBPF = Follow(_jetBPF, 1300 + 700 * vj + 500 * b, 0.15, dt);
			_jetSBF = Follow(_jetSBF, 2200 + 900 * vj + 600 * b, 0.15, dt);
			_jetF = Follow(_jetF, 1050 + 400 * vj + 250 * b, 0.2, dt);
			_jetBP.Set(BiquadType.BandPass, _jetBPF, 1.6, 0, sr);
			_jetSB.Set(BiquadType.BandPass, _jetSBF, 2.2, 0, sr);
		}
	}

	// Una muestra (la i del bloque, 0…n−1)
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample(int i)
	{
		double sr = _sr, f = (i + 1.0) / _n, x = 0;

		if (_r1 > 0 || _r0 > 0)
		{
			_rumBr = (_rumBr + 0.02 * _rumbleN.NextSigned()) / 1.02;
			x += _rumLP.Process(_rumBr * 3.5) * (_r0 + (_r1 - _r0) * f);
		}
		if (_t1 > 0 || _t0 > 0)
			x += _thrBP.Process(0.5 * _thrustN.NextSigned()) * (_t0 + (_t1 - _t0) * f);
		if (_a1 > 0 || _a0 > 0)
			x += _airHP.Process(0.5 * _airN.NextSigned()) * (_a0 + (_a1 - _a0) * f);
		if (_b1 > 0 || _b0 > 0)
		{
			_bstBr = (_bstBr + 0.02 * _boostN.NextSigned()) / 1.02;
			x += _bstLP.Process(_bstBr * 3.5) * (_b0 + (_b1 - _b0) * f);
		}
		if (_whooshT >= 0)
		{
			double t = _whooshT;
			// 0 → 0,55 en rampa lineal hasta 0,275 s; luego exponencial hasta 0,001 a 1,1 s
			double env = t < 0.275 ? 0.55 * t / 0.275 : t < 1.1 ? 0.55 * Math.Pow(0.001 / 0.55, (t - 0.275) / 0.825) : 0.001;
			x += _whBP.Process(0.5 * _whooshN.NextSigned()) * env * _whVol;
			_whooshT = t + 1 / sr;
		}

		if (_u1 > 0 || _u0 > 0)
		{
			double[] p = _turbPh;
			p[4] += 5.3 / sr;
			if (p[4] >= 1)
				p[4] -= 1;
			// ±4 cents: 2^(c/1200) ≈ 1 + c·ln2/1200 (el error, por debajo de una milésima de cent)
			double vib = 1 + 4 * Math.Sin(SynthMath.Tau * p[4]) * (0.6931472 / 1200), fT = _turbF * vib / sr;
			p[0] += fT; p[1] += fT * 1.5; p[2] += fT * 2.01; p[3] += fT * 0.5;
			double tone = 0;
			tone += Math.Sin(SynthMath.Tau * Wrap(ref p[0])) * 0.6;
			tone += Math.Sin(SynthMath.Tau * Wrap(ref p[1])) * 0.22;
			tone += Math.Sin(SynthMath.Tau * Wrap(ref p[2])) * 0.12;
			tone += Math.Sin(SynthMath.Tau * Wrap(ref p[3])) * 0.18;
			tone += _turbBP.Process(0.5 * _turbN.NextSigned()) * 0.9;
			x += _turbHP.Process(tone) * (_u0 + (_u1 - _u0) * f);
		}

		if (_j1 > 0 || _j0 > 0)
		{
			// Rasgado: ruido estrecho saturado (el WaveShaper de la maqueta limita la entrada a ±1)
			double rs = Math.Clamp(_jetBP.Process(0.5 * _jetN.NextSigned()) * 1.6, -1, 1);
			double y = Math.Tanh(3 * rs) * 0.55;
			// Grito: tres sierras con polyBLEP, en banda
			double fJ = _jetF / sr, scream = 0;
			scream += Saw(ref _jetPh[0], fJ / Cents9) * 0.6;
			scream += Saw(ref _jetPh[1], fJ * Cents9) * 0.6;
			scream += Saw(ref _jetPh[2], fJ * 2.003) * 0.4;
			y += _jetSB.Process(scream) * 0.22;
			// Chisporroteo: impulsos sueltos al azar
			double imp = 0;
			if (_crackleN.Next() < CrackleRate / sr)
				imp = _crackleN.NextSigned() * (_crackleN.Next() < 0.15 ? 1 : 0.35);
			y += _jetCH.Process(imp) * 0.9;
			// Cuerpo
			_jetBr = (_jetBr + 0.02 * _jetBodyN.NextSigned()) / 1.02;
			y += _jetLP.Process(_jetBr * 3.5) * 0.25;
			x += _jetHP.Process(y) * (_j0 + (_j1 - _j0) * f);
		}
		return x;
	}

	private static double Wrap(ref double phase)
	{
		if (phase >= 1)
			phase -= 1;
		return phase;
	}

	// Sierra que sube de −1 a 1, con polyBLEP
	private static double Saw(ref double phase, double inc)
	{
		phase += inc;
		if (phase >= 1)
			phase -= 1;
		return 2 * phase - 1 - SynthMath.Blep(phase, inc);
	}
}
