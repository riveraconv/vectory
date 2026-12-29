using System;
using System.Runtime.CompilerServices;
using Vectory.Ship;

namespace Vectory.Audio;

// Zumbido de flotar (spec docs/naves-7-idle.md, 6.1; hum de la maqueta designs/naves-idle.html): dos osciladores desafinados
// con los armónicos de la nave, por un paso bajo. Sigue el esfuerzo de las bocas: con más carga, más agudo, más abierto y
// más fuerte. Suma sobre lo que ya haya en el búfer. Sin basura. Lógica pura.
public sealed class HoverHum
{
	private const int TableSize = 2048;
	private const double DetuneDown = -5, DetuneUp = 6;   // cents
	private const double CutoffQ = 1.096;                 // 0,8 dB de Web Audio
	private const double GainTime = 0.05, ToneTime = 0.06;
	private const double Silent = 1e-6;

	private readonly double _sr, _hz, _level;
	private readonly double[] _wave = new double[TableSize + 1];
	private readonly double _down = Math.Pow(2, DetuneDown / 1200), _up = Math.Pow(2, DetuneUp / 1200);
	private readonly Biquad _low = new();
	private readonly double[] _block = new double[EngineSynth.BlockSize];
	private double _ph1, _ph2, _gain, _pitch, _cutoff;

	public HoverHum(double sampleRate, double hz, IdleSound sound)
	{
		_sr = sampleRate;
		_hz = hz;
		_level = sound.HumLevel;
		// Normalizada a pico 1, como un PeriodicWave
		double peak = 0;
		for (int i = 0; i < TableSize; i++)
		{
			double x = 0;
			for (int h = 0; h < sound.HumHarmonics.Length; h++)
				x += sound.HumHarmonics[h] * Math.Sin(2 * Math.PI * (h + 1) * i / TableSize);
			_wave[i] = x;
			peak = Math.Max(peak, Math.Abs(x));
		}
		for (int i = 0; i < TableSize; i++)
			_wave[i] /= peak > 0 ? peak : 1;
		_wave[TableSize] = _wave[0];
		Reset();
	}

	public double Gain => _gain;
	public double Hz => _hz * _pitch;
	public double Cutoff => _cutoff;
	public bool Active => _gain > 0;

	public static double TargetGain(double k, double load) => k * (0.025 + 0.07 * load);
	public static double TargetPitch(double load) => 0.93 + 0.14 * load;
	public static double TargetCutoff(double load) => 260 + 620 * load;

	public void Reset()
	{
		_gain = 0;
		_pitch = TargetPitch(LiftNozzle.RestLoad);
		_cutoff = TargetCutoff(LiftNozzle.RestLoad);
		_low.Clear();
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public bool Add(float[] output, int offset, int n, double k, double load, double fac, double volume)
	{
		double dt = n / _sr, target = TargetGain(k, load) * _level * volume, g0 = _gain;
		if (target <= 0 && g0 <= 0)
			return false;
		_gain = SynthMath.Follow(g0, target, GainTime, dt);
		if (target <= 0 && _gain < Silent)
			_gain = 0;
		_pitch = SynthMath.Follow(_pitch, TargetPitch(load), ToneTime, dt);
		_cutoff = SynthMath.Follow(_cutoff, TargetCutoff(load), ToneTime, dt);
		_low.Set(BiquadType.LowPass, _cutoff * fac, CutoffQ, 0, _sr);
		double inc = _hz * _pitch * fac / _sr, inc1 = inc * _down, inc2 = inc * _up, step = (_gain - g0) / n, g = g0;
		double p1 = _ph1, p2 = _ph2;
		double[] wave = _wave, block = _block;
		for (int i = 0; i < n; i++)
		{
			p1 += inc1;
			if (p1 >= 1)
				p1 -= 1;
			p2 += inc2;
			if (p2 >= 1)
				p2 -= 1;
			double a = p1 * TableSize, b = p2 * TableSize;
			int ia = (int)a, ib = (int)b;
			double x = wave[ia] + (wave[ia + 1] - wave[ia]) * (a - ia) + wave[ib] + (wave[ib + 1] - wave[ib]) * (b - ib);
			block[i] = x;
		}
		_low.Process(block, n);
		for (int i = 0; i < n; i++)
		{
			g += step;
			output[offset + i] += (float)(block[i] * g);
		}
		_ph1 = p1;
		_ph2 = p2;
		if (_gain <= 0)
			_low.Clear();
		return true;
	}
}
