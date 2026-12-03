using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Las cuentas del núcleo 2 antigravedad (spec docs/sonido-4-nucleo2-firma.md, 2.2–2.6), por bloque. v y top en km/h;
// k = top / 396 escala los umbrales (1.2). Lógica pura.
public static class AntiGravMath
{
	private const double MidKmh = 200;
	private const double VolumeScale = 2.8;

	// Forma de la oscilación (2.2): ((1 + cos 2πφ) / 2)^p, con p entero (solo multiplicaciones)
	public static double Shape(double phase, int p)
	{
		double x = 0.5 + 0.5 * Math.Cos(2 * Math.PI * phase), s = 1;
		for (int i = 0; i < p; i++)
			s *= x;
		return s;
	}

	// Media de la forma en un ciclo: C(2p, p) / 4^p (con p = 2, 0,375)
	public static double ShapeMean(int p)
	{
		double m = 1;
		for (int i = 1; i <= p; i++)
			m *= (p + i) / (4.0 * i);
		return m;
	}

	// Donde empieza el difuminado (2.3): top − AgFade·k
	public static double FadeStart(double top, EngineRecipe r) => top - r.AgFade * CoreMath.Scale(top);

	// Ciclos por segundo sin bajadas (2.3): AgLow a 0, AgMid a 200 km/h y AgHigh al empezar el difuminado
	public static double BaseRate(double v, double top, EngineRecipe r)
	{
		double mid = MidKmh * CoreMath.Scale(top), from = FadeStart(top, r);
		return v <= mid
			? r.AgLow + (r.AgMid - r.AgLow) * SynthMath.Smooth(v / mid)
			: r.AgMid + (r.AgHigh - r.AgMid) * SynthMath.Smooth((v - mid) / Math.Max(1, from - mid));
	}

	// Ciclos por segundo (2.3), con la bajada al soltar (dd), la frenada (brD) y el «pasa de largo» (past)
	public static double CycleRate(double v, double top, double dd, double brD, double past, EngineRecipe r) =>
		BaseRate(v, top, r) * (1 - r.AgDropRate * dd) * (1 - brD) * (1 - 0.6 * past);

	// Factor de tono respecto al núcleo (2.1): rate · oct · (1 − drop·dd) · (1 − brD) · (1 − past)
	public static double PitchRate(double rate, double dd, double brD, double past, EngineRecipe r) =>
		rate * r.AgOctave * (1 - r.AgDrop * dd) * (1 - brD) * (1 - past);

	// Difuminado en punta (2.6): 1 hasta el difuminado, 0 en la punta y por encima (el boost no lo quita)
	public static double TopFade(double v, double top, EngineRecipe r) =>
		1 - SynthMath.Smooth((v - FadeStart(top, r)) / (r.AgFade * CoreMath.Scale(top)));

	// Lo que entra con la velocidad al arrancar (2.5): smoothstep de 0 a AgIn·k
	public static double InTarget(double v, double top, EngineRecipe r) => SynthMath.Smooth(v / (r.AgIn * CoreMath.Scale(top)));

	// Paso bajo (2.1), Hz
	public static double Cutoff(double g, double u, bool cockpit, EngineRecipe r) =>
		800 + r.AgBright * 2600 * g + 700 * u - (cockpit ? 200 : 0);

	// Volumen (2.6), con el de la capa: sin gas, al AgBackground + AgLiftVolume
	public static double Gain(double volume, double v, double top, double g, double fade, double inK, bool cockpit,
		EngineRecipe r)
	{
		double bg = Math.Min(1, r.AgBackground + r.AgLiftVolume);
		return volume * VolumeScale * (0.55 + 0.45 * Math.Min(1, v / (MidKmh * CoreMath.Scale(top)))) * (bg + (1 - bg) * g)
			* fade * inK * (cockpit ? 0.9 : 1);
	}
}

// Núcleo 2 antigravedad (spec docs/sonido-4-nucleo2-firma.md, 2; agVoice, buildAG y el bloque del núcleo 2 de audio en la
// maqueta designs/sonido-nucleo2-firma.html): la voz del golpe al retomar (el soplo de la nave, una octava abajo; en BLADE
// con su octava de arriba y en HAMMER con un tono grave) por un paso bajo, oscilando en volumen y unos cents de tono. Los
// ciclos suben con la velocidad; al soltar baja de vueltas (dd), al frenar baja más (br), parado se apaga en su tiempo (in)
// y se difumina antes de la punta. Block fija una vez por bloque suavizados, tono, filtros y ganancia; Sample da la
// muestra. Cada ruido con su semilla. Sin basura. Lógica pura.
public sealed class AntiGravCore
{
	private const double FilterQ = 1.14;      // 1,1 dB de Web Audio
	private const double DoubleGain = 0.45;   // K2: la octava de arriba
	private const double BodyGain = 0.18;     // K3: cada oscilador del tono grave
	private const double BodyDetune = 5;      // cents
	private const double BodyCutoff = 600;
	private const double BodyQ = 1.08;        // 0,7 dB de Web Audio

	// Onda del tono de K3: armónicos 1 · 0,3 · 0,1, normalizada a pico 1 como un PeriodicWave
	public static readonly double BodyNorm = ComputeBodyNorm();

	private readonly double _sr;
	private readonly int _seed;
	private ShipCore _ship;
	private BlowCore _a, _b;
	private readonly Biquad _lp = new(), _bodyLP = new();
	private double _ph, _bodyPh1, _bodyPh2, _bodyInc1, _bodyInc2;
	private double _g0, _step, _d0 = 1, _dStep;
	private int _sharp = 2;
	private bool _on;

	public AntiGravCore(ShipCore core, double sampleRate, int seed)
	{
		_sr = sampleRate;
		_seed = seed;
		SetCore(core);
		_bodyLP.Set(BiquadType.LowPass, BodyCutoff, BodyQ, 0, sampleRate);
	}

	// Estado, para las pruebas
	public ShipCore Core => _ship;
	public double Drop { get; private set; }        // dd: 0 con gas, 1 sin gas (bajada de vueltas)
	public double Braking { get; private set; }     // br
	public double In { get; private set; }          // in: 0 parado, 1 en marcha
	public double CycleRate { get; private set; }   // ar, ciclos por s, τ 0,25
	public double Depth { get; private set; }       // τ 0,1
	public double WowCents { get; private set; }    // amplitud del vaivén, τ 0,1
	public double PitchRate { get; private set; }   // rate2, τ 0,09
	public double Cutoff { get; private set; }      // Hz, τ 0,06
	public double Gain { get; private set; }        // τ 0,06
	public double Duck { get; private set; } = 1;   // la espera del golpe (3.4), por muestra en rampa
	public double Phase => _ph;

	// Otra nave (F10): rehace la voz una vez, no por bloque
	public void SetCore(ShipCore core)
	{
		_ship = core;
		_a = new BlowCore(core, _sr, _seed * 4241 + 5);
		_b = core.AntiGrav == AntiGravVoice.KickDouble ? new BlowCore(core, _sr, _seed * 4241 + 6) : null;
		_lp.Clear();
		_bodyLP.Clear();
	}

	// En reposo con el tono y el filtro de ahora: sin barridos al arrancar
	public void Settle(double rate, EngineRecipe r)
	{
		PitchRate = rate * r.AgOctave;
		Cutoff = AntiGravMath.Cutoff(0, 0, false, r);
		CycleRate = r.AgLow;
		Depth = r.AgDepth;
		WowCents = r.AgWow;
	}

	// Recolocación (6): bajada y frenada a su reposo; in sigue con la velocidad
	public void Reset()
	{
		Drop = 0;
		Braking = 0;
		Duck = 1;
	}

	// Una vez por bloque de n muestras. rate: el objetivo de tono del núcleo; gon: gas o boost; brake: freno pisado;
	// volume: el de la capa (0 = apagada: no suena ni se calcula la voz); duck: lo que la aparta el golpe (KickVoice.Duck,
	// sonido-4, 3.4)
	public void Block(int n, double v, double top, double g, bool gon, bool brake, double rate, bool cockpit, double volume,
		EngineRecipe r, double duck = 1)
	{
		double dt = n / _sr, u = Math.Min(1, v / top);
		Drop = SynthMath.Follow(Drop, gon ? 0 : 1, gon ? 0.12 : r.AgDropTime / 2.5, dt);
		double brT = brake && v > 1 ? 1 : 0;
		Braking = SynthMath.Follow(Braking, brT, brT > Braking ? 0.35 : 0.6, dt);
		double inT = AntiGravMath.InTarget(v, top, r);
		In = SynthMath.Follow(In, inT, inT > In ? 0.15 : r.AgStop / 3, dt);
		double past = r.AgPast * (1 - In), brD = r.AgBrake * Braking;

		CycleRate = SynthMath.Follow(CycleRate, AntiGravMath.CycleRate(v, top, Drop, brD, past, r), 0.25, dt);
		Depth = SynthMath.Follow(Depth, r.AgDepth, 0.1, dt);
		WowCents = SynthMath.Follow(WowCents, r.AgWow, 0.1, dt);
		PitchRate = SynthMath.Follow(PitchRate, AntiGravMath.PitchRate(rate, Drop, brD, past, r), 0.09, dt);
		Cutoff = SynthMath.Follow(Cutoff, AntiGravMath.Cutoff(g, u, cockpit, r), 0.06, dt);
		_sharp = Math.Max(1, r.AgSharp);

		_g0 = Gain;
		Gain = SynthMath.Follow(Gain, AntiGravMath.Gain(volume, v, top, g, AntiGravMath.TopFade(v, top, r), In, cockpit, r),
			0.06, dt);
		if (volume <= 0)
			_g0 = Gain = 0;
		_step = (Gain - _g0) / n;
		_d0 = Duck;
		Duck = duck;
		_dStep = (duck - _d0) / n;
		// Con la capa apagada o en silencio (parado, en punta) no se calcula la voz
		_on = _g0 > 1e-6 || Gain > 1e-6;
		if (!_on)
			return;

		// Vaivén de tono (2.2), por bloque: a todas las partes
		double cents = WowCents * (AntiGravMath.Shape(_ph, _sharp) - AntiGravMath.ShapeMean(_sharp));
		_a.SetRate(PitchRate, cents);
		_b?.SetRate(2 * PitchRate, cents);
		if (_ship.AntiGrav == AntiGravVoice.KickBody)
		{
			double f = _ship.F0 * PitchRate * 0.5 * Math.Pow(2, cents / 1200), d = Math.Pow(2, BodyDetune / 1200);
			_bodyInc1 = f / d / _sr;
			_bodyInc2 = f * d / _sr;
		}
		_lp.Set(BiquadType.LowPass, Cutoff, FilterQ, 0, _sr);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample(int i)
	{
		if (!_on)
			return 0;
		_ph += CycleRate / _sr;
		if (_ph >= 1)
			_ph -= 1;
		double depth = Depth, am = 1 - depth + depth * AntiGravMath.Shape(_ph, _sharp);

		double x = _a.Sample();
		if (_b != null)
			x += DoubleGain * _b.Sample();
		if (_ship.AntiGrav == AntiGravVoice.KickBody)
		{
			_bodyPh1 += _bodyInc1;
			if (_bodyPh1 >= 1)
				_bodyPh1 -= 1;
			_bodyPh2 += _bodyInc2;
			if (_bodyPh2 >= 1)
				_bodyPh2 -= 1;
			x += _bodyLP.Process((Body(_bodyPh1) + Body(_bodyPh2)) * BodyNorm * BodyGain);
		}
		return _lp.Process(x) * am * (_g0 + _step * (i + 1)) * (_d0 + _dStep * (i + 1));
	}

	// sen φ + 0,3·sen 2φ + 0,1·sen 3φ, con un solo seno y un solo coseno
	private static double Body(double phase)
	{
		double a = 2 * Math.PI * phase, s = Math.Sin(a), c = Math.Cos(a);
		return s + 0.3 * (2 * s * c) + 0.1 * (3 * s - 4 * s * s * s);
	}

	private static double ComputeBodyNorm()
	{
		double peak = 0;
		for (int i = 0; i < 8192; i++)
			peak = Math.Max(peak, Math.Abs(Body(i / 8192.0)));
		return 1 / peak;
	}
}
