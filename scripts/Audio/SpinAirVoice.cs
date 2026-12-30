using System;

namespace Vectory.Audio;

// El aire de una nave que va de lado tras un golpe (spec docs/naves-12-choques.md, 10.2; whoosh de designs/naves-choques.html):
// ruido blanco por un paso banda que sube con lo que va de lado y ruido marrón por un paso bajo. Update pone los objetivos (cada
// trozo) y Mix los sigue por bloque de 128, con las ganancias en rampa: entra y sale sin clic. Con ganancia 0 no calcula nada.
// Mono: el lado de los rivales lo pone su reproductor 3D. Sin basura. Lógica pura.
public sealed class SpinAirVoice
{
	public const int BlockSize = 128;

	public const double AirLow = 320, AirRange = 900, AirQ = 0.8, AirFullSpeed = 80;   // Hz, Hz, Q y m/s
	public const double RumbleCutoff = 240, RumbleQ = 0.707, RumbleGain = 0.5;
	public const double FullSpeed = 60;                      // m/s
	public const double Crossed = 0.35, CrossedGrip = 0.8;   // cruzada sin trompo: su parte, con menos agarre que esto
	public const double AirTau = 0.03, RumbleTau = 0.04;     // s
	private const double SilentGain = 1e-4;

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly Biquad _air = new(), _rumble = new();
	private double _frequencyTarget = AirLow, _airTarget, _rumbleTarget, _brown;
	private bool _running;   // con sonido: los filtros llevan estado

	public SpinAirVoice(double sampleRate, int seed)
	{
		_sr = sampleRate;
		_rng = new SynthRandom(seed);
	}

	public double Frequency { get; private set; } = AirLow;
	public double AirGain { get; private set; }
	public double Rumble { get; private set; }
	public bool Active => _running;

	// Cuánto sopla según cómo esté la nave: 1 en trompo o siniestro, algo si va cruzada; si no, nada
	public static double Amount(bool spinning, double grip) => spinning ? 1 : grip < CrossedGrip ? Crossed : 0;

	// speed: m/s de la nave; side: los que van de lado; amount: Amount; factor: el Doppler (1 en tu nave)
	public void Update(double speed, double side, double amount, double factor, double volume)
	{
		speed = Math.Max(0, speed);
		double q = Math.Min(1, Math.Abs(side) / (speed + 1));
		double level = Math.Max(0, amount * volume) * Math.Min(1, speed / FullSpeed);
		_frequencyTarget = (AirLow + AirRange * q * Math.Min(1, speed / AirFullSpeed)) * factor;
		_airTarget = level * (0.08 + 0.5 * q * q);
		_rumbleTarget = level * RumbleGain * q;
	}

	// En reposo y sin sonido desde el bloque siguiente (F10, salir)
	public void Reset()
	{
		_frequencyTarget = Frequency = AirLow;
		_airTarget = _rumbleTarget = AirGain = Rumble = 0;
		Silence();
	}

	private void Silence()
	{
		_air.Clear();
		_rumble.Clear();
		_brown = 0;
		_running = false;
	}

	// output[offset..offset+frames) con la voz, o ceros si está callada. Devuelve si ha sonado algo
	public bool Mix(float[] output, int offset, int frames)
	{
		bool any = false;
		for (int done = 0; done < frames; done += BlockSize)
			any |= Block(output, offset + done, Math.Min(BlockSize, frames - done));
		return any;
	}

	private bool Block(float[] output, int offset, int n)
	{
		double dt = n / _sr, a0 = AirGain, r0 = Rumble;
		Frequency = SynthMath.Follow(Frequency, _frequencyTarget, AirTau, dt);
		AirGain = SynthMath.Follow(AirGain, _airTarget, AirTau, dt);
		Rumble = SynthMath.Follow(Rumble, _rumbleTarget, RumbleTau, dt);
		if (_airTarget <= 0 && _rumbleTarget <= 0 && AirGain < SilentGain && Rumble < SilentGain)
		{
			AirGain = Rumble = 0;
			if (a0 <= 0 && r0 <= 0)
			{
				if (_running)
					Silence();
				Array.Clear(output, offset, n);
				return false;
			}
		}
		_running = true;
		_air.Set(BiquadType.BandPass, Frequency, AirQ, 0, _sr);
		_rumble.Set(BiquadType.LowPass, RumbleCutoff, RumbleQ, 0, _sr);
		double aStep = (AirGain - a0) / n, rStep = (Rumble - r0) / n;
		for (int i = 0; i < n; i++)
		{
			double w = _rng.NextSigned();
			_brown = (_brown + 0.02 * w) / 1.02;
			output[offset + i] = (float)(_air.Process(w) * (a0 + aStep * (i + 1)) + _rumble.Process(_brown * 3.5) * (r0 + rStep * (i + 1)));
		}
		return true;
	}
}
