using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Ajustes del sonido del rastro y de las explosiones (spec docs/naves-10-rastro.md, 8.3; grupo «Rastro» del Inspector). Los de
// cabina compensan el filtro de cabina: lo de fuera suena × esto oído desde dentro
public sealed class WakeSoundSettings
{
	public const double RivalWake = 1.25, RivalBurst = 1.3;   // los rivales, antes de la distancia

	public float WakeVolume = 1f;
	public float BurstVolume = 1f;
	public float WakeCabin = 1.7f;
	public float BurstCabin = 1.9f;

	// Con la vista ya suavizada (cabS, 0 fuera y 1 en cabina)
	public double Wake(double cabS) => WakeVolume * (1 + (WakeCabin - 1) * cabS);
	public double Burst(double cabS) => BurstVolume * (1 + (BurstCabin - 1) * cabS);
}

// El rastro que se oye mientras la nave corre (spec docs/naves-10-rastro.md, 8.1; rasVoice de designs/naves-rastro.html): agua
// (ruido blanco por un paso banda y un paso alto) o polvo (ruido marrón y blanco por dos paso banda), con una ondulación muy
// lenta. Update pone lo de este trozo; Mix lo calcula por bloques de 128. Callada no calcula nada. Mono: el lado de los rivales
// lo pone su reproductor 3D. Sin basura. Lógica pura.
public sealed class WakeVoice
{
	public const int BlockSize = 128;
	public const double WaterGain = 0.057, DustGain = 0.06;
	public const double MaxIntensity = 1.3, MaxBandIntensity = 1.2;
	public const double Tau = 0.08;                // s
	private const double WhiteLevel = 0.5;         // el ruido blanco de la maqueta va de −0,5 a 0,5
	private const double BrownLevel = 3.5;
	private const double WaterWave = 0.35, DustWave = 0.5, WaveDepth = 0.5, DustRate = 1.3;
	private const double SilentGain = 1e-5;
	private static readonly double HighQ = Math.Pow(10, 1 / 20.0);   // 1 dB de Web Audio (la de serie)

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly Biquad _band = new(), _second = new();
	private readonly double[] _a = new double[BlockSize], _b = new double[BlockSize], _swell = new double[BlockSize];
	private double _brown, _wave;   // los dos ruidos marrones
	private bool _water, _set, _setWater;   // _set: la segunda banda, que no cambia, ya puesta para agua o polvo
	private double _setHz;
	private double _target, _hz, _hzTarget;

	public WakeVoice(double sampleRate, int seed)
	{
		_sr = sampleRate;
		_rng = new SynthRandom(seed);
	}

	public double Gain { get; private set; }
	public double BandHz => _hz;
	public bool Active => Gain > 0 || _target > 0;

	// intensity: la I de la nave (WakeEmitter); wet: lo mojada que está la pista; volume: el del Inspector, con la cabina
	public void Update(double intensity, bool water, double wet, double volume)
	{
		_water = water;
		intensity = double.IsFinite(intensity) ? Math.Max(0, intensity) : 0;
		_target = Level(intensity, water, wet) * Math.Max(0, volume);
		_hzTarget = Band(intensity, water);
	}

	public static double Level(double intensity, bool water, double wet) =>
		Math.Min(MaxIntensity, intensity) * (water ? WaterGain * (0.5 + 0.5 * wet) : DustGain);

	// Con el tope de la maqueta: con boost y derrape a la vez, la I pasa de 2 y el sonido se iría a los agudos
	public static double Band(double intensity, bool water)
	{
		double i = Math.Min(MaxBandIntensity, intensity);
		return water ? 1500 + 1100 * i : 420 + 260 * i;
	}

	// Callada al momento
	public void Reset() => _target = Gain = 0;

	// output[offset..offset+frames) con la voz, o ceros si está callada. Devuelve si ha sonado algo
	public bool Mix(float[] output, int offset, int frames)
	{
		bool any = false;
		for (int done = 0; done < frames; done += BlockSize)
			any |= Block(output, offset + done, Math.Min(BlockSize, frames - done));
		return any;
	}

	// Ruido marrón como el de los bucles de la maqueta leídos a rate de velocidad: el mismo nivel, con el corte × rate. Sale
	// del ruido blanco del bloque leído al revés, para que no se reste con él: un sorteo menos por muestra
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void Brown(double[] white, double[] output, int n, double rate, ref double state)
	{
		double c = 0.02 * rate, keep = 1 / (1 + c), level = state;
		double gain = BrownLevel / WhiteLevel * Math.Sqrt(0.02 * c) * keep;
		for (int i = 0; i < n; i++)
		{
			level = level * keep + white[n - 1 - i] * gain;
			output[i] = level;
		}
		state = level;
	}

	// Solo cuando cambian: con la velocidad quieta no se recalcula nada
	private void SetFilters()
	{
		bool other = !_set || _setWater != _water;
		if (other)
		{
			_set = true;
			_setWater = _water;
			if (_water)
				_second.Set(BiquadType.HighPass, 5200, HighQ, 0, _sr);
			else
				_second.Set(BiquadType.BandPass, 1700, 0.6, 0, _sr);
		}
		if (!other && Math.Abs(_hz - _setHz) < 1)
			return;
		_setHz = _hz;
		_band.Set(BiquadType.BandPass, _hz, _water ? 0.45 : 0.5, 0, _sr);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool Block(float[] output, int offset, int n)
	{
		double g = Gain, dt = n / _sr;
		if (g <= 0 && _target <= 0)
		{
			Array.Clear(output, offset, n);
			return false;
		}
		if (g <= 0)
		{
			_band.Clear();
			_second.Clear();
			_hz = _hzTarget;
		}
		Gain = SynthMath.Follow(g, _target, Tau, dt);
		if (_target <= 0 && Gain < SilentGain)
			Gain = 0;
		_hz = SynthMath.Follow(_hz, _hzTarget, Tau, dt);
		SetFilters();
		double[] a = _a, b = _b;
		double first, second, wave;
		_rng.Fill(b, n, WhiteLevel);
		if (_water)
		{
			Array.Copy(b, a, n);
			first = 1;
			second = 0.3;
			wave = WaterWave;
		}
		else
		{
			Brown(b, a, n, DustRate, ref _brown);
			first = 1.6;
			second = 0.32;
			wave = DustWave;
		}
		double[] swell = _swell;
		Brown(b, swell, n, wave, ref _wave);
		_band.Process(a, n);
		_second.Process(b, n);
		double step = (Gain - g) / n;
		for (int i = 0; i < n; i++)
			output[offset + i] = (float)((a[i] * first + b[i] * second) * (1 + WaveDepth * swell[i]) * (g + step * (i + 1)));
		return true;
	}
}
