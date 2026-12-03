using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Petardeo «pujj» (spec docs/sonido-3-motores-naves.md, 6.1; crack de la maqueta designs/sonido-motores-naves.html):
// «puj» de ruido marrón en un paso bajo que se cierra de 700–1100 Hz a 220 Hz en 0,18 s, y «jj» de ruido blanco en una
// banda de 900–1200 Hz. Grupo fijo de 6 voces: si llega un golpe mientras suena otro, suenan los dos; si no hay hueco, se
// recicla la más vieja. Envolventes muestra a muestra; filtros por bloque. Cada voz con sus ruidos. Sin basura. Lógica pura.
public sealed class PujjVoices
{
	public const int Max = 6;
	private const double Life = 0.7;
	private const double Floor = 220;   // Hz, × el tono del golpe
	private const double Sweep = 0.18;

	private readonly double _sr;
	private readonly SynthRandom _pick;
	private readonly SynthRandom[] _white = new SynthRandom[Max], _brown = new SynthRandom[Max];
	private readonly Biquad[] _lp = new Biquad[Max], _bp = new Biquad[Max];
	private readonly bool[] _on = new bool[Max];
	private readonly double[] _t = new double[Max], _amp = new double[Max], _f0 = new double[Max], _floor = new double[Max],
		_br = new double[Max];

	// seed: los sorteos de cada golpe, iguales en los dos canales; noiseSeed: sus ruidos, distintos en cada canal
	public PujjVoices(double sampleRate, int seed, int noiseSeed)
	{
		_sr = sampleRate;
		_pick = new SynthRandom(seed * 92821 + 1);
		for (int i = 0; i < Max; i++)
		{
			_white[i] = new SynthRandom(noiseSeed * 92821 + 10 + i);
			_brown[i] = new SynthRandom(noiseSeed * 92821 + 20 + i);
			_lp[i] = new Biquad();
			_bp[i] = new Biquad();
		}
	}

	public int Active
	{
		get
		{
			int n = 0;
			for (int i = 0; i < Max; i++)
				if (_on[i])
					n++;
			return n;
		}
	}

	// Un golpe con su amp (6.1: a · 0,7 · lv; el del golpe al retomar, 0,7 · 1,6 · kv), su brillo (1, o 1,3 en ese pop; solo
	// las frecuencias de inicio) y su tono (× todas las frecuencias)
	public void Trigger(double amp, double bright, double pitch = 1)
	{
		int slot = 0;
		for (int i = 0; i < Max; i++)
		{
			if (!_on[i])
			{
				slot = i;
				break;
			}
			if (_t[i] > _t[slot])
				slot = i;
		}
		_on[slot] = true;
		_t[slot] = 0;
		_amp[slot] = amp;
		_f0[slot] = (700 + 400 * _pick.Next()) * bright * pitch;
		_floor[slot] = Floor * pitch;
		_lp[slot].Clear();
		_bp[slot].Clear();
		_bp[slot].Set(BiquadType.BandPass, (900 + 300 * _pick.Next()) * bright * pitch, 0.8, 0, _sr);
	}

	public void Clear()
	{
		Array.Clear(_on);
	}

	// Una vez por bloque: el paso bajo del «puj», en exponencial hasta 220 Hz (× el tono)
	public void Block(int n)
	{
		for (int i = 0; i < Max; i++)
		{
			if (!_on[i])
				continue;
			if (_t[i] >= Life)
			{
				_on[i] = false;
				continue;
			}
			double k = Math.Min(1, (_t[i] + 0.5 * n / _sr) / Sweep);
			_lp[i].Set(BiquadType.LowPass, _f0[i] * Math.Pow(_floor[i] / _f0[i], k), 1.11, 0, _sr);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample()
	{
		double x = 0, dt = 1 / _sr;
		for (int i = 0; i < Max; i++)
		{
			if (!_on[i])
				continue;
			double t = _t[i], a = _amp[i];
			// Puj: 0 → 1,5·amp en 8 ms; desde 20 ms, hacia 0 con τ 0,075 s
			double gP = t < 0.008 ? 1.5 * a * t / 0.008 : t < 0.02 ? 1.5 * a : 1.5 * a * Math.Exp(-(t - 0.02) / 0.075);
			// Jj: 0 → 0,35·amp en 15 ms; desde 30 ms, hacia 0 con τ 0,1 s
			double gJ = t < 0.015 ? 0.35 * a * t / 0.015 : t < 0.03 ? 0.35 * a : 0.35 * a * Math.Exp(-(t - 0.03) / 0.1);
			_br[i] = (_br[i] + 0.02 * _brown[i].NextSigned()) / 1.02;
			x += _lp[i].Process(_br[i] * 3.5) * gP + _bp[i].Process(0.5 * _white[i].NextSigned()) * gJ;
			_t[i] = t + dt;
		}
		return x;
	}
}

// Válvula de descarga (6.3; bov de la maqueta): aire agudo en una banda que baja, con campana, que aletea (tu-tu-tu) y se
// frena; en BLADE y HAMMER, con un «pssh» inicial. Grupo de 2 voces (una suelta de gas puede llegar antes de que acabe
// la anterior); se recicla la más vieja. Aleteo y envolventes muestra a muestra; banda y ritmo por bloque. Lógica pura.
public sealed class ValveVoices
{
	public const int Max = 2;

	private readonly double _sr;
	private readonly SynthRandom[] _air = new SynthRandom[Max], _pssh = new SynthRandom[Max];
	private readonly Biquad[] _hp = new Biquad[Max], _bp = new Biquad[Max], _pk = new Biquad[Max], _sm = new Biquad[Max],
		_psshHP = new Biquad[Max];
	private readonly ShipValve[] _cfg = new ShipValve[Max];
	private readonly bool[] _on = new bool[Max];
	private readonly double[] _t = new double[Max], _vol = new double[Max], _ph = new double[Max], _rate = new double[Max];

	public ValveVoices(double sampleRate, int seed)
	{
		_sr = sampleRate;
		for (int i = 0; i < Max; i++)
		{
			_air[i] = new SynthRandom(seed * 37199 + 1 + i);
			_pssh[i] = new SynthRandom(seed * 37199 + 11 + i);
			_hp[i] = new Biquad();
			_bp[i] = new Biquad();
			_pk[i] = new Biquad();
			_sm[i] = new Biquad();
			_psshHP[i] = new Biquad();
		}
	}

	public int Active => (_on[0] ? 1 : 0) + (_on[1] ? 1 : 0);

	// La válvula de la nave, con vol = ov · (0,4 + 0,6·u)
	public void Trigger(ShipValve c, double vol)
	{
		int slot = !_on[0] ? 0 : !_on[1] ? 1 : _t[0] >= _t[1] ? 0 : 1;
		_on[slot] = true;
		_cfg[slot] = c;
		_t[slot] = 0;
		_vol[slot] = vol;
		_ph[slot] = 0;
		_hp[slot].Clear();
		_bp[slot].Clear();
		_pk[slot].Clear();
		_sm[slot].Clear();
		_psshHP[slot].Clear();
		_hp[slot].Set(BiquadType.HighPass, 1600, 1.08, 0, _sr);
		_pk[slot].Set(BiquadType.Peaking, c.Pk, 3, 6, _sr);
		_sm[slot].Set(BiquadType.LowPass, c.Sm, 1.08, 0, _sr);
		_psshHP[slot].Set(BiquadType.HighPass, 3000, 1.08, 0, _sr);
	}

	public void Clear()
	{
		_on[0] = _on[1] = false;
	}

	// Una vez por bloque: banda de F0 a F0·F1k y aleteo de R0 a R1, en exponencial durante D; se quita a los 2,2·D
	public void Block(int n)
	{
		for (int i = 0; i < Max; i++)
		{
			if (!_on[i])
				continue;
			ShipValve c = _cfg[i];
			if (_t[i] >= 2.2 * c.D)
			{
				_on[i] = false;
				continue;
			}
			double k = Math.Min(1, (_t[i] + 0.5 * n / _sr) / c.D);
			_bp[i].Set(BiquadType.BandPass, c.F0 * Math.Pow(c.F1k, k), c.Q, 0, _sr);
			_rate[i] = c.R0 * Math.Pow(c.R1 / c.R0, k);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample()
	{
		double x = 0, dt = 1 / _sr;
		for (int i = 0; i < Max; i++)
		{
			if (!_on[i])
				continue;
			ShipValve c = _cfg[i];
			double t = _t[i], vol = _vol[i];
			// Aleteo: 0,5 + 0,5 · pasobajo(onda de ±1); la sierra sube y, como en Web Audio, empieza en 0
			double ph = _ph[i] + _rate[i] * dt;
			if (ph >= 1)
				ph -= 1;
			_ph[i] = ph;
			double osc = c.Square ? (ph < 0.5 ? 1 : -1) : 2 * (ph < 0.5 ? ph + 0.5 : ph - 0.5) - 1;
			double am = 0.5 + 0.5 * _sm[i].Process(osc);
			// Envolvente: 0 → 1,4·vol en 15 ms; desde 50 ms, hacia 0 con τ D/3
			double env = t < 0.015 ? 1.4 * vol * t / 0.015 : t < 0.05 ? 1.4 * vol : 1.4 * vol * Math.Exp(-(t - 0.05) / (c.D / 3));
			double air = _pk[i].Process(_bp[i].Process(_hp[i].Process(0.5 * _air[i].NextSigned())));
			x += air * am * env;
			// Pssh: pssh·0,9·vol al empezar; desde 10 ms, hacia 0 con τ 0,06 s (se quita a los 0,5 s)
			if (c.Pssh > 0 && t < 0.5)
			{
				double g = c.Pssh * 0.9 * vol * (t < 0.01 ? 1 : Math.Exp(-(t - 0.01) / 0.06));
				x += _psshHP[i].Process(0.5 * _pssh[i].NextSigned()) * g;
			}
			_t[i] = t + dt;
		}
		return x;
	}
}

// Golpe al retomar el gas (7.2; kick de la maqueta): una copia del núcleo de la nave, sin bamboleo, que empieza una
// octava por debajo y sube de tono (woo), con un boo-boo de volumen que se acelera hasta fundirse en un tono continuo,
// crece hasta el pico en tp = 0,8·d y se difumina hacia la nota del núcleo (un poco más arriba: KickEnd). Una sola voz:
// si salta otro golpe, empieza de nuevo. Cut lo corta (τ 15 ms, se quita a los 0,1 s). Desde tp, su final entra en un eco
// agudo (sonido-4, 3.3: paso alto 1800 Hz, retardo 0,13 s, realimentación 0,42) que se apaga solo; y mientras suena, Duck
// aparta el núcleo 2 (3.4). Tono, filtro, ritmo y Duck por bloque; volumen, boo-boo y eco por muestra. El pop del pico no
// lo decide aquí: lo emite GasKick. Sin basura. Lógica pura.
public sealed class KickVoice
{
	private const double FilterQ = 1.14;   // 1,1 dB de Web Audio
	private const double FilterStart = 900, FilterPeak = 4500;
	private const double EchoHighPass = 1800, EchoQ = 1.08;   // 0,7 dB de Web Audio
	private const double EchoDelay = 0.13, EchoFeedback = 0.42, EchoTail = 1.5;
	private const double DuckIn = 0.03, DuckCut = 0.08;   // s: τ al apartarse y al volver tras un corte

	private readonly double _sr;
	private readonly int _seed;
	private BlowCore _core;
	private readonly Biquad _lp = new();

	// Eco: un búfer fijo de 0,5 s; se usan sus primeras EchoDelay·sr muestras como anillo
	private readonly double[] _echo;
	private readonly int _echoLength;
	private readonly Biquad _echoHP = new();
	private int _echoPos;
	private long _echoLeft;   // muestras que le quedan al eco
	private double _echoSend;

	private bool _cutting;
	private double _t, _d, _fade, _tp, _end, _cutT;
	private double _r0, _r1, _rateEnd, _cutoffEnd, _amp, _from, _boo, _acc;
	private double _rate, _cutoff, _lfoRate, _lfoPh, _lg0, _lg1;
	private double _duckAmount, _duckTarget = 1, _duckTau = DuckIn;
	private int _n;

	public KickVoice(ShipCore core, double sampleRate, int seed)
	{
		_sr = sampleRate;
		_seed = seed;
		_core = new BlowCore(core, sampleRate, seed * 6151 + 3);
		_echo = new double[(int)Math.Ceiling(0.5 * sampleRate)];
		_echoLength = Math.Min(_echo.Length, (int)Math.Round(EchoDelay * sampleRate));
		_echoHP.Set(BiquadType.HighPass, EchoHighPass, EchoQ, 0, sampleRate);
	}

	public bool Active { get; private set; }
	public bool Cutting => _cutting;
	public double Time => _t;
	public double Peak => _tp;      // s desde el disparo
	public double Duration => _d;
	public double Fade => _fade;
	public double Rate => _rate;    // factor de tono actual
	public double Amplitude => _amp;   // pico del golpe: KickPeak · kv
	public double Pitch { get; private set; } = 1;   // lo que multiplica su tono en este bloque (el Doppler de un rival)
	public double Duck { get; private set; } = 1;   // lo que multiplica el núcleo 2: 1 − KickDuck durante el golpe
	public bool EchoActive => _echoLeft > 0;

	// Otra nave (F10): solo entre golpes
	public void SetCore(ShipCore core)
	{
		_core = new BlowCore(core, _sr, _seed * 6151 + 3);
		Active = false;
	}

	// Empieza un golpe: rate y cutoff, el tono y el filtro del núcleo ahora; dur y pitch, 1 (o × 1,5 con el boost). La cola
	// del eco del golpe anterior sigue apagándose (en la maqueta cada golpe tiene su eco, y los dos se suman)
	public void Start(double rate, double cutoff, double dur, double pitch, GasBrakeSettings s)
	{
		Active = true;
		_cutting = false;
		_t = 0;
		_d = s.KickDuration * dur;
		_fade = s.KickFade * dur;
		_tp = 0.8 * _d;
		_end = _tp + 5 * _fade;
		_r0 = rate * s.KickLow * pitch;
		_r1 = _r0 * (1 + s.KickRev);
		_rateEnd = rate * (1 + s.KickEnd);
		_cutoffEnd = cutoff;
		_amp = s.KickPeak * s.KickVolume;
		_from = s.KickFrom;
		_boo = s.KickBoo;
		_acc = s.KickAccel;
		_rate = _r0;
		_cutoff = FilterStart;
		_lfoRate = _boo;
		_lfoPh = 0;
		_lp.Clear();
		_echoSend = 0.9 * s.KickEcho;
		if (_echoSend > 0)
			_echoLeft = Math.Max(_echoLeft, (long)((_end + EchoTail) * _sr));
		_duckAmount = s.KickDuck;
		_duckTarget = 1 - _duckAmount;
		_duckTau = DuckIn;
	}

	// Soltar el gas mientras suena (7.3): el núcleo 2 vuelve (τ 0,08); lo que ya esté en el eco se apaga solo
	public void Cut()
	{
		if (!Active || _cutting)
			return;
		_cutting = true;
		_cutT = _t;
		_duckTarget = 1;
		_duckTau = DuckCut;
	}

	// Recolocación (sonido-4, 6): sin golpe, eco vacío y el núcleo 2 sin apartar
	public void Stop()
	{
		Active = false;
		_cutting = false;
		Array.Clear(_echo);
		_echoHP.Clear();
		_echoPos = 0;
		_echoLeft = 0;
		Duck = 1;
		_duckTarget = 1;
		_duckTau = DuckIn;
	}

	private double Lg(double t)
	{
		if (t < 0.55 * _d)
			return 0.5;
		if (t < _tp)
			return 0.5 + (0.12 - 0.5) * (t - 0.55 * _d) / (_tp - 0.55 * _d);
		return 0.12 * Math.Exp(-(t - _tp) / (0.6 * _fade));
	}

	// Una vez por bloque de n muestras. pitch: lo que multiplica su tono en este bloque (el desafinado y el Doppler de un
	// rival, sonido-5, 4.4); tu nave, 1
	public void Block(int n, double pitch = 1)
	{
		Pitch = pitch;
		_n = n;
		double dt = n / _sr;
		// El núcleo 2 espera (3.4): apartado desde el disparo; desde tp + 0,5·fade vuelve (τ 0,8·fade)
		if (Active && !_cutting && _t >= _tp + 0.5 * _fade)
		{
			_duckTarget = 1;
			_duckTau = 0.8 * _fade;
		}
		Duck = SynthMath.Follow(Duck, _duckTarget, _duckTau, dt);
		if (!Active)
			return;
		if (_cutting ? _t >= _cutT + 0.1 : _t >= _end)
		{
			Active = false;
			return;
		}
		double t = _t + 0.5 * dt;
		// Tono: r0 al momento; desde 10 ms hacia r1 (τ d/2,2); desde tp hacia la nota final (τ 0,7·fade)
		if (t < 0.01)
			_rate = _r0;
		else if (t < _tp)
			_rate = SynthMath.Follow(_rate, _r1, _d / 2.2, dt);
		else
			_rate = SynthMath.Follow(_rate, _rateEnd, 0.7 * _fade, dt);
		_core.SetRate(_rate * pitch, 0);
		// Filtro: de 900 a 4500 Hz en exponencial hasta tp; luego hacia el del núcleo (τ 0,8·fade)
		_cutoff = t < _tp ? FilterStart * Math.Pow(FilterPeak / FilterStart, t / _tp)
			: SynthMath.Follow(_cutoff, _cutoffEnd, 0.8 * _fade, dt);
		_lp.Set(BiquadType.LowPass, _cutoff, FilterQ, 0, _sr);
		// Boo-boo: 7 Hz → 11,2 Hz a 0,5·d → 7·acc en tp, en exponencial; luego hacia 1,3·7·acc (τ fade)
		double b0 = _boo, b1 = _boo * _acc, hd = 0.5 * _d;
		_lfoRate = t < hd ? b0 * Math.Pow(1.6, t / hd)
			: t < _tp ? 1.6 * b0 * Math.Pow(b1 / (1.6 * b0), (t - hd) / (_tp - hd))
			: SynthMath.Follow(_lfoRate, 1.3 * b1, _fade, dt);
		_lg0 = Lg(_t);
		_lg1 = Lg(_t + dt);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample(int i)
	{
		double x = 0, send = 0;
		if (Active)
		{
			double t = _t;
			// Volumen: from·amp → amp en rampa lineal hasta tp; luego hacia 0 con τ fade
			double g = t < _tp ? _amp * (_from + (1 - _from) * t / _tp) : _amp * Math.Exp(-(t - _tp) / _fade);
			if (_cutting)
				g *= Math.Exp(-(t - _cutT) / 0.015);
			_lfoPh += _lfoRate / _sr;
			if (_lfoPh >= 1)
				_lfoPh -= 1;
			double lg = _lg0 + (_lg1 - _lg0) * (i + 1.0) / _n;
			double am = 0.5 + lg * Math.Sin(2 * Math.PI * _lfoPh);
			_t = t + 1 / _sr;
			x = _lp.Process(_core.Sample()) * am * g;
			// Envío al eco: 0 hasta tp; rampa lineal hasta 0,9·KickEcho en tp + 0,4·fade
			if (t >= _tp)
				send = t < _tp + 0.4 * _fade ? _echoSend * (t - _tp) / (0.4 * _fade) : _echoSend;
		}
		if (_echoLeft <= 0)
			return x;
		// Eco: la salida es la del retardo; entra el golpe ya con su volumen, por el paso alto, más la realimentación
		_echoLeft--;
		double e = _echo[_echoPos];
		_echo[_echoPos] = _echoHP.Process(x * send) + EchoFeedback * e;
		if (++_echoPos >= _echoLength)
			_echoPos = 0;
		return x + e;
	}
}
