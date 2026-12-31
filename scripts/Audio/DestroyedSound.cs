using System;
using System.Threading.Tasks;

namespace Vectory.Audio;

// Sonidos ya calculados de tu nave destruida (spec docs/naves-13-destruccion.md, 9; mkDead de designs/naves-destruccion.html):
// la rotura, el arrastre de chapa y varios golpes de cada tipo para la caída. Se calculan una vez, en otro hilo, al montar la
// primera carrera, y valen para todas: al sonar no se calcula ni se reserva nada. Lógica pura.
public sealed class DestroyedSoundBank
{
	public const double BreakSeconds = 3.2, DragSeconds = 3, SeamSeconds = 0.25;
	public const int FloorHits = 3, WallHits = 2;
	private const int Seed = 0x0DEAD;
	private const double BreakFade = 0.3;   // s
	// Variantes del golpe contra el suelo: de 40, las tres que menos resuenan en una nota (menos de 6 dB), para que no suenen a madera
	private static readonly int[] FloorVariants = { 18, 33, 39 };

	// Ruido del arrastre: frecuencia, Q y ganancia de cada banda. Anchas, para que no se oiga ninguna nota
	private static readonly double[] BandF = { 210, 430, 820, 1500, 2700 };
	private static readonly double[] BandQ = { 1.1, 1.4, 1.6, 1.5, 1.2 };
	private static readonly double[] BandG = { 1.5, 1.1, 0.8, 0.5, 0.28 };

	private static readonly object Lock = new();
	private static DestroyedSoundBank _shared;
	private static double _sharedRate;

	public float[] Break { get; private set; }
	public float[] Drag { get; private set; }
	public float[][] Floor { get; private set; }   // el aterrizaje fuerte…
	public int[] FloorLengths { get; private set; }
	public float[][] Wall { get; private set; }    // …y el golpe medio de la barrera
	public int[] WallLengths { get; private set; }

	private volatile bool _ready;
	public bool Ready => _ready;

	// El de esta frecuencia, que quizá aún se esté calculando (Ready)
	public static DestroyedSoundBank For(double sampleRate)
	{
		lock (Lock)
		{
			if (_shared != null && _sharedRate == sampleRate)
				return _shared;
			var bank = new DestroyedSoundBank();
			_shared = bank;
			_sharedRate = sampleRate;
			Task.Run(() =>
			{
				try
				{
					bank.Render(sampleRate);
				}
				catch (Exception e)
				{
					Console.Error.WriteLine($"[Audio] destroyed ship sounds failed: {e}");   // la caída irá sin ellos
				}
			});
			return bank;
		}
	}

	// Calculado aquí mismo (pruebas y WAV)
	public static DestroyedSoundBank Rendered(double sampleRate)
	{
		var bank = new DestroyedSoundBank();
		bank.Render(sampleRate);
		return bank;
	}

	private void Render(double fs)
	{
		var generator = new CollisionGenerator(fs);
		var buffer = new float[CollisionGenerator.Capacity(fs)];
		Floor = new float[FloorHits][];
		FloorLengths = new int[FloorHits];
		for (int i = 0; i < FloorHits; i++)
			Floor[i] = Copy(buffer, FloorLengths[i] = generator.RenderLanding(LandingSoundLevel.Strong, 0.65, 0.75, Seed + 11 * FloorVariants[i], buffer));
		Wall = new float[WallHits][];
		WallLengths = new int[WallHits];
		for (int i = 0; i < WallHits; i++)
			Wall[i] = Copy(buffer, WallLengths[i] = generator.Render(HitSoundKind.Barrier, HitSoundLevel.Medium, Seed + 101 + 11 * i, buffer));
		float[] barrier = Copy(buffer, generator.Render(HitSoundKind.Barrier, HitSoundLevel.Strong, Seed + 201, buffer));
		float[] cars = Copy(buffer, generator.Render(HitSoundKind.Ships, HitSoundLevel.Strong, Seed + 202, buffer, true));
		Break = RenderBreak(barrier, cars, fs);
		Drag = RenderDrag(fs);
		_ready = true;
	}

	private static float[] Copy(float[] from, int length) => from.AsSpan(0, length).ToArray();

	// El fuerte de la barrera y el choque de coches, encadenados y cada vez más graves, con un fondo grave corto
	private static float[] RenderBreak(float[] barrier, float[] cars, double fs)
	{
		var rng = new SynthRandom(Seed + 301);
		int n = (int)(fs * BreakSeconds);
		var x = new double[n];
		Mix(x, barrier, 0, 0.9, 0.82, fs);
		Mix(x, cars, 0.035, 0.8, 0.9, fs);
		Mix(x, cars, 0.16, 0.55, 0.74, fs);
		Mix(x, cars, 0.33, 0.38, 0.66, fs);
		Mix(x, barrier, 0.52, 0.22, 0.6, fs);
		var y = new float[n];
		double low = 0, low2 = 0;
		for (int i = 0; i < n; i++)
		{
			double t = i / fs;
			low += (rng.NextSigned() - low) * 0.012;
			low2 += (low - low2) * 0.03;
			double v = x[i] + low2 * 8 * Math.Min(1, t / 0.01) * Math.Exp(-t / 0.55)
				+ 0.26 * Math.Sin(2 * Math.PI * (30 * t + 18.0 / 7 * (1 - Math.Exp(-7 * t)))) * Math.Exp(-t / 0.4);
			y[i] = (float)(Math.Tanh(1.15 * v) * Math.Min(1, (n - 1 - i) / (fs * BreakFade)));
		}
		return y;
	}

	private static void Mix(double[] into, float[] source, double at, double gain, double rate, double fs)
	{
		int from = (int)(at * fs);
		for (int i = from; i < into.Length; i++)
		{
			double p = (i - from) * rate;
			int k = (int)p;
			if (k + 1 >= source.Length)
				break;
			into[i] += gain * (source[k] + (source[k + 1] - source[k]) * (p - k));
		}
	}

	// Ruido áspero a tirones, con el final fundido con el principio
	private static float[] RenderDrag(double fs)
	{
		var rng = new SynthRandom(Seed + 401);
		int n = (int)(fs * DragSeconds), seam = (int)(fs * SeamSeconds);
		var bands = new Biquad[BandF.Length];
		for (int b = 0; b < bands.Length; b++)
		{
			bands[b] = new Biquad();
			bands[b].Set(BiquadType.BandPass, BandF[b], BandQ[b], 0, fs);
		}
		var t = new double[n + seam];
		double grain = 0.6, grainTo = 0.6, jerk = 0.8, jerkTo = 0.8, nextGrain = 0, nextJerk = 0;
		for (int i = 0; i < t.Length; i++)
		{
			if (i >= nextGrain)
			{
				grainTo = 0.25 + 0.75 * rng.Next();
				nextGrain = i + fs * (0.012 + 0.03 * rng.Next());
			}
			if (i >= nextJerk)
			{
				jerkTo = rng.Next() < 0.22 ? 1.5 : 0.75;
				nextJerk = i + fs * (0.06 + 0.16 * rng.Next());
			}
			grain += (grainTo - grain) * 0.004;
			jerk += (jerkTo - jerk) * 0.0012;
			double w = rng.NextSigned(), y = 0;
			for (int b = 0; b < bands.Length; b++)
				y += BandG[b] * bands[b].Process(w);
			t[i] = Math.Tanh(y * grain * jerk * 2.4) * 0.7;
		}
		var loop = new float[n];
		for (int i = 0; i < n; i++)
		{
			double u = i < seam ? (double)i / seam : 1;
			loop[i] = (float)(u < 1 ? t[i] * Math.Sqrt(u) + t[n + i] * Math.Sqrt(1 - u) : t[i]);
		}
		return loop;
	}
}

// El motor de la nave destruida, que baja de vueltas a trompicones hasta ahogarse (spec docs/naves-13-destruccion.md, 9).
// Sustituye a todas las capas del motor (EngineSynth.EngineOff). Lógica pura.
public sealed class DyingEngineVoice
{
	public const double Seconds = 4.5;
	private const double Rise = 0.12, Level = 0.8;                    // s y volumen
	private const double StutterFrom = 0.35, StutterTo = 2.7;         // s
	private const double SecondVoice = 1.502, ToneGain = 0.10, AirGain = 0.55;

	private readonly double _sr;
	private readonly SynthRandom _rng;
	private readonly Biquad _low = new(), _air = new();
	private double _phase, _phase2, _level, _target, _tau, _next, _back;
	private double _t = Seconds;

	public DyingEngineVoice(double sampleRate, int seed)
	{
		_sr = sampleRate;
		_rng = new SynthRandom(seed);
	}

	public bool Active => _t < Seconds;

	public void Start()
	{
		_t = _phase = _phase2 = _level = _target = 0;
		_tau = 0.02;
		_next = StutterFrom;
		_back = double.MaxValue;
		_low.Clear();
		_air.Clear();
	}

	public void Stop() => _t = Seconds;

	// Hz de la primera voz a los t segundos
	public static double Pitch(double t) => t < 1.1 ? Glide(430, 150, t / 1.1) : Glide(150, 34, (t - 1.1) / 2.3);

	private static double Glide(double from, double to, double u) => from * Math.Pow(to / from, Math.Clamp(u, 0, 1));

	// Suma n muestras (un bloque de 128 o menos) × volume
	public void Mix(float[] output, int offset, int n, double volume)
	{
		if (!Active)
			return;
		double dt = n / _sr, before = _level;
		_t += dt;
		if (_t < StutterFrom)
			_level = Level * Math.Min(1, _t / Rise);
		else
		{
			if (_t >= StutterTo)
			{
				_target = 0;
				_tau = 0.25;
			}
			else if (_t >= _next)
			{
				_target = Beat(_next) * 0.12;
				_tau = 0.012;
				_back = _next + 0.05 + 0.05 * _rng.Next();
				_next += 0.16 + 0.3 * _rng.Next();
			}
			else if (_t >= _back)
			{
				_target = Beat(_back);
				_tau = 0.02;
				_back = double.MaxValue;
			}
			_level = SynthMath.Follow(_level, _target, _tau, dt);
		}
		double fade = Math.Min(1, (Seconds - _t) / 0.1);   // acaba en silencio
		if (fade < 1)
			_level = Math.Min(_level, Math.Max(0, fade) * 0.01);
		double f = Pitch(_t), step = f / _sr, step2 = f * SecondVoice / _sr, gain = (_level - before) / n;
		_low.Set(BiquadType.LowPass, Glide(1500, 160, _t / 3), 1.1, 0, _sr);
		_air.Set(BiquadType.BandPass, Glide(1500, 140, _t / 3.2), 1.3, 0, _sr);
		for (int i = 0; i < n; i++)
		{
			_phase += step;
			if (_phase >= 1)
				_phase -= 1;
			_phase2 += step2;
			if (_phase2 >= 1)
				_phase2 -= 1;
			double triangle = _phase < 0.25 ? 4 * _phase : _phase < 0.75 ? 2 - 4 * _phase : 4 * _phase - 4;
			double tone = _low.Process(triangle + Math.Sin(2 * Math.PI * _phase2));
			double y = ToneGain * tone + AirGain * _air.Process(_rng.NextSigned());
			output[offset + i] += (float)(y * (before + gain * (i + 1)) * volume);
		}
	}

	private static double Beat(double t) => Level * (1 - (t - StutterFrom) / 3.3);
}

// Todo lo que suena de una nave destruida menos el fuego, que es FireVoice (spec docs/naves-13-destruccion.md, 9): la rotura, los
// golpes de la caída, el arrastre, el motor que se muere y el metal enfriándose. Mono, con lo de fuera de la nave. Todo reservado
// al crearla. Lógica pura.
public sealed class DestroyedVoice
{
	public const int BlockSize = 128;
	public const double BreakVolume = 1.05;
	public const double HitVolumeFrom = 0.35, HitVolumeRange = 0.75, HitRateFrom = 0.72, HitRateRange = 0.3;
	public const double DragVolume = 0.95, DragFull = 26;                  // y m/s
	public const double DragSilent = 0.6;                                  // m/s
	public const double CreakFrom = 2, CreakPauseMin = 1.4, CreakPauseMax = 4.6;   // s
	public const double FireFrom = 0.24, FireTo = 0.59, FireRise = 3, NoticeFire = 0.75;
	private const double FullDistance = 13;                                // m
	private const int Hits = 6;                                            // golpes sonando a la vez

	private readonly double _sr;
	private readonly DestroyedSoundBank _bank;
	private readonly SynthRandom _rng;
	private readonly LandingVoice _break, _creak;
	private readonly LandingVoice[] _hits = new LandingVoice[Hits];
	private readonly DyingEngineVoice _engine;
	private readonly Biquad _dragLow = new();
	private double _speed, _stopped, _distance = 1, _events = 1;   // _events: el de la rotura y los golpes
	private double _dragGain, _dragRate = 0.62, _dragPosition, _creakWait;
	private int _nextHit;
	private bool _broken;

	public DestroyedVoice(double sampleRate, int seed, DestroyedSoundBank bank)
	{
		_sr = sampleRate;
		_bank = bank;
		_rng = new SynthRandom(seed);
		_break = new LandingVoice(sampleRate);
		_creak = new LandingVoice(sampleRate);
		for (int i = 0; i < Hits; i++)
			_hits[i] = new LandingVoice(sampleRate);
		_engine = new DyingEngineVoice(sampleRate, seed ^ 0x51F3);
		_creakWait = NextCreak();
	}

	public double DragGain => _dragGain;
	public int CreaksOut { get; private set; }
	public int HitsOut { get; private set; }

	// Lo que se oye a distance m de la cámara
	public static double DistanceGain(double distance) => FullDistance / Math.Max(FullDistance, distance);

	// Volumen del fuego de la chatarra a los time segundos del golpe; notice: con el aviso puesto
	public static double FireVolume(double time, bool notice) =>
		(FireFrom + (FireTo - FireFrom) * Math.Clamp(time / FireRise, 0, 1)) * (notice ? NoticeFire : 1);

	// La nave se acaba de romper
	public void Break(EngineRecipe recipe)
	{
		_broken = true;
		_engine.Start();
		if (_bank.Ready)
			_break.Play(_bank.Break, _bank.Break.Length, BreakVolume * recipe.BreakVolume * _events);
	}

	// Un golpe de la caída, contra el suelo o un muro, con su fuerza (0–1)
	public void Hit(bool wall, double strength, EngineRecipe recipe)
	{
		if (!_bank.Ready)
			return;
		float[][] buffers = wall ? _bank.Wall : _bank.Floor;
		int k = Math.Min(buffers.Length - 1, (int)(_rng.Next() * buffers.Length));
		_hits[_nextHit].Play(buffers[k], buffers[k].Length, (HitVolumeFrom + HitVolumeRange * strength) * recipe.FallVolume * _events,
			HitRateFrom + HitRateRange * _rng.Next());
		_nextHit = (_nextHit + 1) % Hits;
		HitsOut++;
	}

	// Cada paso: m/s de arrastre, s que lleva parada y m a la cámara
	public void Set(double dragSpeed, double stopped, double distance)
	{
		_speed = dragSpeed;
		_stopped = stopped;
		_distance = _events = DistanceGain(distance);
	}

	// La de un rival: de lejos la baja su reproductor 3D. steady: volumen de lo que dura (arrastre, motor y metal), × el de la
	// receta; la rotura y los golpes, enteros
	public void SetRival(double dragSpeed, double stopped, double steady)
	{
		_speed = dragSpeed;
		_stopped = stopped;
		_distance = steady;
		_events = 1;
	}

	// Callada desde ya (F10)
	public void Reset()
	{
		_broken = false;
		Silence();
		_speed = _stopped = 0;
	}

	// Corta lo que suena; sigue rota (un rival demasiado lejos)
	public void Silence()
	{
		_break.Stop();
		_creak.Stop();
		for (int i = 0; i < Hits; i++)
			_hits[i].Stop();
		_engine.Stop();
		_dragGain = 0;
	}

	// output[offset..offset+frames), con la voz o a ceros. Devuelve si ha sonado algo
	public bool Mix(float[] output, int offset, int frames, EngineRecipe recipe)
	{
		if (!_broken)
			return false;
		Array.Clear(output, offset, frames);
		for (int done = 0; done < frames; done += BlockSize)
			Block(output, offset + done, Math.Min(BlockSize, frames - done), recipe);
		return true;
	}

	private void Block(float[] output, int offset, int n, EngineRecipe recipe)
	{
		double dt = n / _sr;
		_engine.Mix(output, offset, n, recipe.DyingEngineVolume * _distance);
		if (!_bank.Ready)
			return;
		Creak(dt, recipe);
		OneShot(_break, output, offset, n);
		OneShot(_creak, output, offset, n);
		for (int i = 0; i < Hits; i++)
			OneShot(_hits[i], output, offset, n);
		Drag(output, offset, n, dt, recipe);
	}

	private static void OneShot(LandingVoice voice, float[] output, int offset, int n)
	{
		if (!voice.Active)
			return;
		for (int i = 0; i < n; i++)
			output[offset + i] += (float)voice.Sample();
	}

	private void Drag(float[] output, int offset, int n, double dt, EngineRecipe recipe)
	{
		double target = _speed > DragSilent ? Math.Min(1, _speed / DragFull) * DragVolume * recipe.DragVolume * _distance : 0;
		double before = _dragGain;
		_dragGain = SynthMath.Follow(before, target, 0.03, dt);
		if (target <= 0 && _dragGain < 1e-4)
		{
			_dragGain = 0;
			if (before <= 0)
				return;
		}
		_dragRate = SynthMath.Follow(_dragRate, 0.62 + 0.5 * Math.Min(1, _speed / 70), 0.05, dt);
		_dragLow.Set(BiquadType.LowPass, 700 + 5200 * Math.Min(1, _speed / 45), 1.06, 0, _sr);
		float[] loop = _bank.Drag;
		double step = (_dragGain - before) / n;
		for (int i = 0; i < n; i++)
		{
			int k = (int)_dragPosition;
			double a = loop[k], b = loop[k + 1 < loop.Length ? k + 1 : 0];
			output[offset + i] += (float)(_dragLow.Process(a + (b - a) * (_dragPosition - k)) * (before + step * (i + 1)));
			_dragPosition += _dragRate;
			if (_dragPosition >= loop.Length)
				_dragPosition -= loop.Length;
		}
	}

	// Metal enfriándose: un golpe sordo muy bajo de vez en cuando
	private void Creak(double dt, EngineRecipe recipe)
	{
		if (_stopped < CreakFrom)
			return;
		_creakWait -= dt;
		if (_creakWait > 0)
			return;
		_creakWait += NextCreak();
		float[] buffer = _bank.Floor[Math.Min(DestroyedSoundBank.FloorHits - 1, (int)(_rng.Next() * DestroyedSoundBank.FloorHits))];
		_creak.Play(buffer, buffer.Length, (0.05 + 0.07 * _rng.Next()) * recipe.CoolingVolume * _distance, 0.45 + 0.35 * _rng.Next());
		CreaksOut++;
	}

	private double NextCreak() => CreakPauseMin + (CreakPauseMax - CreakPauseMin) * _rng.Next();
}
