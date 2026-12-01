using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Sintetizador reducido de un rival (spec docs/sonido-1b-motores-sinteticos.md, 9, con el 5-B fijo de
// docs/sonido-1c-motor-5b.md): los dos motores con los volúmenes de la mezcla × 0,87 y el thruster con ganancia fija
// 0,15·te. Sin silbido, sin boost, sin antigravedad. El desafinado y el Doppler multiplican el tono de los dos motores.
// Al final, el filtro de distancia; encima, el soplido al pasar; y la cabina de tu cámara (paso bajo de 18 000 a
// 1300 Hz y volumen × 0,7). A más de 400 m entrega silencio sin calcular. Bloques de 128 muestras, como EngineSynth.
// El lado y la atenuación por distancia los pone el AudioStreamPlayer3D. Sin Godot y sin basura. Lógica pura.
public sealed class RivalEngineSynth
{
	public const double EngineFactor = 0.87;
	public const double ThrusterGain = 0.15;
	public const float SilenceDistance = 400f;
	private const double CabinCutoff = 1300;
	private const double CabinVolume = 0.7;

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly SynthEngine _plane;
	private readonly SynthEngine _ship;
	private readonly Biquad _thLP = new(), _thBP = new(), _distLP = new(), _cabLP = new(), _whooshBP = new();
	private double _br, _br2, _fl;

	// Entradas, cada frame
	public float SpeedRatio;      // s, sin limitar por arriba
	public bool Accelerate;
	public bool BoostActive;
	public bool Cockpit;          // tu cámara
	public float Distance;        // m a la cámara
	public float DopplerTarget = 1f;
	public float RelativeSpeed;   // |vS − vL|, m/s

	// Fijo por rival: desafinado de 0,95 a 1,07
	public double Detune { get; }

	public readonly bool[] Layers = { true, true, true, true, true, true };
	public readonly float[] Volumes = (float[])SynthMix.Default.Volumes.Clone();
	public float Master = SynthMix.Default.Master;

	// Suavizados, para las pruebas
	public double Time { get; private set; }
	public double S { get; private set; }
	public double Throttle { get; private set; }
	public double Boost { get; private set; }
	public double ThrusterEnvelope { get; private set; }
	public double Cabin { get; private set; }
	public double Doppler { get; private set; } = 1;
	public double Cutoff { get; private set; } = RivalSoundMath.DistanceCutoff(0f);
	public double WhooshFrequency { get; private set; } = 900;
	public double Whoosh { get; private set; }
	public bool Silent { get; private set; }

	public RivalEngineSynth(double sampleRate, int seed, double detune, double phase)
	{
		_sr = sampleRate;
		_rng = new SynthRandom(seed);
		Detune = detune;
		Time = phase;
		_thBP.Set(BiquadType.BandPass, 85, 1.4, 0, sampleRate);
		_plane = new SynthEngine(sampleRate, SynthCatalog.Afterburner);
		_ship = new SynthEngine(sampleRate, SynthCatalog.Antigrav);
	}

	// Desafinado al azar entre 0,95 y 1,07
	public static double RandomDetune(Random rng) => 0.95 + 0.12 * rng.NextDouble();

	public void ApplyMix(SynthMix mix)
	{
		for (int i = 0; i < SynthLayer.Count; i++)
		{
			Layers[i] = mix.Layers[i];
			Volumes[i] = mix.Volumes[i];
		}
		Master = mix.Master;
	}

	// Recolocación: gas, boost y thruster a 0 al momento
	public void ResetDrive()
	{
		Throttle = 0;
		Boost = 0;
		ThrusterEnvelope = 0;
	}

	public void Mix(float[] output, int frames)
	{
		int offset = 0;
		while (offset < frames)
		{
			int n = Math.Min(EngineSynth.BlockSize, frames - offset);
			ProcessBlock(output, offset, n);
			offset += n;
		}
	}

	// Compilado optimizado desde la primera llamada: sin tiered compilation no se recompila a media carrera (daba un pico)
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void ProcessBlock(float[] buf, int offset, int n)
	{
		Silent = Distance > SilenceDistance;
		if (Silent)
		{
			Array.Clear(buf, offset, n);
			return;
		}

		double sr = _sr, dt = n / sr;
		bool[] L = Layers;
		float[] vo = Volumes;

		Time += dt;
		S = SynthMath.Follow(S, SpeedRatio, 0.03, dt);
		double gas = Accelerate || BoostActive ? 1 : 0;
		Throttle = SynthMath.Follow(Throttle, gas, 1.0 / 6, dt);
		Boost = SynthMath.Follow(Boost, BoostActive ? 1 : 0, 0.2, dt);
		ThrusterEnvelope = SynthMath.Follow(ThrusterEnvelope, gas, gas > ThrusterEnvelope ? 1.0 / 7 : 1.0 / 2.6, dt);
		Cabin = SynthMath.Follow(Cabin, Cockpit ? 1 : 0, 0.08, dt);
		Doppler += (DopplerTarget - Doppler) * Math.Min(1, 12 * dt);
		Cutoff = SynthMath.Follow(Cutoff, RivalSoundMath.DistanceCutoff(Distance), 0.05, dt);
		WhooshFrequency = SynthMath.Follow(WhooshFrequency, 900 * Doppler, 0.05, dt);
		Whoosh = SynthMath.Follow(Whoosh, RivalSoundMath.WhooshGain(RelativeSpeed, Distance), 0.03, dt);

		double s = S, u = Math.Min(1, Math.Max(0, s)), bon = Boost, t = Time;
		double cv = SynthMath.PitchCurve(s);
		double pitch = Detune * Doppler;
		_plane.Block(s, u, cv, Throttle, bon, t, pitch);
		_ship.Block(s, u, cv, Throttle, bon, t + 17, pitch);
		double gA = L[SynthLayer.Plane] ? _plane.Gain * vo[SynthLayer.Plane] * EngineFactor : 0;
		double gB = L[SynthLayer.Ship] ? _ship.Gain * vo[SynthLayer.Ship] * EngineFactor : 0;
		double thG = L[SynthLayer.Thruster] ? ThrusterGain * ThrusterEnvelope : 0;
		_thLP.Set(BiquadType.LowPass, 250 + 2400 * ThrusterEnvelope + 2000 * bon, 0.7, 0, sr);
		_distLP.Set(BiquadType.LowPass, Cutoff, 0.707, 0, sr);
		_whooshBP.Set(BiquadType.BandPass, WhooshFrequency, 0.7, 0, sr);
		_cabLP.Set(BiquadType.LowPass, 18000 * Math.Pow(CabinCutoff / 18000, Cabin), 0.707, 0, sr);
		double cabinGain = 1 - (1 - CabinVolume) * Cabin;
		double whoosh = Whoosh, master = Master;

		for (int i = 0; i < n; i++)
		{
			double w = _rng.NextSigned(), w2 = _rng.NextSigned();
			_br = (_br + 0.02 * w) / 1.02;
			double b = _br * 3.5;
			_br2 = (_br2 + 0.02 * w2) / 1.02;
			double b2 = _br2 * 3.5;
			_fl += (w - _fl) * 0.0015;

			double e = 0;
			if (gA > 0.0005)
				e += _plane.Sample(w, b) * gA;
			if (gB > 0.0005)
				e += _ship.Sample(w2, b2) * gB;
			if (thG > 0.0005)
			{
				double x = _thLP.Process(b) + _thBP.Process(b) * 0.9;
				x *= 0.85 + 6 * _fl;
				e += Math.Tanh(x * 2) * thG;
			}

			double m = _distLP.Process(e);
			if (whoosh > 0.0005)
				m += _whooshBP.Process(w) * whoosh;
			m = _cabLP.Process(m) * cabinGain;
			buf[offset + i] = (float)Math.Tanh(m * master);
		}
	}
}
