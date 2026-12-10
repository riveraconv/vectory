using System;
using System.Threading;

namespace Vectory.Audio;

// Sonidos de la meta, el semáforo, la parrilla y los checkpoints (spec docs/circuito-meta-salida.md, 2.4, 3.5, 3.6, 4.4,
// 5.4 y 6.5; funciones SND[2], playWhoosh, SEMSND[0], GRIDSND[2] y CPSND[2] de la maqueta designs/circuito-meta-salida.html).
// Cada uno es un trozo fijo: se calcula entero, con su reverb, fuera de la mezcla (TrackSfxBank, en su hilo) y al
// dispararlo solo se suma (TrackSfxPlayer). El zumbido de la parrilla se calcula entero desde que te colocas hasta
// después del GO, con su «fump» (la previa dura siempre lo mismo); en pausa se para con el reproductor. Lógica pura.
public enum TrackSfxKind { Arpeggio, Whoosh, LightBeep, GoBeep, GridHum, Telemetry, Stab }

public sealed class TrackSfxSound
{
	public readonly float[] Left, Right;
	public readonly int Length;

	public TrackSfxSound(float[] left, float[] right, int length)
	{
		Left = left;
		Right = right;
		Length = length;
	}
}

// Volúmenes de los sonidos (spec 9: 100 %)
public sealed class TrackSfxVolumes
{
	public float Arpeggio = 1f;
	public float Whoosh = 1f;
	public float Beeps = 1f;
	public float Pulse = 1f;
	public float Telemetry = 1f;
	public float Stab = 1f;   // franja de cresta (spec circuito-cresta, 5)
}

// Transformada de Fourier compleja de base 2, en su sitio (re, im de longitud potencia de 2). inverse: sin dividir por N
public static class TrackSfxFft
{
	public static int Size(int n)
	{
		int s = 1;
		while (s < n)
			s <<= 1;
		return s;
	}

	public static void Transform(double[] re, double[] im, bool inverse)
	{
		int n = re.Length;
		for (int i = 1, j = 0; i < n; i++)
		{
			int bit = n >> 1;
			for (; (j & bit) != 0; bit >>= 1)
				j ^= bit;
			j ^= bit;
			if (i < j)
			{
				(re[i], re[j]) = (re[j], re[i]);
				(im[i], im[j]) = (im[j], im[i]);
			}
		}
		double sign = inverse ? 1 : -1;
		for (int len = 2; len <= n; len <<= 1)
		{
			double ang = sign * 2 * Math.PI / len;
			double wr = Math.Cos(ang), wi = Math.Sin(ang);
			int half = len >> 1;
			for (int i = 0; i < n; i += len)
			{
				double cr = 1, ci = 0;
				for (int k = 0; k < half; k++)
				{
					int a = i + k, b = a + half;
					double xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
					re[b] = re[a] - xr;
					im[b] = im[a] - xi;
					re[a] += xr;
					im[a] += xi;
					double t = cr * wr - ci * wi;
					ci = cr * wi + ci * wr;
					cr = t;
				}
			}
		}
	}
}

// Reverb común (2.4): respuesta de ruido de 2,6 s que cae con (1 − x)³, distinta en cada canal, normalizada como el
// ConvolverNode de Web Audio (la maqueta no la desactiva): 1 / potencia RMS · −58 dB · 44.100 / sr
public sealed class TrackSfxReverb
{
	public const double Seconds = 2.6;

	private readonly double[] _left, _right;

	public double SampleRate { get; }
	public double Scale { get; }
	public int Length => _left.Length;

	public TrackSfxReverb(double sampleRate, int seed)
	{
		SampleRate = sampleRate;
		int n = (int)(sampleRate * Seconds);
		_left = new double[n];
		_right = new double[n];
		var rng = new SynthRandom(seed);
		double power = 0;
		for (int c = 0; c < 2; c++)
		{
			double[] d = c == 0 ? _left : _right;
			for (int i = 0; i < n; i++)
			{
				double x = 1.0 - (double)i / n;
				d[i] = rng.NextSigned() * x * x * x;
				power += d[i] * d[i];
			}
		}
		power = Math.Sqrt(power / (2.0 * n));
		if (!(power >= 0.000125))
			power = 0.000125;
		Scale = 1.0 / power * Math.Pow(10.0, -58.0 / 20.0) * 44100.0 / sampleRate;
	}

	// out += envío * respuesta (cada canal con la suya); out mide al menos sendLength + Length − 1
	public void Convolve(double[] sendL, double[] sendR, int sendLength, double[] outL, double[] outR)
	{
		int n = TrackSfxFft.Size(sendLength + Length - 1);
		// Los dos canales en una sola transformada (L real, R imaginaria) y lo mismo con la respuesta
		var zr = new double[n];
		var zi = new double[n];
		var hr = new double[n];
		var hi = new double[n];
		Array.Copy(sendL, zr, sendLength);
		Array.Copy(sendR, zi, sendLength);
		Array.Copy(_left, hr, Length);
		Array.Copy(_right, hi, Length);
		TrackSfxFft.Transform(zr, zi, false);
		TrackSfxFft.Transform(hr, hi, false);
		var wr = new double[n];
		var wi = new double[n];
		for (int k = 0; k < n; k++)
		{
			int m = (n - k) & (n - 1);
			// Separar: X = (Z[k] + conj Z[−k]) / 2, Y = (Z[k] − conj Z[−k]) / 2i
			double slr = 0.5 * (zr[k] + zr[m]), sli = 0.5 * (zi[k] - zi[m]);
			double srr = 0.5 * (zi[k] + zi[m]), sri = -0.5 * (zr[k] - zr[m]);
			double ilr = 0.5 * (hr[k] + hr[m]), ili = 0.5 * (hi[k] - hi[m]);
			double irr = 0.5 * (hi[k] + hi[m]), iri = -0.5 * (hr[k] - hr[m]);
			double yl_r = slr * ilr - sli * ili, yl_i = slr * ili + sli * ilr;
			double yr_r = srr * irr - sri * iri, yr_i = srr * iri + sri * irr;
			// W = YL + i·YR
			wr[k] = yl_r - yr_i;
			wi[k] = yl_i + yr_r;
		}
		TrackSfxFft.Transform(wr, wi, true);
		double s = Scale / n;
		int outLength = Math.Min(outL.Length, n);
		for (int i = 0; i < outLength; i++)
		{
			outL[i] += wr[i] * s;
			outR[i] += wi[i] * s;
		}
	}
}

// Cálculo de cada sonido, como la maqueta (Web Audio): bus × g al master y × g · rv a la reverb; envolvente «env» de
// 0,0001 a pico en el ataque (lineal) y caída exponencial hasta 0,0001; osciladores con polyBLEP
public static class TrackSfxSynth
{
	private const double Floor = 0.0001;

	// Lienzo de un sonido: lo seco y el envío a la reverb, por canal
	private sealed class Canvas
	{
		public readonly double Sr;
		public readonly int N;
		public readonly double[] L, R, SL, SR;

		public Canvas(double sr, double seconds)
		{
			Sr = sr;
			N = (int)Math.Ceiling(seconds * sr);
			L = new double[N];
			R = new double[N];
			SL = new double[N];
			SR = new double[N];
		}

		public void Add(int i, double l, double r, double bus, double rev)
		{
			double gl = l * bus, gr = r * bus;
			L[i] += gl;
			R[i] += gr;
			SL[i] += gl * rev;
			SR[i] += gr * rev;
		}
	}

	public static double Env(double t, double t0, double attack, double peak, double decay)
	{
		if (t < t0)
			return Floor;
		if (t < t0 + attack)
			return Floor + (peak - Floor) * (t - t0) / attack;
		double x = (t - t0 - attack) / decay;
		return x >= 1 ? Floor : peak * Math.Pow(Floor / peak, x);
	}

	private static double ExpRamp(double t, double t0, double f0, double t1, double f1)
	{
		if (t <= t0)
			return f0;
		if (t >= t1)
			return f1;
		return f0 * Math.Pow(f1 / f0, (t - t0) / (t1 - t0));
	}

	private static double Saw(ref double phase, double f, double sr)
	{
		double dt = f / sr;
		double y = 2 * phase - 1 - SynthMath.Blep(phase, dt);
		phase += dt;
		if (phase >= 1)
			phase -= 1;
		return y;
	}

	private static double Square(ref double phase, double f, double sr)
	{
		double dt = f / sr;
		double p2 = phase + 0.5;
		if (p2 >= 1)
			p2 -= 1;
		double y = (phase < 0.5 ? 1 : -1) + SynthMath.Blep(phase, dt) - SynthMath.Blep(p2, dt);
		phase += dt;
		if (phase >= 1)
			phase -= 1;
		return y;
	}

	private static double Cents(double c) => Math.Pow(2, c / 1200.0);

	private const int Step = 16;   // muestras entre cambios de los filtros que se mueven

	// Ruido blanco de la maqueta (su búfer NB, siempre desde el principio)
	private static double[] Noise(int n, int seed)
	{
		var rng = new SynthRandom(seed);
		var d = new double[n];
		for (int i = 0; i < n; i++)
			d[i] = rng.NextSigned();
		return d;
	}

	// 3.5 · Arpegio largo: pad, arpegio con eco de lado a lado y grave. Bus × 0,55, rev 0,45
	public static TrackSfxSound Arpeggio(TrackSfxReverb rev, double volume)
	{
		double sr = rev.SampleRate;
		var c = new Canvas(sr, 4.2);
		const double bus = 0.55, rv = 0.45;
		double[] chord = { 220, 261.63, 329.63, 392, 493.88 };
		double[] arp = { 440, 523.25, 659.25, 783.99, 880, 1046.5, 1318.5, 1760 };
		// Pad: dos sierras por nota (−10 y +10 cents) → paso bajo 1.200 Hz → env 0,15 / 0,05 / 1,6; 1,9 s
		var padLp = new Biquad();
		padLp.Set(BiquadType.LowPass, 1200, 1, 0, sr);
		var padPhase = new double[chord.Length * 2];
		int padEnd = (int)((1.9 + 0.05) * sr);
		// Arpegio: cuadrada → paso bajo 4.000 → 600 Hz en 0,12 s (Q 3) → env 3 ms / 0,055 − 0,002·i / 0,13
		var arpLp = new Biquad[arp.Length];
		var arpPhase = new double[arp.Length];
		for (int i = 0; i < arp.Length; i++)
			arpLp[i] = new Biquad();
		// Eco: dos retardos de 0,165 s en serie (izquierda → derecha) con realimentación 0,42 y mezcla 0,3
		int d = (int)Math.Round(0.165 * sr);
		var dl = new double[d];
		var dr = new double[d];
		int di = 0;
		double panL = Math.Cos(0.1 * Math.PI / 2), panLr = Math.Sin(0.1 * Math.PI / 2);
		double bassPhase = 0;
		for (int i = 0; i < c.N; i++)
		{
			double t = i / sr;
			double x = 0;
			if (i < padEnd)
			{
				double pad = 0;
				for (int k = 0; k < chord.Length; k++)
				{
					pad += Saw(ref padPhase[2 * k], chord[k] * Cents(-10), sr);
					pad += Saw(ref padPhase[2 * k + 1], chord[k] * Cents(10), sr);
				}
				x += padLp.Process(pad) * Env(t, 0, 0.15, 0.05, 1.6);
			}
			double notes = 0;
			for (int k = 0; k < arp.Length; k++)
			{
				double tk = k * 0.055;
				if (t < tk || t > tk + 0.25)
					continue;
				if ((i % Step) == 0)
					arpLp[k].Set(BiquadType.LowPass, ExpRamp(t, tk, 4000, tk + 0.12, 600), 3, 0, sr);
				notes += arpLp[k].Process(Square(ref arpPhase[k], arp[k], sr)) * Env(t, tk, 0.003, 0.055 - 0.002 * k, 0.13);
			}
			x += notes;
			if (t <= 0.55)
			{
				x += Math.Sin(bassPhase) * Env(t, 0, 0.005, 0.3, 0.4);
				bassPhase += 2 * Math.PI * 110 / sr;
			}
			// Eco de lado a lado: dL recibe las notas y lo que vuelve de dR
			double outL = dl[di], outR = dr[di];
			dr[di] = outL;
			dl[di] = notes + 0.42 * outR;
			di = (di + 1) % d;
			double echoL = 0.3 * (outL * panL + outR * panLr);
			double echoR = 0.3 * (outL * panLr + outR * panL);
			c.Add(i, x + echoL, x + echoR, bus, rv);
		}
		return Finish(c, rev, volume);
	}

	// Stab de sinte de la franja de cresta (spec docs/circuito-cresta.md, 5; WARN[1] de la maqueta): La menor (220; 329,63;
	// 493,88 Hz), dos sierras por nota a −9 y +9 cents, 0,22 s → paso bajo 4.200 → 500 Hz en 0,15 s (Q 4) → env 3 ms /
	// 0,05 / 0,16. Eco de lado a lado desde la envolvente: dos retardos de 0,14 s en serie (izquierda → derecha, −0,8 y
	// +0,8) con realimentación 0,32 y mezcla 0,3. Bus × 0,5, rev 0,25
	public static TrackSfxSound Stab(TrackSfxReverb rev, double volume)
	{
		double sr = rev.SampleRate;
		var c = new Canvas(sr, 2.6);
		const double bus = 0.5, rv = 0.25;
		double[] chord = { 220, 329.63, 493.88 };
		var phases = new double[chord.Length * 2];
		var lp = new Biquad();
		int end = (int)((0.22 + 0.05) * sr);
		int d = (int)Math.Round(0.14 * sr);
		var dl = new double[d];
		var dr = new double[d];
		int di = 0;
		double panL = Math.Cos(0.1 * Math.PI / 2), panLr = Math.Sin(0.1 * Math.PI / 2);
		for (int i = 0; i < c.N; i++)
		{
			double t = i / sr;
			double x = 0;
			if (i < end)
			{
				if ((i % Step) == 0)
					lp.Set(BiquadType.LowPass, ExpRamp(t, 0, 4200, 0.15, 500), 4, 0, sr);
				// Las sierras suenan 0,22 s más los 0,05 de margen de la maqueta (osc.stop)
				double saws = 0;
				for (int k = 0; k < chord.Length; k++)
				{
					saws += Saw(ref phases[2 * k], chord[k] * Cents(-9), sr);
					saws += Saw(ref phases[2 * k + 1], chord[k] * Cents(9), sr);
				}
				x = lp.Process(saws) * Env(t, 0, 0.003, 0.05, 0.16);
			}
			// Eco de lado a lado: dL recibe la envolvente y lo que vuelve de dR
			double outL = dl[di], outR = dr[di];
			dr[di] = outL;
			dl[di] = x + 0.32 * outR;
			di = (di + 1) % d;
			double echoL = 0.3 * (outL * panL + outR * panLr);
			double echoR = 0.3 * (outL * panLr + outR * panL);
			c.Add(i, x + echoL, x + echoR, bus, rv);
		}
		return Finish(c, rev, volume);
	}

	// 3.6 · Soplo al pasar: ruido → paso banda (Q 0,9) 600 → 2.200 Hz en 0,22 s → 450 Hz en 0,7 s → env 0,2 / 0,5 /
	// 0,55. Bus × 0,9, rev 0,25
	public static TrackSfxSound Whoosh(TrackSfxReverb rev, double volume, int seed)
	{
		double sr = rev.SampleRate;
		var c = new Canvas(sr, 1.0);
		double[] noise = Noise(c.N, seed);
		var bp = new Biquad();
		int end = (int)(0.85 * sr);
		for (int i = 0; i < end && i < c.N; i++)
		{
			double t = i / sr;
			if ((i % Step) == 0)
				bp.Set(BiquadType.BandPass, t < 0.22 ? ExpRamp(t, 0, 600, 0.22, 2200) : ExpRamp(t, 0.22, 2200, 0.7, 450), 0.9, 0, sr);
			double x = bp.Process(noise[i]) * Env(t, 0, 0.2, 0.5, 0.55);
			c.Add(i, x, x, 0.9, 0.25);
		}
		return Finish(c, rev, volume);
	}

	// 4.4 · Pitidos: cuadrada de 880 Hz (cada luz; 4 ms / 0,12 / 0,11) o de 1.760 Hz (GO; 4 ms / 0,14 / 0,55), por un
	// paso bajo de 3.000 Hz. Bus × 0,8, rev 0,15
	public static TrackSfxSound Beep(TrackSfxReverb rev, double volume, bool go)
	{
		double sr = rev.SampleRate;
		var c = new Canvas(sr, 0.75);
		var lp = new Biquad();
		lp.Set(BiquadType.LowPass, 3000, 0.7, 0, sr);
		double f = go ? 1760 : 880, peak = go ? 0.14 : 0.12, decay = go ? 0.55 : 0.11, dur = go ? 0.6 : 0.13;
		double phase = 0;
		int end = (int)((dur + 0.05) * sr);
		for (int i = 0; i < c.N; i++)
		{
			double t = i / sr;
			double x = i < end ? Square(ref phase, f, sr) * Env(t, 0, 0.004, peak, decay) : 0;
			x = lp.Process(x);
			c.Add(i, x, x, 0.8, 0.15);
		}
		return Finish(c, rev, volume);
	}

	// 5.4 · Pulso, de la previa entera (goAt s desde que te colocas): sierra de 90 Hz → paso banda 500 Hz (Q 1,5) → sube a
	// 0,12 en 0,3 s → × (0,5 + 0,45 · sen 2π·6t); en el GO se va (τ 0,05 s), bus × 0,7, rev 0,25. Y la implosión: ruido →
	// paso banda (Q 0,8) 300 → 1.800 Hz en 0,12 s → env 0,12 / 0,3 / 0,15, y desde +0,12 s seno de 85 → 34 Hz en 0,33 s
	// con env 4 ms / 0,6 / 0,35; bus × 0,7, rev 0,3
	public static TrackSfxSound GridHum(TrackSfxReverb rev, double volume, double goAt, int seed)
	{
		double sr = rev.SampleRate;
		var c = new Canvas(sr, goAt + 1.0);
		var bp = new Biquad();
		bp.Set(BiquadType.BandPass, 500, 1.5, 0, sr);
		var rel = new Biquad();
		double[] noise = Noise(c.N, seed);
		double phase = 0, fumpPhase = 0;
		double humGain = 1;
		int humEnd = (int)((goAt + 0.4) * sr);
		for (int i = 0; i < c.N; i++)
		{
			double t = i / sr;
			if (i < humEnd)
			{
				double rise = t < 0.3 ? Floor + (0.12 - Floor) * t / 0.3 : 0.12;
				double am = 0.5 + 0.45 * Math.Sin(2 * Math.PI * 6 * t);
				if (t >= goAt)
					humGain = Math.Exp(-(t - goAt) / 0.05);
				double hum = bp.Process(Saw(ref phase, 90, sr)) * rise * am * humGain;
				c.Add(i, hum, hum, 0.7, 0.25);
			}
			if (t < goAt)
				continue;
			double tr = t - goAt;
			double x = 0;
			if (tr <= 0.35)
			{
				if ((i % Step) == 0)
					rel.Set(BiquadType.BandPass, ExpRamp(tr, 0, 300, 0.12, 1800), 0.8, 0, sr);
				x += rel.Process(noise[i]) * Env(tr, 0, 0.12, 0.3, 0.15);
			}
			if (tr >= 0.12 && tr <= 0.67)
			{
				double f = ExpRamp(tr, 0.12, 85, 0.45, 34);
				x += Math.Sin(fumpPhase) * Env(tr, 0.12, 0.004, 0.6, 0.35);
				fumpPhase += 2 * Math.PI * f / sr;
			}
			c.Add(i, x, x, 0.7, 0.3);
		}
		return Finish(c, rev, volume);
	}

	// 6.5 · Telemetría: 7 pitidos de cuadrada, uno cada 28 ms, a frecuencias al azar de 1.000 a 3.200 Hz (2 ms / 0,06 /
	// 0,02), por un paso banda de 2.000 Hz (Q 1,2); a los 0,22 s un clic de ruido por un paso alto de 3.000 Hz (1 ms /
	// 0,3 / 0,015). Bus × 0,5, rev 0,15. seed: las frecuencias de este
	public static TrackSfxSound Telemetry(TrackSfxReverb rev, double volume, int seed)
	{
		double sr = rev.SampleRate;
		var c = new Canvas(sr, 0.45);
		var rng = new SynthRandom(seed);
		var freq = new double[7];
		for (int k = 0; k < 7; k++)
			freq[k] = 1000 + rng.Next() * 2200;
		double[] noise = Noise(c.N, seed ^ 0x51F3);
		var bp = new Biquad();
		bp.Set(BiquadType.BandPass, 2000, 1.2, 0, sr);
		var hp = new Biquad();
		hp.Set(BiquadType.HighPass, 3000, 0.7, 0, sr);
		var phase = new double[7];
		for (int i = 0; i < c.N; i++)
		{
			double t = i / sr;
			double beeps = 0;
			for (int k = 0; k < 7; k++)
			{
				double st = k * 0.028;
				if (t < st || t > st + 0.08)
					continue;
				beeps += Square(ref phase[k], freq[k], sr) * Env(t, st, 0.002, 0.06, 0.02);
			}
			double x = bp.Process(beeps);
			if (t >= 0.22 && t <= 0.29)
				x += hp.Process(noise[i]) * Env(t, 0.22, 0.001, 0.3, 0.015);
			c.Add(i, x, x, 0.5, 0.15);
		}
		return Finish(c, rev, volume);
	}

	// Seco + reverb, × volumen, en float
	private static TrackSfxSound Finish(Canvas c, TrackSfxReverb rev, double volume)
	{
		int n = c.N + rev.Length - 1;
		var l = new double[n];
		var r = new double[n];
		Array.Copy(c.L, l, c.N);
		Array.Copy(c.R, r, c.N);
		rev.Convolve(c.SL, c.SR, c.N, l, r);
		// Recorta la cola por debajo de −90 dB
		int length = n;
		while (length > c.N && Math.Abs(l[length - 1]) < 3e-5 && Math.Abs(r[length - 1]) < 3e-5)
			length--;
		var fl = new float[length];
		var fr = new float[length];
		for (int i = 0; i < length; i++)
		{
			fl[i] = (float)(l[i] * volume);
			fr[i] = (float)(r[i] * volume);
		}
		return new TrackSfxSound(fl, fr, length);
	}
}

// Los sonidos ya calculados, en su hilo (en segundo plano, creado una vez): al montar la carrera calcula primero el
// zumbido (si hay parrilla) y luego el resto; la telemetría, distinta en cada cruce, tiene siempre la siguiente
// preparada (al tomar una se pide otra). TryGet desde la mezcla: lo que aún no está, no suena. Sin hilo (threaded false,
// para las pruebas) se calcula todo al crear.
public sealed class TrackSfxBank : IDisposable
{
	private readonly TrackSfxReverb _reverb;
	private readonly TrackSfxVolumes _volumes;
	private readonly double _goAt;
	private readonly bool _grid;
	private readonly TrackSfxSound[] _sounds = new TrackSfxSound[7];
	private readonly object _lock = new();
	private readonly AutoResetEvent _wake;
	private readonly Thread _thread;
	private readonly SynthRandom _seeds;
	private bool _telemetryWanted;
	private volatile bool _disposed;

	// grid: hay previa con parrilla (RACE), con el GO a goAt s de su principio
	public TrackSfxBank(double sampleRate, TrackSfxVolumes volumes, bool grid, double goAt, int seed, bool threaded = true)
	{
		_reverb = new TrackSfxReverb(sampleRate, seed ^ 0x2B61);
		_volumes = volumes ?? new TrackSfxVolumes();
		_grid = grid;
		_goAt = goAt;
		_seeds = new SynthRandom(seed ^ 0x6D2F);
		if (!threaded)
		{
			RenderAll();
			return;
		}
		_wake = new AutoResetEvent(false);
		_thread = new Thread(Run) { IsBackground = true, Name = "TrackSfxBank" };
		_thread.Start();
	}

	public bool TryGet(TrackSfxKind kind, out TrackSfxSound sound)
	{
		lock (_lock)
		{
			sound = _sounds[(int)kind];
			if (sound == null)
				return false;
			if (kind == TrackSfxKind.Telemetry)
			{
				_sounds[(int)kind] = null;
				_telemetryWanted = true;
			}
		}
		if (kind == TrackSfxKind.Telemetry)
		{
			if (_thread == null)
				RenderTelemetry();
			else
				_wake.Set();
		}
		return true;
	}

	// Todo calculado (para las pruebas)
	public bool Complete
	{
		get
		{
			lock (_lock)
			{
				for (int i = 0; i < _sounds.Length; i++)
					if (_sounds[i] == null && (i != (int)TrackSfxKind.GridHum || _grid))
						return false;
				return true;
			}
		}
	}

	public void Dispose()
	{
		if (_disposed)
			return;
		_disposed = true;
		_wake?.Set();
	}

	private void Run()
	{
		RenderAll();
		while (!_disposed)
		{
			_wake.WaitOne();
			if (!_disposed)
				RenderTelemetry();
		}
	}

	private void RenderAll()
	{
		if (_grid)
			Publish(TrackSfxKind.GridHum, TrackSfxSynth.GridHum(_reverb, _volumes.Pulse, _goAt, NextSeed()));
		if (_disposed)
			return;
		if (_grid)
		{
			Publish(TrackSfxKind.LightBeep, TrackSfxSynth.Beep(_reverb, _volumes.Beeps, false));
			Publish(TrackSfxKind.GoBeep, TrackSfxSynth.Beep(_reverb, _volumes.Beeps, true));
		}
		if (_disposed)
			return;
		Publish(TrackSfxKind.Whoosh, TrackSfxSynth.Whoosh(_reverb, _volumes.Whoosh, NextSeed()));
		Publish(TrackSfxKind.Telemetry, TrackSfxSynth.Telemetry(_reverb, _volumes.Telemetry, NextSeed()));
		if (_disposed)
			return;
		Publish(TrackSfxKind.Arpeggio, TrackSfxSynth.Arpeggio(_reverb, _volumes.Arpeggio));
		if (_disposed)
			return;
		Publish(TrackSfxKind.Stab, TrackSfxSynth.Stab(_reverb, _volumes.Stab));
	}

	private void RenderTelemetry()
	{
		lock (_lock)
		{
			if (!_telemetryWanted)
				return;
			_telemetryWanted = false;
		}
		Publish(TrackSfxKind.Telemetry, TrackSfxSynth.Telemetry(_reverb, _volumes.Telemetry, NextSeed()));
	}

	private int NextSeed()
	{
		lock (_lock)
			return (int)(_seeds.Next() * int.MaxValue) + 1;
	}

	private void Publish(TrackSfxKind kind, TrackSfxSound sound)
	{
		lock (_lock)
			_sounds[(int)kind] = sound;
	}
}

// Los que suenan: hasta MaxVoices trozos a la vez, cada uno con su espera (en muestras) antes de empezar; si no hay
// hueco se recicla el más avanzado. Mix suma a lo que ya haya en los búferes. Sin basura. Lógica pura.
public sealed class TrackSfxPlayer
{
	public const int MaxVoices = 8;

	private readonly double _sr;
	private readonly TrackSfxSound[] _sound = new TrackSfxSound[MaxVoices];
	private readonly int[] _pos = new int[MaxVoices];
	private readonly int[] _wait = new int[MaxVoices];

	public TrackSfxPlayer(double sampleRate)
	{
		_sr = sampleRate;
	}

	public int Active
	{
		get
		{
			int n = 0;
			for (int i = 0; i < MaxVoices; i++)
				if (_sound[i] != null)
					n++;
			return n;
		}
	}

	// delay: s antes de empezar; offset: s del trozo que ya han pasado (empieza por ahí)
	public void Play(TrackSfxSound sound, double delay = 0, double offset = 0)
	{
		if (sound == null)
			return;
		int start = (int)Math.Max(0, offset * _sr);
		if (start >= sound.Length)
			return;
		int slot = 0;
		for (int i = 0; i < MaxVoices; i++)
		{
			if (_sound[i] == null)
			{
				slot = i;
				break;
			}
			if (_pos[i] > _pos[slot])
				slot = i;
		}
		_sound[slot] = sound;
		_pos[slot] = start;
		_wait[slot] = (int)Math.Max(0, delay * _sr);
	}

	public void Stop()
	{
		Array.Clear(_sound);
	}

	public bool Mix(float[] left, float[] right, int frames)
	{
		bool any = false;
		for (int v = 0; v < MaxVoices; v++)
		{
			TrackSfxSound s = _sound[v];
			if (s == null)
				continue;
			any = true;
			int i = 0;
			if (_wait[v] > 0)
			{
				int skip = Math.Min(_wait[v], frames);
				_wait[v] -= skip;
				i = skip;
			}
			int p = _pos[v];
			float[] l = s.Left, r = s.Right;
			for (; i < frames && p < s.Length; i++, p++)
			{
				left[i] += l[p];
				right[i] += r[p];
			}
			_pos[v] = p;
			if (p >= s.Length)
				_sound[v] = null;
		}
		return any;
	}
}
