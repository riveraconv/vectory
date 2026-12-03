using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Firma de cada nave (spec docs/sonido-4-nucleo2-firma.md, 4; initSig, sigVoice, tsik y el bloque de la firma de la maqueta
// designs/sonido-nucleo2-firma.html): una capa sutil que sigue la nota del núcleo (fs = f0 · rate) y dice qué nave es por
// su textura y su movimiento. VECTOR V2 brillo de flujo (ruido en banda estrecha y un seno con vibrato), BLADE B2 campo
// (modulación en anillo con temblor) con su «tsik» al soltar y al empezar a frenar, y HAMMER H1 subgrave (armónicos
// saturados con irregularidad lenta) con su quejido metálico al frenar. Tsik y quejido no siguen el volumen de la firma
// (en la maqueta van directos a la salida). Frecuencias y volúmenes por bloque; voces por muestra. Sin basura. Lógica pura.
public sealed class ShipSignature
{
	private const double FilterQ = 1.08;   // 0,7 dB de Web Audio
	private const double FlowQ = 22, FlowNoise = 2.4, FlowTone = 0.07;
	private const double FieldGain = 0.2, FieldTremolo = 12;
	private const double SubSat = 2.5, SubLowPass = 600, SubGain = 0.32, SubWander = 0.35;
	private const double GroanQ = 4, GroanSat = 2, GroanLowPass = 1400, GroanLevel = 0.16;
	private const double GroanVibrato = 3.2, GroanCents = 14;
	private const double TsikLength = 0.3;

	public static readonly double SubNorm = ComputeNorm(false);     // ondas de Web Audio: pico normalizado a 1
	public static readonly double GroanNorm = ComputeNorm(true);

	private readonly double _sr;
	private readonly int _seed, _noiseSeed;
	private ShipCore _ship;
	private SynthRandom _noise, _tsikNoise, _wanderRng;

	// V2
	private readonly Biquad _flowBP = new();
	private double _flowF, _flowToneF, _flowPh, _vibPh;
	// B2
	private double _carF, _modF, _carPh, _modPh, _tremPh;
	// H1
	private readonly Biquad _subLP = new();
	private double _subF, _subPh, _wander, _wanderTarget, _wanderNext, _time;
	// Quejido de HAMMER
	private readonly Biquad _groanBP = new(), _groanLP = new();
	private double _groanF, _groanPh, _groanVibPh, _groanInc;
	private double _gr0, _grStep;
	// Tsik de BLADE
	private readonly Biquad _tsikHP = new();
	private bool _tsikOn;
	private double _tsikT, _tsikA, _tsikPh;

	private double _g0, _step, _motion;
	private bool _settled, _on;
	private double _flowInc, _vibCents, _carInc, _modInc, _tremInc, _subInc;

	public ShipSignature(ShipCore core, double sampleRate, int seed, int noiseSeed)
	{
		_sr = sampleRate;
		_seed = seed;
		_noiseSeed = noiseSeed;
		_subLP.Set(BiquadType.LowPass, SubLowPass, FilterQ, 0, sampleRate);
		_groanLP.Set(BiquadType.LowPass, GroanLowPass, FilterQ, 0, sampleRate);
		_tsikHP.Set(BiquadType.HighPass, 4500, FilterQ, 0, sampleRate);
		SetCore(core);
	}

	public ShipCore Core => _ship;
	public SignatureVoice Voice => _ship.Signature;
	public double Gain { get; private set; }        // volumen de la firma, τ 0,08
	public double GroanGain { get; private set; }   // volumen del quejido, τ 0,08
	public bool TsikActive => _tsikOn;
	public double Wander => _wander;                // irregularidad de HAMMER (−1…1)
	public double Note { get; private set; }        // fs = f0 · rate, Hz
	public double GroanFrequency => _groanF;        // Hz, τ 0,2
	public double TsikAmplitude => _tsikA;          // a del último tsik

	// Otra nave (F10): voz nueva desde cero (una vez, no por bloque)
	public void SetCore(ShipCore core)
	{
		_ship = core;
		_noise = new SynthRandom(_noiseSeed * 7919 + 11);
		_tsikNoise = new SynthRandom(_noiseSeed * 7919 + 12);
		_wanderRng = new SynthRandom(_seed * 7919 + 13);   // igual en los dos canales (en la maqueta es una sola fuente)
		_flowBP.Clear();
		_subLP.Clear();
		_groanBP.Clear();
		_groanLP.Clear();
		_tsikHP.Clear();
		_flowPh = _vibPh = _carPh = _modPh = _tremPh = _subPh = _groanPh = _groanVibPh = 0;
		_wander = _wanderTarget = _wanderNext = _time = 0;
		_g0 = Gain = _gr0 = GroanGain = 0;
		_tsikOn = false;
		_settled = false;
	}

	// Recolocación (sonido-4, 6): se corta el tsik
	public void Reset()
	{
		_tsikOn = false;
	}

	// Tsik (4.5): solo BLADE; u de 0 a 1 al saltar; events = volumen de la capa · SigEvents
	public void TriggerTsik(double u, double events)
	{
		if (_ship.Signature != SignatureVoice.Field || events <= 0)
			return;
		_tsikOn = true;
		_tsikT = 0;
		_tsikPh = 0;
		_tsikA = events * (0.5 + 0.5 * Math.Clamp(u, 0, 1));
		_tsikHP.Clear();
	}

	// Una vez por bloque de n muestras. rate: el objetivo de tono del núcleo; brS: fuerza de frenada; volume: el de la capa
	// (0 = apagada: ni suena ni se calcula). Tu nave: el quejido sigue al volumen de la firma
	public void Block(int n, double v, double top, double g, double rate, double brS, double volume, EngineRecipe r) =>
		Block(n, v, top, g, rate, brS, volume, volume, 1, r);

	// Con el volumen del quejido aparte (events, sin SigEvents; 0 = apagado) y un factor de su tono (los rivales:
	// sonido-5, 5.2, su capa y su Doppler)
	public void Block(int n, double v, double top, double g, double rate, double brS, double volume, double events,
		double groanPitch, EngineRecipe r)
	{
		double dt = n / _sr, u = Math.Min(1, v / top), fs = _ship.F0 * rate;
		Note = fs;
		_motion = r.SigMotion;
		_time += dt;

		// Volumen (4.4): sube con la velocidad hasta 150 km/h y con el gas; el nivel de cada nave
		double level = _ship.Signature switch
		{
			SignatureVoice.FlowShine => 1.12,
			SignatureVoice.Field => 0.6,
			_ => 0.3
		};
		double target = volume * 0.9 * (0.45 + 0.55 * Math.Min(1, v / (150 * CoreMath.Scale(top))))
			* (1 - r.SigGas + r.SigGas * g) * level;
		_g0 = Gain;
		Gain = volume > 0 ? SynthMath.Follow(Gain, target, 0.08, dt) : 0;
		if (volume <= 0)
			_g0 = 0;
		_step = (Gain - _g0) / n;

		// Frecuencias, τ 0,1 (0,08 y 0,2 en BLADE); la primera vez, ya en su sitio
		switch (_ship.Signature)
		{
			case SignatureVoice.FlowShine:
				_flowF = Follow(_flowF, fs * 4 * (1 + 0.15 * u), 0.1, dt);
				_flowToneF = Follow(_flowToneF, fs * 2 * (1 + 0.1 * u), 0.1, dt);
				_flowBP.Set(BiquadType.BandPass, _flowF, FlowQ, 0, _sr);
				_vibCents = 5 * _motion * Math.Sin(SynthMath.Tau * _vibPh);
				_vibPh += 3 * dt;
				_vibPh -= Math.Floor(_vibPh);
				_flowInc = _flowToneF * Math.Pow(2, _vibCents / 1200) / _sr;
				break;
			case SignatureVoice.Field:
				_carF = Follow(_carF, fs * 2.5, 0.08, dt);
				_modF = Follow(_modF, 70 + 50 * u, 0.2, dt);
				_carInc = _carF / _sr;
				_modInc = _modF / _sr;
				_tremInc = FieldTremolo / _sr;
				break;
			default:
				_subF = Follow(_subF, fs / 2, 0.1, dt);
				_subInc = _subF / _sr;
				// Irregularidad: cada 0,4–1,2 s un objetivo nuevo al azar, seguido con τ 0,35
				if (_time > _wanderNext)
				{
					_wanderNext = _time + 0.4 + 0.8 * _wanderRng.Next();
					_wanderTarget = _wanderRng.NextSigned();
				}
				_wander = SynthMath.Follow(_wander, _wanderTarget, 0.35, dt);
				break;
		}

		// Quejido de HAMMER al frenar (4.6): no sigue el tono del núcleo
		_gr0 = GroanGain;
		double groanTarget = _ship.Signature == SignatureVoice.SubBass
			? events * r.SigEvents * GroanLevel * brS * Math.Min(1, 2.5 * u) : 0;
		GroanGain = events > 0 ? SynthMath.Follow(GroanGain, groanTarget, 0.08, dt) : 0;
		if (events <= 0)
			_gr0 = 0;
		_grStep = (GroanGain - _gr0) / n;
		if (_ship.Signature == SignatureVoice.SubBass)
		{
			_groanF = Follow(_groanF, _ship.F0 * 1.5 * (0.75 + 0.35 * u) * groanPitch, 0.2, dt);
			if (_gr0 > 1e-6 || GroanGain > 1e-6)
			{
				_groanBP.Set(BiquadType.BandPass, _groanF, GroanQ, 0, _sr);
				double cents = GroanCents * Math.Sin(SynthMath.Tau * _groanVibPh);
				_groanInc = _groanF * Math.Pow(2, cents / 1200) / _sr;
			}
			_groanVibPh += GroanVibrato * dt;
			_groanVibPh -= Math.Floor(_groanVibPh);
		}

		_settled = true;
		_on = _g0 > 1e-6 || Gain > 1e-6;
	}

	private double Follow(double x, double target, double tau, double dt) =>
		_settled ? SynthMath.Follow(x, target, tau, dt) : target;

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample(int i)
	{
		double x = 0;
		if (_on)
		{
			double y;
			switch (_ship.Signature)
			{
				case SignatureVoice.FlowShine:
					y = _flowBP.Process(0.5 * _noise.NextSigned()) * FlowNoise
						+ Math.Sin(SynthMath.Tau * _flowPh) * FlowTone;
					_flowPh += _flowInc;
					if (_flowPh >= 1)
						_flowPh -= 1;
					break;
				case SignatureVoice.Field:
				{
					double m = Math.Min(1, _motion);
					double trem = 1 - 0.3 * m + 0.3 * m * Math.Sin(SynthMath.Tau * _tremPh);
					y = Math.Sin(SynthMath.Tau * _carPh) * Math.Sin(SynthMath.Tau * _modPh) * trem * FieldGain;
					_carPh += _carInc;
					if (_carPh >= 1)
						_carPh -= 1;
					_modPh += _modInc;
					if (_modPh >= 1)
						_modPh -= 1;
					_tremPh += _tremInc;
					if (_tremPh >= 1)
						_tremPh -= 1;
					break;
				}
				default:
				{
					double w = Math.Clamp(SubWave(_subPh) * SubNorm, -1, 1);
					y = _subLP.Process(Math.Tanh(SubSat * w) / Math.Tanh(SubSat)) * SubGain * (1 + SubWander * _motion * _wander);
					_subPh += _subInc;
					if (_subPh >= 1)
						_subPh -= 1;
					break;
				}
			}
			x = y * (_g0 + _step * (i + 1));
		}

		if (_gr0 > 1e-6 || GroanGain > 1e-6)
		{
			double w = _groanBP.Process(GroanWave(_groanPh) * GroanNorm);
			w = Math.Tanh(GroanSat * Math.Clamp(w, -1, 1)) / Math.Tanh(GroanSat);
			x += _groanLP.Process(w) * (_gr0 + _grStep * (i + 1));
			_groanPh += _groanInc;
			if (_groanPh >= 1)
				_groanPh -= 1;
		}

		if (_tsikOn)
			x += Tsik();
		return x;
	}

	// Tsik (4.5): chasquido de ruido por un paso alto de 4500 Hz y pitido de 3400 a 1500 Hz; se quita a los 0,3 s
	private double Tsik()
	{
		double t = _tsikT, a = _tsikA;
		double gc = t < 0.003 ? 0.22 * a * t / 0.003 : t < 0.005 ? 0.22 * a : 0.22 * a * Math.Exp(-(t - 0.005) / 0.018);
		double gp = t < 0.004 ? 0.09 * a * t / 0.004 : t < 0.02 ? 0.09 * a : 0.09 * a * Math.Exp(-(t - 0.02) / 0.025);
		double f = t < 0.07 ? 3400 * Math.Pow(1500.0 / 3400, t / 0.07) : 1500;
		double x = _tsikHP.Process(0.5 * _tsikNoise.NextSigned()) * gc + Math.Sin(SynthMath.Tau * _tsikPh) * gp;
		_tsikPh += f / _sr;
		if (_tsikPh >= 1)
			_tsikPh -= 1;
		_tsikT = t + 1 / _sr;
		if (_tsikT >= TsikLength)
			_tsikOn = false;
		return x;
	}

	// H1: sen φ + 0,5·sen 2φ + 0,2·sen 3φ
	private static double SubWave(double phase)
	{
		double s = Math.Sin(SynthMath.Tau * phase), c = Math.Cos(SynthMath.Tau * phase);
		return s + 0.5 * (2 * s * c) + 0.2 * (3 * s - 4 * s * s * s);
	}

	// Quejido: sen φ + 0,4·sen 2φ + 0,25·sen 3φ + 0,1·sen 4φ
	private static double GroanWave(double phase)
	{
		double s = Math.Sin(SynthMath.Tau * phase), c = Math.Cos(SynthMath.Tau * phase), s2 = 2 * s * c;
		return s + 0.4 * s2 + 0.25 * (3 * s - 4 * s * s * s) + 0.1 * (2 * s2 * (1 - 2 * s * s));
	}

	private static double ComputeNorm(bool groan)
	{
		double peak = 0;
		for (int i = 0; i < 8192; i++)
			peak = Math.Max(peak, Math.Abs(groan ? GroanWave(i / 8192.0) : SubWave(i / 8192.0)));
		return 1 / peak;
	}
}
