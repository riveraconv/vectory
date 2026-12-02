using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Sintetizador reducido de un rival (spec docs/sonido-3-motores-naves.md, 9; el de docs/sonido-1b-motores-sinteticos.md, 9,
// con el núcleo en lugar de los dos motores del 5-B): el núcleo soplo de su nave (4.2 y 4.3) con el tono de 4.1 (su
// velocidad y su gas) y el filtro de 4.4, × 0,87; y el empuje (5.2) con ganancia fija 0,075·g (la mitad de la spec). Sin
// bamboleo, capas, golpe ni válvula; con el difuminado en punta de tu nave, que el boost quita. El desafinado y el
// Doppler multiplican el tono del núcleo. Al final, el filtro de distancia; encima, el soplido al pasar; y la cabina de
// tu cámara (paso bajo de 18 000 a 1300 Hz y volumen × 0,7), que es lo único de cabina que lleva. Encima, el volumen por
// ralentí (en segundo plano parado) y el factor de conjunto de todos los rivales (RivalVoiceGroup), los dos suavizados.
// A más de 400 m entrega silencio sin calcular. Bloques de 128 muestras, como EngineSynth. El lado y la atenuación por
// distancia los pone el AudioStreamPlayer3D. Sin Godot y sin basura. Lógica pura.
public sealed class RivalEngineSynth
{
	public const double CoreFactor = 0.87;
	public const double ThrustGain = 0.075;   // la mitad de la spec (0,15), como el empuje de tu nave (decisión del usuario)
	public const float SilenceDistance = 400f;
	private const double CabinCutoff = 1300;
	private const double CabinVolume = 0.7;
	private const double GasRise = 0.18, GasFall = 0.5, BoostRise = 0.15, BoostFall = 0.6;

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly BlowCore _core;
	private readonly Biquad _coreLP = new(), _thrBP = new(), _distLP = new(), _cabLP = new(), _whooshBP = new();
	private double _coreGain;

	// Entradas, cada frame
	public float SpeedRatio;      // velocidad / punta base, sin limitar por arriba
	public float TopKmh = (float)EngineRecipe.ReferenceTopKmh;   // punta base de su nave
	public bool Accelerate;
	public bool BoostActive;
	public bool Cockpit;          // tu cámara
	public float Distance;        // m a la cámara
	public float DopplerTarget = 1f;
	public float RelativeSpeed;   // |vS − vL|, m/s
	public float GroupTarget = 1f;   // factor de conjunto (RivalVoiceGroup)

	// Fijo por rival: desafinado de 0,95 a 1,07
	public double Detune { get; }

	// Tono y filtro del núcleo: la receta de tu nave (el mismo objeto del Player)
	public EngineRecipe Recipe = new();
	public float Master = SynthMix.Default.Master;
	// Al ralentí, en segundo plano: volumen del motor parado, que sube hasta 1 al llegar a IdleSpeed de la punta
	public float IdleLevel = SynthMix.Default.RivalIdleLevel;
	public float IdleSpeed = SynthMix.Default.RivalIdleSpeed;

	// Suavizados, para las pruebas
	public ShipCore Core => _core.Core;
	public double Gas { get; private set; }         // g
	public double Boost { get; private set; }       // b
	public double Rate { get; private set; }        // factor de tono, sin desafinado ni Doppler; τ 0,09
	public double CoreCutoff { get; private set; }
	public double ThrustFrequency { get; private set; } = 900;
	public double Cabin { get; private set; }
	public double Doppler { get; private set; } = 1;
	public double Cutoff { get; private set; } = RivalSoundMath.DistanceCutoff(0f);
	public double WhooshFrequency { get; private set; } = 900;
	public double Whoosh { get; private set; }
	public double Group { get; private set; } = 1;   // τ 0,15
	public double Idle { get; private set; }         // volumen por ralentí, τ 0,15
	public double TopFade { get; private set; } = 1;   // difuminado en punta
	public bool Silent { get; private set; }

	public RivalEngineSynth(double sampleRate, int seed, double detune, ShipCore core = null)
	{
		_sr = sampleRate;
		_rng = new SynthRandom(seed);
		Detune = detune;
		_core = new BlowCore(core ?? CoreCatalog.Vector, sampleRate, seed);
		Rate = CoreMath.PitchRate(0, TopKmh, 0, 0, Recipe);
		CoreCutoff = CoreMath.Cutoff(_core.Core, 0, 0, false, Recipe);
		Idle = IdleLevel;
	}

	// Volumen por ralentí: IdleLevel parado, 1 desde IdleSpeed (fracción de la punta), smoothstep entre medias
	public static double IdleGain(double speedRatio, double idleLevel, double idleSpeed) =>
		idleLevel + (1 - idleLevel) * (idleSpeed > 0 ? SynthMath.Smooth(speedRatio / idleSpeed) : 1);

	// Desafinado al azar entre 0,95 y 1,07
	public static double RandomDetune(Random rng) => 0.95 + 0.12 * rng.NextDouble();

	// Recolocación: gas y boost a 0 al momento
	public void ResetDrive()
	{
		Gas = 0;
		Boost = 0;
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

	private static double Follow(double x, double target, double tau, double dt) => SynthMath.Follow(x, target, tau, dt);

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
		EngineRecipe r = Recipe;
		double top = TopKmh > 0f ? TopKmh : EngineRecipe.ReferenceTopKmh;
		double v = Math.Max(0, SpeedRatio) * top;
		double gas = Accelerate || BoostActive ? 1 : 0, bst = BoostActive ? 1 : 0;
		Gas = Follow(Gas, gas, gas > Gas ? GasRise : GasFall, dt);
		Boost = Follow(Boost, bst, bst > Boost ? BoostRise : BoostFall, dt);
		double g = Gas, b = Boost;

		// Núcleo (4.1 y 4.4): tono, filtro y ganancia, sin bamboleo; la cabina la pone el final de la cadena
		Rate = Follow(Rate, CoreMath.PitchRate(v, top, g, b, r), 0.09, dt);
		CoreCutoff = Follow(CoreCutoff, CoreMath.Cutoff(_core.Core, g, b, false, r), 0.05, dt);
		// Ralentí y conjunto: el ralentí baja solo el motor; el conjunto, también el soplido
		Idle = Follow(Idle, IdleGain(Math.Max(0, SpeedRatio), IdleLevel, IdleSpeed), 0.15, dt);
		double gr0 = Group;
		Group = Follow(Group, Math.Clamp(GroupTarget, 0f, 1f), 0.15, dt);
		double grStep = (Group - gr0) / n;
		double g0 = _coreGain;
		// Difuminado en punta (el de tu nave, que el boost quita): núcleo y empuje
		TopFade = CoreMath.TopFade(v, top, b, r);
		_coreGain = Follow(_coreGain, CoreFactor * CoreMath.Gain(TopFade, g, b, false), 0.03, dt);
		double coreStep = (_coreGain - g0) / n;

		Cabin = Follow(Cabin, Cockpit ? 1 : 0, 0.08, dt);
		Doppler += (DopplerTarget - Doppler) * Math.Min(1, 12 * dt);
		Cutoff = Follow(Cutoff, RivalSoundMath.DistanceCutoff(Distance), 0.05, dt);
		WhooshFrequency = Follow(WhooshFrequency, 900 * Doppler, 0.05, dt);
		Whoosh = Follow(Whoosh, RivalSoundMath.WhooshGain(RelativeSpeed, Distance), 0.03, dt);
		ThrustFrequency = Follow(ThrustFrequency, 900 + 1400 * (v / top) + 800 * b, 0.05, dt);

		_core.SetRate(Rate * Detune * Doppler, 0);
		_coreLP.Set(BiquadType.LowPass, CoreCutoff, 1.07, 0, sr);
		_thrBP.Set(BiquadType.BandPass, ThrustFrequency, 0.8, 0, sr);
		_distLP.Set(BiquadType.LowPass, Cutoff, 0.707, 0, sr);
		_whooshBP.Set(BiquadType.BandPass, WhooshFrequency, 0.7, 0, sr);
		_cabLP.Set(BiquadType.LowPass, 18000 * Math.Pow(CabinCutoff / 18000, Cabin), 0.707, 0, sr);
		double cabinGain = 1 - (1 - CabinVolume) * Cabin;
		double thG = ThrustGain * g * TopFade, whoosh = Whoosh, master = Master, idle = Idle;

		for (int i = 0; i < n; i++)
		{
			double w = _rng.NextSigned();
			double e = _coreLP.Process(_core.Sample()) * (g0 + coreStep * (i + 1));
			if (thG > 0.0005)
				e += _thrBP.Process(0.5 * w) * thG;

			double m = _distLP.Process(e * idle);
			if (whoosh > 0.0005)
				m += _whooshBP.Process(_rng.NextSigned()) * whoosh;
			m = _cabLP.Process(m) * cabinGain * (gr0 + grStep * (i + 1));
			buf[offset + i] = (float)Math.Tanh(m * master);
		}
	}
}
