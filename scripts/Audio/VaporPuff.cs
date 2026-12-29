using System;
using System.Runtime.CompilerServices;
using Vectory.Ship;

namespace Vectory.Audio;

// Sonido del vapor (spec docs/naves-7-idle.md, 6.1; hit e his de la maqueta designs/naves-idle.html): por soplo, ruido por una
// banda que baja, con su cuerpo grave debajo, y de fondo un siseo muy fino. Suma sobre lo que ya haya en el búfer. Sin
// basura. Lógica pura.
public sealed class VaporPuff
{
	private const double HissLevel = 0.012, HissCut = 1.3, HissQ = 1.08, HissTime = 0.08;   // Q: 0,7 dB de Web Audio
	private const double Strength = 0.85;        // con thrusters y vapor a la vez
	private const double PeakLevel = 0.36, SustainLevel = 0.2;
	private const double BandFrom = 1.5, BandTo = 0.62, SweepTime = 1.3, BandQ = 0.8, CutQ = 1.08;
	private const double SustainAfter = 0.006;   // s tras el ataque
	private const double SustainTime = 0.3;      // × la duración
	private const double BodyAttack = 0.02, BodyHold = 0.6, BodyFall = 0.3, BodyQ = 1.08;
	private const double Silent = 1e-7;
	private const int Voices = 4;

	private readonly double _sr;
	private readonly IdleSound _sound;
	private readonly SynthRandom _rng;
	private readonly OneShot[] _puffs = new OneShot[Voices];
	private readonly double[] _bodyLevel = new double[Voices];
	private readonly Biquad[] _bands = new Biquad[Voices], _cuts = new Biquad[Voices], _bodies = new Biquad[Voices];
	private readonly BrownNoise _brown = new(1.2);
	private readonly Biquad _hiss = new();
	private readonly double[] _white = new double[EngineSynth.BlockSize], _low = new double[EngineSynth.BlockSize];
	private double _hissGain, _sinceLast;

	public VaporPuff(double sampleRate, int seed, IdleSound sound)
	{
		_sr = sampleRate;
		_sound = sound;
		_rng = new SynthRandom(seed);
		for (int i = 0; i < Voices; i++)
		{
			_bands[i] = new Biquad();
			_cuts[i] = new Biquad();
			_bodies[i] = new Biquad();
		}
		Reset();
	}

	public long Puffs { get; private set; }   // los que han empezado, para las pruebas
	public double HissGain => _hissGain;
	public bool Active => _hissGain > 0 || ActivePuffs > 0;

	public int ActivePuffs
	{
		get
		{
			int count = 0;
			for (int i = 0; i < Voices; i++)
				count += _puffs[i].On ? 1 : 0;
			return count;
		}
	}

	public void Reset()
	{
		_hissGain = 0;
		_hiss.Clear();
		_sinceLast = double.PositiveInfinity;
		for (int i = 0; i < Voices; i++)
			_puffs[i].On = false;
	}

	// Demasiado seguidos parecen una metralleta: los que no llegan al intervalo de la nave no suenan
	public void Puff(double strength)
	{
		if (strength < OneShot.MinStrength || _sinceLast < _sound.PuffInterval)
			return;
		_sinceLast = 0;
		int slot = OneShot.Slot(_puffs);
		_puffs[slot] = OneShot.Start(strength * Strength);
		_bodyLevel[slot] = 0;
		_bands[slot].Clear();
		_cuts[slot].Clear();
		_bodies[slot].Clear();
		Puffs++;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public bool Add(float[] output, int offset, int n, double fx, double fac, double volume)
	{
		double dt = n / _sr, target = fx * HissLevel * _sound.JetWeight * volume, g0 = _hissGain;
		_sinceLast += dt;
		bool sounded = false;
		if (target > 0 || g0 > 0)
		{
			sounded = true;
			_hissGain = SynthMath.Follow(g0, target, HissTime, dt);
			if (target <= 0 && _hissGain < Silent)
				_hissGain = 0;
			_hiss.Set(BiquadType.HighPass, _sound.PuffHz * HissCut * fac, HissQ, 0, _sr);
			double step = (_hissGain - g0) / n, g = g0;
			double[] x = _white;
			_rng.Fill(x, n, 0.5);
			_hiss.Process(x, n);
			for (int i = 0; i < n; i++)
			{
				g += step;
				output[offset + i] += (float)(x[i] * g);
			}
			if (_hissGain <= 0)
				_hiss.Clear();
		}
		for (int v = 0; v < Voices; v++)
			if (volume <= 0)
				_puffs[v].On = false;
			else if (_puffs[v].On)
			{
				sounded = true;
				AddPuff(v, output, offset, n, fac, volume);
			}
		return sounded;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AddPuff(int slot, float[] output, int offset, int n, double fac, double volume)
	{
		ref OneShot v = ref _puffs[slot];
		IdleSound s = _sound;
		Biquad band = _bands[slot], cut = _cuts[slot], body = _bodies[slot];
		band.Set(BiquadType.BandPass, OneShot.Sweep(BandFrom * s.PuffHz, BandTo * s.PuffHz, v.Time / (s.PuffTime * SweepTime)) * fac,
			BandQ, 0, _sr);
		cut.Set(BiquadType.LowPass, s.PuffCut * fac, CutQ, 0, _sr);
		body.Set(BiquadType.LowPass, s.PuffBodyHz * fac, BodyQ, 0, _sr);

		double step = 1 / _sr, gain = v.Strength * volume, bodyLevel = _bodyLevel[slot];
		double attack = s.PuffAttack, sustain = attack + SustainAfter;
		double toSustain = 1 - Math.Exp(-step / (s.PuffTime * SustainTime)), toEnd = 1 - Math.Exp(-step / s.PuffRelease);
		double bodyFall = Math.Exp(-step / (s.PuffTime * BodyFall));
		double[] high = _white, low = _low;
		_rng.Fill(high, n, 0.5);
		band.Process(high, n);
		cut.Process(high, n);
		_brown.Fill(_rng, low, n);
		body.Process(low, n);
		double t = v.Time, level = v.Level, end = s.PuffTime, bodyEnd = end * BodyHold;
		double highGain = s.PuffLevel * gain, lowGain = s.PuffBody * gain;
		for (int i = 0; i < n; i++)
		{
			t += step;
			if (t < attack)
				level = PeakLevel * t / attack;
			else if (t > end)
				level -= level * toEnd;
			else if (t > sustain)
				level += (SustainLevel - level) * toSustain;
			if (t < BodyAttack)
				bodyLevel = t / BodyAttack;
			else if (t > bodyEnd)
				bodyLevel *= bodyFall;
			output[offset + i] += (float)(high[i] * level * highGain + low[i] * bodyLevel * lowGain);
		}
		v.Time = t;
		v.Level = level;
		_bodyLevel[slot] = bodyLevel;
		if (v.Time > s.PuffTime && v.Level < OneShot.EndLevel && bodyLevel < OneShot.EndLevel)
			v.On = false;
	}
}
