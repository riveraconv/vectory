using System;

namespace Vectory.Audio;

// Tipo de roce que suena (spec docs/sonido-8-choques.md, 4.2): contra la barrera, de lado con otra nave o por detrás
public enum ScrapeSoundKind
{
	None,
	Barrier,
	Side,
	Rear
}

// Roce continuo de una nave (spec docs/sonido-8-choques.md, 4): la ScrapeVoice de la maqueta designs/sonido-choques.html
// casi línea a línea, con RT.wall[0], RT.side[0] y RT.rear y el apagado de la duración × 2 (τ 0,119 s). Se calcula bloque a
// bloque (Mix, como process de la maqueta): rascado con agarrones y vibración grave (por detrás, vibración más grave y un
// cuerpo, sin rascado), granos de un grupo fijo de 12 y, salvo por detrás, chispas de soldadura en continuo. Start lanza el
// clic de entrada (y, si estaba callada, reinicia filtros y estado); SetType cambia de tipo sonando, sin clic, con G
// suavizado unos 10 ms; Stop apaga sin cortar; Silence calla al momento (recolocación, F10). Salida
// 0,87·tanh(1,3·G·env·y)/tanh(1,3). Una por nave y canal, nunca destruida. Sin basura. Lógica pura.
public sealed class ScrapeVoice
{
	public const double ReleaseSeconds = 0.035 * (1 + 2.4 * (2 - 1));   // 0,119 s: rel de la maqueta con len 2
	public const double DefaultWallG = 0.42, DefaultSideG = 0.32, DefaultRearG = 0.85;
	private const int Grains = 12;
	private const double GainSmoothSeconds = 0.0033;   // G llega al nuevo valor en unos 10 ms al cambiar de tipo

	// Los valores de un tipo (RT de la maqueta)
	private sealed class Params
	{
		public bool Rear;
		public double G, Hp, Lp, Sc, Rum, Gr, GrLo, GrHi, GAmp, Dens, Fizz, Pops, Spk, TickF, TickAmp;
		public double Rlp, Body, Bf;
		public double Slip = 45, SlipLo = 0.35;
	}

	private static readonly Params Wall = new()
	{
		G = DefaultWallG, Hp = 600, Lp = 3840, Sc = 0.85, Rum = 1.5, Gr = 70, GrLo = 840, GrHi = 3360, GAmp = 0.35,
		Dens = 900, Fizz = 0.45, Pops = 10, Spk = 2.4, TickF = 2400, TickAmp = 0.35
	};
	private static readonly Params Side = new()
	{
		G = DefaultSideG, Hp = 600, Lp = 3400, Sc = 0.7, Rum = 1.2, Gr = 40, GrLo = 840, GrHi = 3000, GAmp = 0.3,
		Dens = 600, Fizz = 0.35, Pops = 6, Spk = 1.6, TickF = 2000, TickAmp = 0.3
	};
	private static readonly Params RearP = new()
	{
		Rear = true, G = DefaultRearG, Rum = 1.8, Rlp = 240, Body = 1.5, Bf = 150, Gr = 6, GrLo = 250, GrHi = 380, GAmp = 0.45,
		Slip = 14, SlipLo = 0.55, TickF = 400, TickAmp = 0.3
	};

	private struct Grain
	{
		public int T, L;
		public double Dur, Amp;
		public bool Live;
	}

	private readonly double _fs;
	private readonly SynthRandom _rng = new(1);
	private readonly Biquad _hp = new(), _lp = new(), _r1 = new(), _r2 = new(), _body = new();
	private readonly Biquad _fz = new(), _h1 = new(), _h2 = new(), _l1 = new();
	private readonly Biquad[] _grainF = new Biquad[Grains];
	private readonly Grain[] _grains = new Grain[Grains];
	private readonly double _aA, _aR, _sm, _fsm, _aG;
	private Params _p;
	private bool _on;
	private double _g, _gain, _gainTarget;
	private double _m = 1, _mt = 1, _fl = 1, _ft = 1, _carry, _popA;
	private int _j, _next, _fnext, _popI, _popL;

	// G de cada tipo (Inspector); los demás valores son los de la maqueta
	public double WallG = DefaultWallG, SideG = DefaultSideG, RearG = DefaultRearG;

	public ScrapeVoice(double sampleRate)
	{
		_fs = sampleRate;
		for (int i = 0; i < Grains; i++)
			_grainF[i] = new Biquad();
		_aA = 1 - Math.Exp(-1 / (sampleRate * 0.005));
		_aR = 1 - Math.Exp(-1 / (sampleRate * ReleaseSeconds));
		_sm = 1 - Math.Exp(-1 / (sampleRate * 0.004));
		_fsm = 1 - Math.Exp(-1 / (sampleRate * 0.006));
		_aG = 1 - Math.Exp(-1 / (sampleRate * GainSmoothSeconds));
	}

	public bool On => _on;
	public bool Active => _p != null && (_on || _g >= 1e-5);   // suena (o se está apagando)
	public double Envelope => _g;
	public ScrapeSoundKind Kind { get; private set; }
	public long SparkSamples { get; private set; }   // muestras con chispas calculadas (por detrás no hay), para las pruebas
	public int LiveGrains
	{
		get
		{
			int c = 0;
			for (int i = 0; i < Grains; i++)
				if (_grains[i].Live)
					c++;
			return c;
		}
	}

	private static Params For(ScrapeSoundKind kind) => kind == ScrapeSoundKind.Rear ? RearP : kind == ScrapeSoundKind.Side ? Side : Wall;

	private double GOf(ScrapeSoundKind kind) => kind == ScrapeSoundKind.Rear ? RearG : kind == ScrapeSoundKind.Side ? SideG : WallG;

	// Empieza un roce de ese tipo con su semilla: si estaba callada, reinicia filtros y estado; lanza el clic de entrada
	public void Start(ScrapeSoundKind kind, int seed)
	{
		if (kind == ScrapeSoundKind.None)
			return;
		bool silent = _g < 1e-3;
		if (silent)
		{
			_hp.Clear();
			_lp.Clear();
			_r1.Clear();
			_r2.Clear();
			_body.Clear();
			_fz.Clear();
			_h1.Clear();
			_h2.Clear();
			_l1.Clear();
			for (int i = 0; i < Grains; i++)
				_grains[i].Live = false;
			_m = _mt = 1;
			_j = _next = _fnext = 0;
			_carry = 0;
			_popI = _popL = 0;
		}
		_rng.Reseed(seed);
		Configure(kind);
		if (silent || _p == null)
			_gain = _gainTarget;
		_on = true;
		Spawn(_p.TickF, 4, 0.004, _p.TickAmp);
	}

	// Otro tipo con la voz sonando (4.3): otros filtros y valores, sin apagar ni clic; G llega al nuevo en unos 10 ms
	public void SetType(ScrapeSoundKind kind)
	{
		if (kind == ScrapeSoundKind.None || kind == Kind || _p == null)
			return;
		Configure(kind);
	}

	// Apaga sin cortar (τ 0,119 s)
	public void Stop()
	{
		_on = false;
	}

	// Calla al momento, sin sonido (recolocación, F10, salir)
	public void Silence()
	{
		_on = false;
		_g = 0;
		for (int i = 0; i < Grains; i++)
			_grains[i].Live = false;
	}

	private void Configure(ScrapeSoundKind kind)
	{
		Params p = For(kind);
		Kind = kind;
		_p = p;
		_gainTarget = GOf(kind);
		double fs = _fs;
		if (p.Rear)
		{
			_r1.Set(BiquadType.LowPass, p.Rlp, 0.7, 0, fs);
			_r2.Set(BiquadType.LowPass, p.Rlp, 0.7, 0, fs);
			_body.Set(BiquadType.BandPass, p.Bf, 1.2, 0, fs);
		}
		else
		{
			_hp.Set(BiquadType.HighPass, p.Hp, 0.7, 0, fs);
			_lp.Set(BiquadType.LowPass, Math.Min(6500, p.Lp), 0.7, 0, fs);
			_r1.Set(BiquadType.LowPass, 384, 0.7, 0, fs);
			_r2.Set(BiquadType.LowPass, 384, 0.7, 0, fs);
			_fz.Set(BiquadType.BandPass, 5000, 0.6, 0, fs);
			_h1.Set(BiquadType.HighPass, 2600, 0.7, 0, fs);
			_h2.Set(BiquadType.HighPass, 2600, 0.7, 0, fs);
			_l1.Set(BiquadType.LowPass, 7000, 0.7, 0, fs);
		}
	}

	// Un grano del grupo; si están todos ocupados, no sale
	private void Spawn(double f, double q, double dur, double amp)
	{
		for (int i = 0; i < Grains; i++)
		{
			if (_grains[i].Live)
				continue;
			_grainF[i].Clear();
			_grainF[i].Set(BiquadType.BandPass, f, q, 0, _fs);
			_grains[i] = new Grain { T = 0, L = (int)Math.Floor(_fs * dur * 3), Dur = dur, Amp = amp, Live = true };
			return;
		}
	}

	private double R() => _rng.Next();
	private double Noise() => _rng.Next() * 2 - 1;
	private double Rr(double x, double y) => x + (y - x) * _rng.Next();

	// Escribe en output[offset..offset+n) un bloque del roce (process de la maqueta); callada, ceros y no gasta aleatorios
	public void Mix(float[] output, int offset, int n)
	{
		Params p = _p;
		if (p == null || (!_on && _g < 1e-5))
		{
			Array.Clear(output, offset, n);
			_g = 0;
			return;
		}
		double fs = _fs, k = Math.Tanh(1.3);
		_gainTarget = GOf(Kind);   // por si el Inspector lo ha cambiado
		for (int i = 0; i < n; i++)
		{
			_g += ((_on ? 1 : 0) - _g) * (_on ? _aA : _aR);
			if (_gain != _gainTarget)
				_gain += (_gainTarget - _gain) * _aG;
			if (_j >= _next)
			{
				_mt = Rr(p.SlipLo, 1);
				_next = _j + (int)Math.Floor(fs / p.Slip * Rr(0.5, 1.5));
			}
			_m += (_mt - _m) * _sm;
			double y;
			if (p.Rear)
			{
				double rumble = p.Rum * 0.9 * _r2.Process(_r1.Process(Noise()));
				y = _m * (rumble + p.Body * _body.Process(Noise()));
			}
			else
			{
				double rasp = p.Sc * 0.55 * _lp.Process(_hp.Process(Noise()));
				y = _m * (rasp + p.Rum * 0.9 * _r2.Process(_r1.Process(Noise())));
			}
			if (R() < p.Gr / fs)
			{
				double f = Rr(p.GrLo, p.GrHi), q = Rr(1.5, 3), dur = Rr(0.003, 0.012), amp = p.GAmp * Rr(0.4, 1);
				Spawn(f, q, dur, amp);
			}
			for (int gi = 0; gi < Grains; gi++)
			{
				ref Grain gr = ref _grains[gi];
				if (!gr.Live)
					continue;
				double t = gr.T / fs;
				y += 2 * gr.Amp * _grainF[gi].Process(Noise()) * Math.Min(1, t / 0.0005) * Math.Exp(-t / (gr.Dur * 0.5));
				if (++gr.T >= gr.L)
					gr.Live = false;
			}
			if (!p.Rear)
			{
				SparkSamples++;
				if (_j >= _fnext)
				{
					_ft = Rr(0.3, 1);
					_fnext = _j + (int)Math.Floor(fs / 45 * Rr(0.5, 1.5));
				}
				_fl += (_ft - _fl) * _fsm;
				double s = _carry;
				_carry = 0;
				if (R() < p.Dens / fs)
				{
					double a = -Math.Log(1 - R() + 1e-9) * 0.27;
					a *= R() < 0.5 ? -1 : 1;
					s += a;
					_carry = -a * 0.6;
				}
				if (_popI >= _popL && R() < p.Pops / fs)
				{
					_popL = (int)Math.Floor(fs * Rr(0.001, 0.003));
					_popA = Rr(0.25, 0.5);
					_popI = 0;
				}
				if (_popI < _popL)
				{
					s += Noise() * _popA * Math.Exp(-_popI / (_popL * 0.3));
					_popI++;
				}
				s += p.Fizz * 0.07 * _fl * _fz.Process(Noise());
				y += p.Spk * _l1.Process(_h2.Process(_h1.Process(s)));
			}
			double x = _gain * _g * y;
			output[offset + i] = (float)(0.87 * Math.Tanh(1.3 * x) / k);
			_j++;
		}
	}
}
