using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Cola del boost (spec docs/sonido-6-cola-boost.md, 2 y 3; tailPlay y crackle de la maqueta designs/sonido-cola-boost.html):
// al acabar el impulso, un sonido de la nave que nace algo por encima del motor, cae de tono y se apaga. Tres colas, por la
// nave (ShipCore.Tail): V3 estela de aire (VECTOR: dos bandas de ruido que bajan y un siseo), B1 postquemador (BLADE:
// rasgado saturado, grito de dos sierras y chisporroteo que crece mientras el rugido se apaga) y H3 turbina pesada
// (HAMMER: tres sierras con la quinta, saturadas, y un rechinado de ruido). Entera o corta (la mitad de larga, con menos
// caída y más baja). Las frecuencias caen en exponencial, por bloque (2.1); la envolvente, por muestra (2.2). Una sola voz:
// si salta otra cola, empieza de nuevo. Se quita a los 2,4·D. Cut la funde en 10 ms; Stop la calla al momento (recolocación,
// F10). Los ruidos, distintos en cada canal (noiseSeed); las sierras y el chisporroteo, iguales (seed). Sin basura. Lógica pura.
public sealed class BoostTail
{
	private const double Attack = 0.03, HoldEnd = 0.08;   // s: subida en línea recta y espera antes de caer (2.2)
	private const double Life = 2.4;                      // × D: se quita
	private const double CutTime = 0.01;                  // s: fundido de Cut
	private const double ShelfQ = 1.08;                   // 0,7 dB de Web Audio (paso alto)
	private const double HissHighPass = 3000, CrackHighPass = 1800;
	private const double CrackleSeconds = 3, CrackleChance = 0.004, CrackleLoudShare = 0.2, CrackleSoft = 0.4;

	private static readonly double Down9 = Math.Pow(2, -9 / 1200.0), Up9 = Math.Pow(2, 9 / 1200.0);
	private static readonly double Down12 = Math.Pow(2, -12 / 1200.0), Up12 = Math.Pow(2, 12 / 1200.0);
	private static readonly double InvTanh3 = 1 / Math.Tanh(3), InvTanh25 = 1 / Math.Tanh(2.5);

	private readonly double _sr;
	private readonly SynthRandom _noiseA, _noiseB, _noiseC;
	// Filtros: V3 banda alta, banda baja y siseo; B1 rasgado, grito y chisporroteo; H3 cuerpo y rechinado
	private readonly Biquad _fA = new(), _fB = new(), _fC = new();
	private readonly double[] _ph = new double[3], _inc = new double[3];

	// Chisporroteo (3.4): un búfer fijo de 3 s que casi todo es 0; se guardan solo sus chasquidos (posición y valor)
	private readonly int[] _crackAt;
	private readonly double[] _crackValue;
	private readonly int _crackLength;
	private int _crackPos, _crackNext;

	private BoostTailVoice _voice;
	private double _t, _d, _dep, _f0, _fac, _amp, _a, _tau, _cutT;
	private bool _cutting;

	// seed: el chisporroteo, igual en los dos canales; noiseSeed: los ruidos, distintos en cada canal
	public BoostTail(double sampleRate, int seed, int noiseSeed)
	{
		_sr = sampleRate;
		_noiseA = new SynthRandom(noiseSeed * 48271 + 1);
		_noiseB = new SynthRandom(noiseSeed * 48271 + 2);
		_noiseC = new SynthRandom(noiseSeed * 48271 + 3);
		_crackLength = Math.Max(1, (int)(CrackleSeconds * sampleRate));
		// Dos pasadas con la misma semilla: la primera cuenta los chasquidos, la segunda los guarda
		int crackSeed = seed * 48271 + 7;
		int count = 0;
		var rng = new SynthRandom(crackSeed);
		for (int i = 0; i < _crackLength; i++)
			if (rng.Next() < CrackleChance)
			{
				rng.Next();
				rng.Next();
				count++;
			}
		_crackAt = new int[count];
		_crackValue = new double[count];
		rng = new SynthRandom(crackSeed);
		for (int i = 0, k = 0; i < _crackLength; i++)
			if (rng.Next() < CrackleChance)
			{
				// Como la maqueta: amplitud al azar hasta ±1 en el 20 % y hasta ±0,4 en el resto
				double w = rng.NextSigned();
				_crackAt[k] = i;
				_crackValue[k++] = w * (rng.Next() < CrackleLoudShare ? 1 : CrackleSoft);
			}
	}

	public bool Active { get; private set; }
	public bool Cutting => _cutting;
	public BoostTailVoice Voice => _voice;
	public double Time => _t;
	public double Duration => _d;          // D
	public double Depth => _dep;           // dep
	public double StartFrequency => _f0;   // f0 de la nave · rate · fac
	public double Amplitude => _amp;       // nivel de la cola · TailVolume (× la cola corta)
	public double Lifetime => Life * _d;   // se quita aquí
	// Frecuencias del último bloque: la de los filtros A y B (V3 bandas alta y baja; B1 rasgado y grito; H3 cuerpo y
	// rechinado) y la de la primera sierra sin desafinar (B1 grito; H3 la mitad de f0)
	public double FrequencyA { get; private set; }
	public double FrequencyB { get; private set; }
	public double SawFrequency { get; private set; }
	public int CrackleCount => _crackAt.Length;
	public int CrackleTime(int i) => _crackAt[i];
	public double CrackleValue(int i) => _crackValue[i];

	// Empieza una cola (3.1 y 3.2): la de la nave del núcleo, con rate (el factor de tono del núcleo al disparar) y fac (el
	// Doppler del rival al disparar; tu nave, 1), entera (full) o corta, con los ajustes de r; gain, lo que multiplica su
	// volumen (el de un rival). Si ya sonaba una, empieza de nuevo
	public void Start(ShipCore core, double rate, double fac, bool full, EngineRecipe r, double gain = 1)
	{
		BoostTailVoice voice = core.Tail;
		int k = (int)voice;
		double d = r.TailDur[k] * (full ? 1 : r.TailShortDuration);
		if (d <= 0)
		{
			Active = false;
			return;
		}
		_voice = voice;
		_d = d;
		_dep = full ? 1 : r.TailShortDepth;
		_amp = gain * r.TailLevel[k] * r.TailVolume * (full ? 1 : r.TailShortVolume);
		_f0 = core.F0 * rate * fac;
		_fac = fac;
		_fA.Clear();
		_fB.Clear();
		_fC.Clear();
		// Las sierras empiezan en 0 subiendo, como en Web Audio
		_ph[0] = _ph[1] = _ph[2] = 0.5;
		_crackPos = 0;
		_crackNext = 0;
		switch (voice)
		{
			case BoostTailVoice.AirWake:
				_a = 1;
				_tau = d / 2.6;
				_fC.Set(BiquadType.HighPass, HissHighPass, ShelfQ, 0, _sr);
				break;
			case BoostTailVoice.Afterburner:
				_a = 1.1;
				_tau = d / 3;
				_fC.Set(BiquadType.HighPass, CrackHighPass, ShelfQ, 0, _sr);
				break;
			default:
				_a = 1;
				_tau = d / 2.4;
				break;
		}
		_t = 0;
		_cutting = false;
		Active = true;
	}

	// Corta la cola que suene: se funde en 10 ms y no vuelve
	public void Cut()
	{
		if (!Active || _cutting)
			return;
		_cutting = true;
		_cutT = _t;
	}

	// Recolocación y F10: callada al momento
	public void Stop()
	{
		Active = false;
		_cutting = false;
	}

	// Planeo (2.1): lo que multiplica la frecuencia de salida en tm, con caída ratio en T s
	private double Glide(double ratio, double T, double tm) => Math.Pow(ratio, _dep * Math.Min(1, tm / T));

	// Ganancia propia del chisporroteo de B1 (3.4): de 0,2 a 1,2 en línea recta hasta 0,6·D; desde ahí, hacia 0 con τ D/4
	public double CrackleGain(double t)
	{
		double peak = 0.6 * _d;
		return t < peak ? 0.2 + t / peak : 1.2 * Math.Exp(-(t - peak) / (_d / 4));
	}

	// Una vez por bloque de n muestras: frecuencias de filtros y sierras a mitad de bloque
	public void Block(int n)
	{
		if (!Active)
			return;
		if (_cutting ? _t >= _cutT + CutTime : _t >= Life * _d)
		{
			Active = false;
			return;
		}
		double sr = _sr, tm = _t + 0.5 * n / sr, d = _d, f0 = _f0, fac = _fac;
		switch (_voice)
		{
			case BoostTailVoice.AirWake:
			{
				// Banda alta 5·f0 → 1,3·f0 y banda baja 2,5·f0 → 0,28·f0, en 1,1·D
				double T = 1.1 * d;
				FrequencyA = 5 * f0 * Glide(1.3 / 5, T, tm);
				FrequencyB = 2.5 * f0 * Glide(0.28 / 2.5, T, tm);
				_fA.Set(BiquadType.BandPass, FrequencyA, 12, 0, sr);
				_fB.Set(BiquadType.BandPass, FrequencyB, 12, 0, sr);
				break;
			}
			case BoostTailVoice.Afterburner:
			{
				// Rasgado 1800·fac (r 0,28), grito: sierras a 1300·fac (r 0,25) por una banda de 2400·fac (r 0,3), en D
				FrequencyA = 1800 * fac * Glide(0.28, d, tm);
				FrequencyB = 2400 * fac * Glide(0.3, d, tm);
				SawFrequency = 1300 * fac * Glide(0.25, d, tm);
				_fA.Set(BiquadType.BandPass, FrequencyA, 1.6, 0, sr);
				_fB.Set(BiquadType.BandPass, FrequencyB, 2, 0, sr);
				_inc[0] = SawFrequency * Down9 / sr;
				_inc[1] = SawFrequency * Up9 / sr;
				break;
			}
			default:
			{
				// Sierras a 0,5·f0 (∓12 cents) y 0,749·f0 (r 0,5) por una banda de 3·f0 (r 0,45); rechinado 6·f0 (r 0,4); en 1,2·D
				double T = 1.2 * d, g = Glide(0.5, T, tm);
				SawFrequency = 0.5 * f0 * g;
				FrequencyA = 3 * f0 * Glide(0.45, T, tm);
				FrequencyB = 6 * f0 * Glide(0.4, T, tm);
				_fA.Set(BiquadType.BandPass, FrequencyA, 5, 0, sr);
				_fB.Set(BiquadType.BandPass, FrequencyB, 18, 0, sr);
				_inc[0] = SawFrequency * Down12 / sr;
				_inc[1] = SawFrequency * Up12 / sr;
				_inc[2] = 0.749 * f0 * g / sr;
				break;
			}
		}
	}

	// Diente de sierra de −1 a 1 con polyBLEP
	private double Saw(int k)
	{
		double ph = _ph[k], inc = _inc[k];
		double y = 2 * ph - 1 - SynthMath.Blep(ph, inc);
		ph += inc;
		if (ph >= 1)
			ph -= 1;
		_ph[k] = ph;
		return y;
	}

	// El búfer del chisporroteo, en bucle desde el principio
	private double Crackle()
	{
		double c = 0;
		if (_crackNext < _crackAt.Length && _crackAt[_crackNext] == _crackPos)
			c = _crackValue[_crackNext++];
		if (++_crackPos >= _crackLength)
		{
			_crackPos = 0;
			_crackNext = 0;
		}
		return c;
	}

	// Saturación del WaveShaper de la maqueta: tanh(k·x) / tanh(k), con x limitado a −1…1
	private static double Sat(double x, double k, double invTanhK) => Math.Tanh(k * Math.Clamp(x, -1, 1)) * invTanhK;

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample()
	{
		if (!Active)
			return 0;
		double t = _t;
		_t = t + 1 / _sr;
		// Envolvente (2.2): 0 → a en 30 ms; a hasta 80 ms; luego hacia 0 con τ
		double env = t < Attack ? _a * t / Attack : t < HoldEnd ? _a : _a * Math.Exp(-(t - HoldEnd) / _tau);
		if (_cutting)
			env *= Math.Max(0, 1 - (t - _cutT) / CutTime);
		double x;
		switch (_voice)
		{
			case BoostTailVoice.AirWake:
				x = _fA.Process(0.5 * _noiseA.NextSigned()) * 2.6 + _fB.Process(0.5 * _noiseB.NextSigned()) * 2.0
					+ _fC.Process(0.5 * _noiseC.NextSigned()) * 0.06;
				break;
			case BoostTailVoice.Afterburner:
			{
				double tear = Sat(_fA.Process(0.5 * _noiseA.NextSigned()) * 1.6, 3, InvTanh3) * 0.5;
				double scream = _fB.Process(0.5 * Saw(0) + 0.5 * Saw(1)) * 0.25;
				double crack = _fC.Process(Crackle()) * CrackleGain(t);
				x = tear + scream + crack;
				break;
			}
			default:
			{
				double body = Sat(_fA.Process(0.5 * (Saw(0) + Saw(1) + Saw(2))), 2.5, InvTanh25) * 0.45;
				double grind = _fB.Process(0.5 * _noiseA.NextSigned()) * 2.2;
				x = body + grind;
				break;
			}
		}
		return x * env * _amp;
	}
}
