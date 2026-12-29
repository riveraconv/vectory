using System;
using System.Runtime.CompilerServices;
using Vectory.Ship;

namespace Vectory.Audio;

// Sonido de los thrusters de sustentación (spec docs/naves-7-idle.md, 6.1; jet y hit de la maqueta designs/naves-idle.html):
// un chorro continuo que sigue la carga de las bocas y ondula despacio, y un tirón con cada soplo. Suma sobre lo que ya haya
// en el búfer. Sin basura. Lógica pura.
public sealed class LiftJet
{
	private const double BandQ = 0.55, HighHz = 1500, HighQ = 0.7, HighLevel = 0.35;
	private const double BodyHz = 260, BodyQ = 1.08, BodyLevel = 1.5;   // 0,7 dB de Web Audio
	private const double WaveLevel = 0.9;
	private const int WaveEvery = 8;   // muestras: ondula tan despacio que no hace falta más
	private const double GainTime = 0.04, ToneTime = 0.05;
	private const double Silent = 1e-6;
	// El tirón: ganancia por fuerza de soplo (unos 0,29 en los de las correcciones y los empujones)
	private const double TugLevel = 0.336, TugQ = 0.6, TugHold = 0.7;
	private const int Tugs = 5;   // VECTOR sopla unas 4 o 5 veces por segundo

	private readonly double _sr;
	private readonly IdleSound _sound;
	private readonly SynthRandom _rng;
	private readonly Biquad _band = new(), _high = new(), _body = new();
	private readonly BrownNoise _bodyNoise, _waveNoise;
	private readonly OneShot[] _tugs = new OneShot[Tugs];
	private readonly Biquad[] _tugBands = new Biquad[Tugs];
	private readonly double[] _white = new double[EngineSynth.BlockSize], _tone = new double[EngineSynth.BlockSize],
		_low = new double[EngineSynth.BlockSize], _wave = new double[EngineSynth.BlockSize / WaveEvery];
	private double _gain, _hz, _ripple;

	public LiftJet(double sampleRate, int seed, IdleSound sound)
	{
		_sr = sampleRate;
		_sound = sound;
		_rng = new SynthRandom(seed);
		_bodyNoise = new BrownNoise(1.4);
		_waveNoise = new BrownNoise(0.12 * WaveEvery);
		for (int i = 0; i < Tugs; i++)
			_tugBands[i] = new Biquad();
		Reset();
	}

	public double Gain => _gain;
	public double BandHz => _hz;
	public bool Active => _gain > 0 || ActiveTugs > 0;

	public int ActiveTugs
	{
		get
		{
			int count = 0;
			for (int i = 0; i < Tugs; i++)
				count += _tugs[i].On ? 1 : 0;
			return count;
		}
	}

	public static double TargetGain(double fx, double load, double weight) => fx * (0.05 + 0.2 * load) * weight;
	public static double TargetHz(double load, double weight) => (300 + 260 * load) / Math.Pow(weight, 1.4);

	public void Reset()
	{
		_gain = 0;
		_hz = TargetHz(LiftNozzle.RestLoad, _sound.JetWeight);
		for (int i = 0; i < Tugs; i++)
			_tugs[i].On = false;
		_band.Clear();
		_high.Clear();
		_body.Clear();
	}

	public void Tug(double strength)
	{
		if (strength < OneShot.MinStrength)
			return;
		int slot = OneShot.Slot(_tugs);
		_tugs[slot] = OneShot.Start(strength * TugLevel);
		_tugBands[slot].Clear();
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public bool Add(float[] output, int offset, int n, double fx, double load, double fac, double volume)
	{
		double dt = n / _sr, target = TargetGain(fx, load, _sound.JetWeight) * volume, g0 = _gain;
		bool sounded = false;
		if (target > 0 || g0 > 0)
		{
			sounded = true;
			_gain = SynthMath.Follow(g0, target, GainTime, dt);
			if (target <= 0 && _gain < Silent)
				_gain = 0;
			_hz = SynthMath.Follow(_hz, TargetHz(load, _sound.JetWeight), ToneTime, dt);
			_band.Set(BiquadType.BandPass, _hz * fac, BandQ, 0, _sr);
			_high.Set(BiquadType.BandPass, HighHz * fac, HighQ, 0, _sr);
			_body.Set(BiquadType.LowPass, BodyHz * fac, BodyQ, 0, _sr);
			double step = (_gain - g0) / n, g = g0;
			double[] band = _white, high = _tone, low = _low, wave = _wave;
			_rng.Fill(band, n, 0.5);
			for (int i = 0; i < n; i++)
				high[i] = band[i];
			_bodyNoise.From(band, low, n);
			_band.Process(band, n);
			_high.Process(high, n);
			_body.Process(low, n);
			_waveNoise.Fill(_rng, wave, (n + WaveEvery - 1) / WaveEvery);
			double ripple = _ripple, rippleStep = 0;
			for (int i = 0; i < n; i++)
			{
				if (i % WaveEvery == 0)
					rippleStep = (wave[i / WaveEvery] - ripple) / WaveEvery;
				ripple += rippleStep;
				g += step;
				output[offset + i] += (float)((band[i] + high[i] * HighLevel + low[i] * BodyLevel) * (1 + WaveLevel * ripple) * g);
			}
			_ripple = ripple;
			if (_gain <= 0)
			{
				_band.Clear();
				_high.Clear();
				_body.Clear();
			}
		}
		for (int t = 0; t < Tugs; t++)
			if (volume <= 0)
				_tugs[t].On = false;
			else if (_tugs[t].On)
			{
				sounded = true;
				AddTug(ref _tugs[t], _tugBands[t], output, offset, n, fac, volume);
			}
		return sounded;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AddTug(ref OneShot v, Biquad band, float[] output, int offset, int n, double fac, double volume)
	{
		double attack = _sound.TugAttack, hold = _sound.PuffTime * TugHold, fall = Math.Exp(-1 / (_sound.TugRelease * _sr)), step = 1 / _sr;
		band.Set(BiquadType.BandPass, OneShot.Sweep(_sound.TugFrom, _sound.TugTo, v.Time / _sound.PuffTime) * fac, TugQ, 0, _sr);
		double[] x = _white;
		_rng.Fill(x, n, 0.5);
		band.Process(x, n);
		double time = v.Time, level = v.Level, gain = v.Strength * volume;
		for (int i = 0; i < n; i++)
		{
			time += step;
			if (time < attack)
				level = time / attack;
			else if (time < hold)
				level = 1;
			else
				level *= fall;
			output[offset + i] += (float)(x[i] * level * gain);
		}
		v.Time = time;
		v.Level = level;
		if (v.Time > hold && v.Level < OneShot.EndLevel)
			v.On = false;
	}
}

// Una voz de un solo golpe del idle: lo que lleva sonando y su nivel. Lógica pura.
public struct OneShot
{
	public const double MinStrength = 0.02;   // por debajo ni empieza
	public const double EndLevel = 1e-3;   // −60 dB: ya no se oye

	public bool On;
	public double Time;       // s
	public double Level;
	public double Strength;

	public static OneShot Start(double strength) => new() { On = true, Strength = strength };

	// Una libre; si no hay, la que más lleva sonando
	public static int Slot(OneShot[] voices)
	{
		int oldest = 0;
		for (int i = 0; i < voices.Length; i++)
		{
			if (!voices[i].On)
				return i;
			if (voices[i].Time > voices[oldest].Time)
				oldest = i;
		}
		return oldest;
	}

	// Barrido exponencial de una frecuencia a otra; t de 0 a 1
	public static double Sweep(double from, double to, double t) => from * Math.Pow(to / from, Math.Min(1, t));
}

// Ruido marrón de la maqueta oído a otra velocidad (playbackRate): su filtro, con el corte × rate y el mismo nivel. Lógica pura.
public sealed class BrownNoise
{
	private const double Pole = 1 / 1.02, Input = 0.02 / 1.02, Level = 3.5;

	private readonly double _pole, _input;
	private double _x;

	public BrownNoise(double rate)
	{
		_pole = Math.Pow(Pole, rate);
		_input = Input * Level * Math.Sqrt((1 - _pole * _pole) / (1 - Pole * Pole));
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void Fill(SynthRandom rng, double[] output, int n)
	{
		rng.Fill(output, n, 0.5);
		From(output, output, n);
	}

	// Del ruido blanco de otro, en −0,5…0,5 (así no hay que sortear otro)
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void From(double[] white, double[] output, int n)
	{
		double x = _x, pole = _pole, input = 2 * _input;
		for (int i = 0; i < n; i++)
			output[i] = x = x * pole + input * white[i];
		_x = x;
	}
}
