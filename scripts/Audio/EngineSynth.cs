using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Sintetizador del motor de una nave (spec docs/sonido-1b-motores-sinteticos.md, 3 a 6; clase Synth de la maqueta
// designs/sonido-motor-sintetico.html, portada tal cual): los dos motores del 5-B (avión AFTERBURNER y nave ANTIGRAV, spec
// docs/sonido-1c-motor-5b.md), thruster, silbido, boost y antigravedad, con la cabina dentro. Al soltar el gas, bajón de
// vueltas, petardeo y soplido; al frenar, aerofreno y freno magnético (spec docs/sonido-2-gas-freno.md, 4 y 5). Los
// golpes, el soplido, la fuerza de frenada y el latido no los decide aquí: llegan de GasBrakeEvents cada frame
// (TriggerPop, TriggerBlow, BrakeStrength, SetBeat). Trabaja en bloques de 128
// muestras: al empezar cada uno calcula suavizados, frecuencias, ganancias y filtros, y dentro va muestra a muestra.
// Mono, salida tanh(m·master) en −1…1. No sabe nada de Godot: se prueba con un array. Sin basura por bloque.
public sealed class EngineSynth
{
	public const int BlockSize = 128;

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly SynthEngine _plane;
	private readonly SynthEngine _ship;
	private readonly double[] _ag = new double[5];
	private readonly double _dI, _dI2;

	private readonly Biquad _cabLP = new(), _cabLS = new(), _thLP = new(), _thBP = new(), _airBP = new(), _airHS = new(),
		_airLP = new(), _abBP = new(), _hissHP = new(), _burstBP = new(), _whBP = new(), _agBP = new(),
		_popBP = new(), _popHP = new(), _bwBP = new(), _abrBP = new(), _abrLP = new();

	private double _br, _br2, _fl;
	private double _thF = 40, _thP;
	private bool _previousBoost;
	private double _popPh, _popF = 150, _bwU, _crackE;
	private double _mgPh;

	// Entradas (3)
	public float SpeedRatio;   // s, sin limitar por arriba
	public bool Accelerate;
	public bool BoostActive;
	public bool Cockpit;
	public float BrakeStrength;   // brS, de GasBrakeEvents (sonido-2, 3.3): aquí no se calcula

	// Capas y volumen general (los del Inspector, con ApplyMix)
	public readonly bool[] Layers = { true, true, true, true, true, true };
	public readonly float[] Volumes = (float[])SynthMix.Default.Volumes.Clone();
	public float Master = SynthMix.Default.Master;

	// Soltar gas y frenar (los del Inspector; el Player pasa siempre el mismo objeto)
	public GasBrakeSettings GasBrake = new();
	public FreeRevSettings FreeRev = new();   // revolucionar parado

	// Suavizados y estado, para las pruebas
	public double Time { get; private set; }
	public double S { get; private set; }
	public double Throttle { get; private set; }
	public double Boost { get; private set; }
	public double ThrusterEnvelope { get; private set; }
	public double Cabin { get; private set; }
	public double AirWave { get; private set; } = 0.9;
	public double BoostFlare { get; private set; }
	public double Ignition { get; private set; }
	public double Ignition2 { get; private set; }
	public double Whoosh { get; private set; }
	public double Unload { get; private set; }         // unl: tiende a 0 con gas y a 1 sin gas (bajón de vueltas)
	public double PitchDip { get; private set; } = 1;  // lo que multiplica la frecuencia de los dos motores
	public double Revs { get; private set; }           // vueltas propias (0–1): suben con gas, bajan sin él
	public double EngineSpeed { get; private set; }    // la velocidad con la que suenan los motores
	public double PopEnvelope { get; private set; }    // popE
	public double BlowEnvelope { get; private set; }   // bw
	public double BeatPhase { get; private set; }      // mgT, en vueltas: lo fija la lógica al empezar cada frame
	public double AirBrakeGain { get; private set; }   // abrG
	public double MagneticGain { get; private set; }   // mgG

	public EngineSynth(double sampleRate, int seed)
	{
		_sr = sampleRate;
		_rng = new SynthRandom(seed);
		_dI = Math.Exp(-1 / (0.28 * sampleRate));
		_dI2 = Math.Exp(-1 / (0.35 * sampleRate));
		_hissHP.Set(BiquadType.HighPass, 2600, 0.7, 0, sampleRate);
		_burstBP.Set(BiquadType.BandPass, 700, 0.8, 0, sampleRate);
		_airHS.Set(BiquadType.HighShelf, 5000, 0.707, -6, sampleRate);
		_thBP.Set(BiquadType.BandPass, 85, 1.4, 0, sampleRate);
		_popBP.Set(BiquadType.BandPass, 300, 0.7, 0, sampleRate);
		_popHP.Set(BiquadType.HighPass, 1500, 0.7, 0, sampleRate);
		_abrLP.Set(BiquadType.LowPass, 300, 0.7, 0, sampleRate);
		_plane = new SynthEngine(sampleRate, SynthCatalog.Afterburner);
		_ship = new SynthEngine(sampleRate, SynthCatalog.Antigrav);
	}

	public double SampleRate => _sr;

	// Copia la mezcla (sin basura)
	public void ApplyMix(SynthMix mix)
	{
		for (int i = 0; i < SynthLayer.Count; i++)
		{
			Layers[i] = mix.Layers[i];
			Volumes[i] = mix.Volumes[i];
		}
		Master = mix.Master;
	}

	// Un golpe del petardeo (sonido-2, 4.2, con ruido de postquemador): sustituye al que esté sonando. El tono pf centra
	// la banda del cuerpo (2·pf) y es la frecuencia del seno, si está puesto.
	public void TriggerPop(double strength, double pitch)
	{
		PopEnvelope = strength;
		_crackE = strength;
		_popF = pitch;
		_popPh = 0;
		_popBP.Set(BiquadType.BandPass, 2 * pitch, 0.7, 0, _sr);
	}

	// El soplido al soltar (sonido-2, 4.3), con bu = u en el momento de soltar
	public void TriggerBlow(double speed)
	{
		BlowEnvelope = 1;
		_bwU = speed;
	}

	// El latido magnético de la lógica (sonido-2, 5.2): al empezar cada frame, para que el sonido y el brillo vayan a la par;
	// dentro del frame lo sigue avanzando el sintetizador
	public void SetBeat(double phase)
	{
		BeatPhase = phase;
	}

	// Recolocación (10; y sonido-2, 7): gas, boost, thruster y llamarada a 0 al momento, sin disparar el soplido del
	// boost; sin bajón, petardeo ni soplido
	public void ResetDrive()
	{
		Throttle = 0;
		Boost = 0;
		ThrusterEnvelope = 0;
		BoostFlare = 0;
		Unload = 0;
		Revs = 0;
		PopEnvelope = 0;
		_crackE = 0;
		BlowEnvelope = 0;
		BrakeStrength = 0;
	}

	// Rellena output[0..frames) en bloques de 128 (el último puede ser más corto). Con 0 frames no cambia nada (pausa).
	public void Mix(float[] output, int frames)
	{
		int offset = 0;
		while (offset < frames)
		{
			int n = Math.Min(BlockSize, frames - offset);
			ProcessBlock(output, offset, n);
			offset += n;
		}
	}

	private static double Follow(double x, double target, double tau, double dt) => SynthMath.Follow(x, target, tau, dt);

	// Compilado optimizado desde la primera llamada: sin tiered compilation no se recompila a media carrera (daba un pico)
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void ProcessBlock(float[] buf, int offset, int n)
	{
		double sr = _sr, dt = n / sr;
		bool[] L = Layers;
		float[] vo = Volumes;

		Time += dt;
		S = Follow(S, SpeedRatio, 0.03, dt);
		double gas = Accelerate || BoostActive ? 1 : 0;
		Throttle = Follow(Throttle, gas, 1.0 / 6, dt);
		Boost = Follow(Boost, BoostActive ? 1 : 0, 0.2, dt);
		ThrusterEnvelope = Follow(ThrusterEnvelope, gas, gas > ThrusterEnvelope ? 1.0 / 7 : 1.0 / 2.6, dt);
		Cabin = Follow(Cabin, Cockpit ? 1 : 0, 0.08, dt);

		double s = S, u = Math.Min(1, Math.Max(0, s)), bon = Boost, cab = Cabin, t = Time;
		// Bajón de vueltas (sonido-2, 4.1)
		GasBrakeSettings gb = GasBrake;
		Unload = Follow(Unload, gas > 0 ? 0 : 1, gas > 0 ? 0.08 : 0.25, dt);
		PitchDip = gb.RevDip ? 1 - gb.RevDipAmount * Unload * u : 1;
		// Revolucionar parado: los dos motores suenan con la velocidad de sus vueltas si es mayor que la real (el resto de
		// capas, con la real)
		FreeRevSettings fr = FreeRev;
		Revs = Follow(Revs, gas, gas > Revs ? fr.Rise : fr.Fall, dt);
		double sE = FreeRevMath.EngineSpeed(s, Revs, fr), uE = Math.Min(1, Math.Max(0, sE));
		EngineSpeed = sE;
		double cvE = SynthMath.PitchCurve(sE);
		_plane.Block(sE, uE, cvE, Throttle, bon, t, PitchDip);
		_ship.Block(sE, uE, cvE, Throttle, bon, t + 17, PitchDip);
		double gA = L[SynthLayer.Plane] ? _plane.Gain * vo[SynthLayer.Plane] : 0;
		double gB = L[SynthLayer.Ship] ? _ship.Gain * vo[SynthLayer.Ship] : 0;

		// Frenada (sonido-2, 5): brS llega de la lógica; el magnético retuerce la antigravedad
		double brS = Math.Clamp(BrakeStrength, 0, 1), bv = gb.BrakeVolume;
		double mag = ((int)gb.Brake & 2) != 0 ? brS : 0;
		double abrG = ((int)gb.Brake & 1) != 0 ? gb.AirGain * brS * u * bv : 0;
		AirBrakeGain = abrG;
		if (abrG > 0.0005)
			_abrBP.Set(BiquadType.BandPass, 500 + 900 * u, 0.6, 0, sr);
		double mgF = 40 + 60 * u, mgW = gb.BeatBase + gb.BeatSpeed * u;
		double mgG = gb.MagneticGain * mag * bv * (0.3 + 0.7 * u);
		MagneticGain = mgG;
		double mgT = BeatPhase;

		double agF = (48 + 30 * u) * (1 - 0.25 * mag * u), agW = 1.5 + 6 * u + 10 * mag;
		double agG = L[SynthLayer.AntiGrav] ? 0.2 * (1 - 0.3 * u) * (1 + 0.8 * mag) * vo[SynthLayer.AntiGrav] : 0;
		_agBP.Set(BiquadType.BandPass, 900 + 600 * u, 6, 0, sr);
		_cabLP.Set(BiquadType.LowPass, 18000 * Math.Pow(1700.0 / 18000, cab), 0.707, 0, sr);
		_cabLS.Set(BiquadType.LowShelf, 140, 0.707, 6 * cab, sr);

		double kHi = SynthMath.Smooth((s - 0.78) / 0.22);
		double thG = L[SynthLayer.Thruster] ? 0.26 * ThrusterEnvelope * (1 + 0.8 * kHi) * (1 + 0.5 * bon) * vo[SynthLayer.Thruster] : 0;
		_thLP.Set(BiquadType.LowPass, 250 + 2400 * ThrusterEnvelope + 2000 * bon, 0.7, 0, sr);

		double ka = SynthMath.Smooth((s - 0.6) / 0.4);
		AirWave = Follow(AirWave, 0.82 + 0.18 * Math.Sin(0.33 * t) * Math.Sin(0.71 * t), 0.5, dt);
		double airG = L[SynthLayer.Air] ? 0.085 * 4.5 * ka * ka * AirWave * (1 + 0.45 * bon) * (0.5 + 0.05 * cab) * vo[SynthLayer.Air] : 0;
		_airBP.Set(BiquadType.BandPass, 1800 + 3400 * Math.Min(1.25, s), 0.9, 0, sr);
		_airLP.Set(BiquadType.LowPass, 14000 * Math.Pow(3200.0 / 14000, cab), 0.707, 0, sr);

		if (BoostActive && !_previousBoost)
		{
			Ignition = 1;
			Ignition2 = 1;
			_thF = 140;
			_thP = 0;
		}
		if (!BoostActive && _previousBoost)
			Whoosh = 1;
		_previousBoost = BoostActive;
		BoostFlare = Follow(BoostFlare, BoostActive ? 1 : 0, BoostActive ? 0.08 : 0.3, dt);
		_abBP.Set(BiquadType.BandPass, 450 + 700 * u, 0.55, 0, sr);
		_whBP.Set(BiquadType.BandPass, 300 + 1600 * Whoosh, 1.3, 0, sr);
		double bL = L[SynthLayer.Boost] ? vo[SynthLayer.Boost] : 0;
		double master = Master;

		// Petardeo y soplido (sonido-2, 4.2 y 4.3)
		double lv = gb.LiftVolume, popE = PopEnvelope, popF = _popF, bw = BlowEnvelope;
		double dP = Math.Exp(-1 / (gb.PopDecay * sr)), dC = Math.Exp(-1 / (gb.PopCrackDecay * sr));
		double crE = _crackE, popBody = gb.PopBody, popDrive = gb.PopDrive, popCrack = gb.PopCrack;
		double popCrackle = gb.PopCrackle, popTone = gb.PopTone;
		double bwG = 0.45 * (0.3 + 0.7 * _bwU) * lv;
		if (bw >= 0.001)
			_bwBP.Set(BiquadType.BandPass, gb.BlowBandBase + gb.BlowBandRange * bw, 1.4, 0, sr);

		double ign = Ignition, ign2 = Ignition2, bonE = BoostFlare, wh = Whoosh;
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

			double th = 0;
			if (thG > 0.0005)
			{
				double x = _thLP.Process(b) + _thBP.Process(b) * 0.9;
				x *= 0.85 + 6 * _fl;
				th = Math.Tanh(x * 2) * thG;
			}

			double bo = 0;
			if (bL > 0)
			{
				if (ign > 0.0005)
				{
					_thF += (36 - _thF) * 0.00025;
					_thP += _thF / sr;
					bo += Math.Sin(SynthMath.Tau * _thP) * ign * 0.7 + _burstBP.Process(w) * ign2 * 1.2;
					ign *= _dI;
					ign2 *= _dI2;
				}
				if (bonE > 0.001)
				{
					double x = _abBP.Process(b + w * 0.3);
					bo += Math.Tanh(x * 2.2) * 0.8 * bonE * (0.8 + 6 * _fl) + _hissHP.Process(w) * 0.05 * bonE;
				}
				if (wh > 0.001)
					bo += _whBP.Process(w) * wh * 0.6;
				bo *= bL;
			}

			double ag = 0;
			if (agG > 0)
			{
				double[] a = _ag;
				const double T = SynthMath.Tau;
				a[0] += agF / sr; if (a[0] >= 1) a[0] -= 1;
				a[1] += agF * 1.5 / sr; if (a[1] >= 1) a[1] -= 1;
				a[2] += agF * 2.01 / sr; if (a[2] >= 1) a[2] -= 1;
				a[3] += agW / sr; if (a[3] >= 1) a[3] -= 1;
				ag = (Math.Sin(T * a[0]) + 0.5 * Math.Sin(T * a[1]) + 0.25 * Math.Sin(T * a[2]))
					* (1 - 0.3 * (0.5 + 0.5 * Math.Sin(T * a[3]))) + _agBP.Process(w2) * 1.2;
				ag *= agG;
			}

			// Lo nuevo de sonido-2 (4.4), antes de los filtros de cabina. popBP se procesa en todas las muestras
			double nw = 0;
			// Golpe: cuerpo de ruido grave saturado, chasquido agudo y chisporroteo (los filtros, en todas las muestras)
			double imp = 0;
			if (popE >= 0.001 && popCrackle > 0 && _rng.Next() < popCrackle * popE)
				imp = _rng.NextSigned() * 1.5;
			double body = _popBP.Process(b * 1.2 + w * 0.25);
			double crack = _popHP.Process(w * crE + imp);
			if (popE >= 0.001)
			{
				_popPh += popF / sr;
				double x = (body * popBody + Math.Sin(SynthMath.Tau * _popPh) * popTone) * popE;
				nw += (Math.Tanh(x * popDrive) + crack * popCrack) * 0.7 * lv;
				popE *= dP;
				crE *= dC;
			}
			else if (crE > 0)
			{
				crE = 0;
			}
			if (bw >= 0.001)
				nw += _bwBP.Process(w) * bw * bwG;
			if (abrG > 0.0005)
			{
				double x = _abrBP.Process(w) * 0.8 + _abrLP.Process(b) * 0.6;
				nw += Math.Tanh(x * 1.5) * abrG * (0.8 + 6 * _fl);
			}
			mgT += mgW / sr;
			if (mgT >= 1)
				mgT -= 1;
			if (mgG > 0.0005)
			{
				_mgPh += mgF / sr;
				if (_mgPh >= 1)
					_mgPh -= 1;
				double x = Math.Sin(SynthMath.Tau * _mgPh) + 0.5 * Math.Sin(2 * SynthMath.Tau * _mgPh);
				nw += Math.Tanh(x * 3) * (1 - 0.5 * (0.5 + 0.5 * Math.Sin(SynthMath.Tau * mgT))) * mgG;
			}

			double m = _cabLS.Process(_cabLP.Process(e + th + bo + ag + nw));
			if (airG > 0)
				m += _airLP.Process(_airHS.Process(_airBP.Process(w))) * airG;
			buf[offset + i] = (float)Math.Tanh(m * master);
		}
		Ignition = ign;
		Ignition2 = ign2;
		Whoosh = wh * Math.Exp(-dt / 0.45);
		PopEnvelope = popE;
		_crackE = crE;
		BeatPhase = mgT;
		BlowEnvelope = bw * Math.Exp(-dt / gb.BlowDecay);
	}
}
