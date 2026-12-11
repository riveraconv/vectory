using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Efecto del túnel, variante B · Catedral (spec docs/sonido-9-tuneles.md, 4.2): TunnelFx de la maqueta
// designs/sonido-tuneles.html con los valores de TV[1], casi línea a línea. Entra una señal mono (la suma de los envíos de
// las naves) y sale estéreo, solo lo «mojado»: eco de cada pared (un peine por lado), eco del techo y cola Freeverb tras
// un pre-retardo y un paso alto. Uno por carrera, nunca se destruye; Reset vacía los búferes. Mientras no ha entrado nada
// desde el último Reset, no calcula y saca ceros. Sin basura. Lógica pura.
public sealed class TunnelFx
{
	// Eco de paredes y techo (TV[1].er)
	public const double WallGain = 0.22, WallFeedback = 0.35, WallDamp = 0.55, CeilingGain = 0.15;
	// Cola (TV[1].late): tamaño, amortiguación, pre-retardo y nivel (× 3 en la salida, como la maqueta)
	public const double Room = 0.84, LateDamp = 0.35, PreDelay = 0.03, LateWet = 0.34;
	public const double PreBufferSeconds = 0.06;
	public const double TailHighPass = 100, TailHighPassQ = 0.7, TailInput = 0.015;
	public const double SpeedOfSound = 343;

	private static readonly int[] CombTunings = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
	private static readonly int[] AllPassTunings = { 556, 441, 341, 225 };
	private const int Spread = 23;
	private const double AllPassFeedback = 0.5;

	private readonly float[] _wallL, _wallR, _ceiling, _pre;
	private int _wlI, _wrI, _ceI, _pw;
	private double _wlF, _wrF;
	private readonly int _preN;
	private readonly Biquad _hp = new();
	private readonly double _sr;
	private readonly float[][] _combL, _combR, _allL, _allR;
	private readonly int[] _combLI, _combRI, _allLI, _allRI;
	private readonly double[] _combLF, _combRF;
	private readonly double _fb, _d1, _d2;
	private bool _active;

	// Retardos de ida y vuelta a la pared izquierda y derecha y al techo, en s (fijos por carrera)
	public TunnelFx(double sampleRate, double leftDelay, double rightDelay, double ceilingDelay)
	{
		_sr = sampleRate;
		_wallL = new float[Samples(leftDelay)];
		_wallR = new float[Samples(rightDelay)];
		_ceiling = new float[Samples(ceilingDelay)];
		_pre = new float[Samples(PreBufferSeconds)];
		_preN = Math.Clamp((int)Math.Round(PreDelay * sampleRate), 1, _pre.Length - 1);
		_hp.Set(BiquadType.HighPass, TailHighPass, TailHighPassQ, 0, sampleRate);
		double scale = sampleRate / 44100.0;
		_combL = Lines(CombTunings, 0, scale);
		_combR = Lines(CombTunings, Spread, scale);
		_allL = Lines(AllPassTunings, 0, scale);
		_allR = Lines(AllPassTunings, Spread, scale);
		_combLI = new int[CombTunings.Length];
		_combRI = new int[CombTunings.Length];
		_allLI = new int[AllPassTunings.Length];
		_allRI = new int[AllPassTunings.Length];
		_combLF = new double[CombTunings.Length];
		_combRF = new double[CombTunings.Length];
		_fb = Room * 0.28 + 0.7;
		_d1 = LateDamp * 0.4;
		_d2 = 1 - _d1;
	}

	// Alto del techo sin pieza del túnel que lo diga: el del túnel de paneles de antes (sonido-9, 4.2; decisión del
	// usuario: 11, no los 16 de la maqueta)
	public const double DefaultHeight = 11;

	// Alto del techo H (sonido-9 v1.3; circuito-tunel-wipeout, 7): el de la sección de la pieza colocada (apex de su
	// manifiesto, 14,8 en tunnel_wipeout); sin pieza o sin ese dato (≤ 0), DefaultHeight
	public static double CeilingHeight(double apex) => apex > 0 ? apex : DefaultHeight;

	// Eco del techo, ida y vuelta: dc = 2 · H / 343 (s)
	public static double CeilingDelay(double height) => 2 * height / SpeedOfSound;

	// Los retardos de la spec (4.2): paredes a ±1,5 m del centro, con W = medio ancho de la pista + 2, y techo de alto h
	public static TunnelFx ForTrack(double sampleRate, double halfTrackWidth, double height)
	{
		double w = halfTrackWidth + 2;
		return new TunnelFx(sampleRate, 2 * (w + 1.5) / SpeedOfSound, 2 * (w - 1.5) / SpeedOfSound, CeilingDelay(height));
	}

	public int LeftDelaySamples => _wallL.Length;
	public int RightDelaySamples => _wallR.Length;
	public int CeilingDelaySamples => _ceiling.Length;

	private int Samples(double seconds) => Math.Max(1, (int)Math.Round(seconds * _sr));

	private static float[][] Lines(int[] tunings, int offset, double scale)
	{
		var lines = new float[tunings.Length][];
		for (int i = 0; i < tunings.Length; i++)
			lines[i] = new float[(int)Math.Round((tunings[i] + offset) * scale)];
		return lines;
	}

	// Vacía todo: la salida es 0 desde el bloque siguiente (F10, RESTART, salir)
	public void Reset()
	{
		Array.Clear(_wallL);
		Array.Clear(_wallR);
		Array.Clear(_ceiling);
		Array.Clear(_pre);
		_wlI = _wrI = _ceI = _pw = 0;
		_wlF = _wrF = 0;
		_hp.Clear();
		for (int i = 0; i < _combL.Length; i++)
		{
			Array.Clear(_combL[i]);
			Array.Clear(_combR[i]);
			_combLI[i] = _combRI[i] = 0;
			_combLF[i] = _combRF[i] = 0;
		}
		for (int i = 0; i < _allL.Length; i++)
		{
			Array.Clear(_allL[i]);
			Array.Clear(_allR[i]);
			_allLI[i] = _allRI[i] = 0;
		}
		_active = false;
	}

	// n muestras de input (mono) → outL y outR (solo el eco), × wet
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void Mix(float[] input, float[] outL, float[] outR, int n, double wet = 1)
	{
		if (!_active)
		{
			for (int j = 0; j < n && !_active; j++)
				_active = input[j] != 0;
			if (!_active)
			{
				Array.Clear(outL, 0, n);
				Array.Clear(outR, 0, n);
				return;
			}
		}
		double ed = WallDamp, fbW = WallFeedback, lateWet = LateWet * 3;
		int preLength = _pre.Length;
		for (int j = 0; j < n; j++)
		{
			double x = input[j];

			// Eco de paredes
			double eL = _wallL[_wlI], eR = _wallR[_wrI];
			_wlF = eL * (1 - ed) + _wlF * ed;
			_wallL[_wlI] = (float)(x + _wlF * fbW);
			if (++_wlI >= _wallL.Length)
				_wlI = 0;
			_wrF = eR * (1 - ed) + _wrF * ed;
			_wallR[_wrI] = (float)(x + _wrF * fbW);
			if (++_wrI >= _wallR.Length)
				_wrI = 0;

			// Techo
			double cO = _ceiling[_ceI];
			_ceiling[_ceI] = (float)x;
			if (++_ceI >= _ceiling.Length)
				_ceI = 0;

			// Cola: pre-retardo, paso alto 100 Hz, Freeverb
			_pre[_pw] = (float)x;
			double xp = _pre[(_pw - _preN + preLength) % preLength];
			if (++_pw >= preLength)
				_pw = 0;
			double xi = _hp.Process(xp) * TailInput;
			double rl = Combs(_combL, _combLI, _combLF, xi);
			double rr = Combs(_combR, _combRI, _combRF, xi);
			rl = AllPasses(_allL, _allLI, rl);
			rr = AllPasses(_allR, _allRI, rr);

			outL[j] = (float)((WallGain * eL + CeilingGain * cO + lateWet * rl) * wet);
			outR[j] = (float)((WallGain * eR + CeilingGain * cO + lateWet * rr) * wet);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private double Combs(float[][] lines, int[] index, double[] filter, double xi)
	{
		double sum = 0;
		for (int c = 0; c < lines.Length; c++)
		{
			float[] b = lines[c];
			int i = index[c];
			double o = b[i];
			filter[c] = o * _d2 + filter[c] * _d1;
			b[i] = (float)(xi + filter[c] * _fb);
			index[c] = i + 1 >= b.Length ? 0 : i + 1;
			sum += o;
		}
		return sum;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static double AllPasses(float[][] lines, int[] index, double x)
	{
		for (int a = 0; a < lines.Length; a++)
		{
			float[] b = lines[a];
			int i = index[a];
			double bo = b[i];
			double y = -x + bo;
			b[i] = (float)(x + bo * AllPassFeedback);
			index[a] = i + 1 >= b.Length ? 0 : i + 1;
			x = y;
		}
		return x;
	}
}
