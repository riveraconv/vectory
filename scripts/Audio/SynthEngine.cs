using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Funciones sueltas del sintetizador (blep y smf de la maqueta). Lógica pura.
public static class SynthMath
{
	public const double Tau = 6.2832;   // 2π redondeado, como la maqueta

	// Corrección polyBLEP de una sierra en la fase t (0–1) con paso dt
	public static double Blep(double t, double dt)
	{
		if (t < dt)
		{
			t /= dt;
			return t + t - t * t - 1;
		}
		if (t > 1 - dt)
		{
			t = (t - 1) / dt;
			return t * t + t + t + 1;
		}
		return 0;
	}

	// smoothstep con x limitado a 0–1
	public static double Smooth(double x)
	{
		x = x < 0 ? 0 : x > 1 ? 1 : x;
		return x * x * (3 - 2 * x);
	}

	// Curva de tono cv (1b, 4.5): 0,3·S + 0,7·S² hasta 1; por encima, 1 + 0,9·(S − 1)
	public static double PitchCurve(double s) => s <= 1 ? 0.3 * s + 0.7 * s * s : 1 + 0.9 * (s - 1);

	// Frecuencia base fF de un motor (1b, 4.5)
	public static double BaseFrequency(SynthVariant v, double cv, double boost, double t) =>
		(v.Low + (v.High - v.Low) * cv) * (1 + 0.04 * boost) * (1 + 0.004 * Math.Sin(t * 2.3));

	// Suavizado con constante de tiempo τ: x + (objetivo − x) · (1 − e^(−dt/τ))
	public static double Follow(double x, double target, double tau, double dt) => x + (target - x) * (1 - Math.Exp(-dt / tau));
}

// Un motor sintético (spec docs/sonido-1b-motores-sinteticos.md, 4.6 y 4.7; clase Eng de la maqueta, portada tal cual
// para los dos algoritmos del 5-B): los valores de cada bloque (Block) y la muestra (Sample). Sin basura. Lógica pura.
public sealed class SynthEngine
{
	private readonly double _sr;
	private readonly Biquad _lpT = new();
	private readonly Biquad _roarBP = new();
	private readonly double[] _o = new double[4];
	private double _tb;

	// Del bloque
	private double _d, _drive, _fmI, _fw, _whG;

	public SynthVariant Variant { get; }
	public double Gain { get; private set; }   // g

	public SynthEngine(double sampleRate, SynthVariant variant)
	{
		_sr = sampleRate;
		Variant = variant;
	}

	// pitch multiplica fF (en los rivales, su desafinado y el Doppler; en tu nave, 1)
	public void Block(double s, double u, double cv, double thr, double bon, double t, double pitch = 1)
	{
		SynthVariant v = Variant;
		double sr = _sr;
		double load = 0.55 + 0.45 * thr;
		double fF = SynthMath.BaseFrequency(v, cv, bon, t) * pitch;
		_d = fF / sr;
		_lpT.Set(BiquadType.LowPass, (v.Lp0 + v.Lp1 * u) * load * (1 + 0.3 * bon), v.Q, 0, sr);
		if (v.Kind == SynthKind.Burner)
			_roarBP.Set(BiquadType.BandPass, fF, 4, 0, sr);
		_fmI = 1 + 3.2 * u * load + bon;
		_fw = 7 + 18 * u;
		_drive = v.Drive * (0.65 + 0.35 * thr);
		_whG = SynthMath.Smooth((s - 0.3) / 0.7);
		Gain = v.Gain * (0.72 + 0.28 * thr) * (1 + 0.2 * bon);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Sample(double w, double b)
	{
		double[] o = _o;
		const double T = SynthMath.Tau;
		double d = _d, drive = _drive;
		double y;
		if (Variant.Kind == SynthKind.Burner)
		{
			_tb += (w - _tb) * 0.003;
			o[1] += d * 7; if (o[1] >= 1) o[1] -= 1;
			y = _lpT.Process(b * 1.8) * (0.7 + 8 * _tb) + _roarBP.Process(w) * 0.8 + 0.02 * _whG * Math.Sin(T * o[1]);
			y = Math.Tanh(y * drive);
		}
		else
		{
			o[0] += d; if (o[0] >= 1) o[0] -= 1;
			o[1] += d * 1.5; if (o[1] >= 1) o[1] -= 1;
			o[2] += d * 0.5; if (o[2] >= 1) o[2] -= 1;
			o[3] += _fw / _sr; if (o[3] >= 1) o[3] -= 1;
			y = Math.Sin(T * o[0] + _fmI * Math.Sin(T * o[1])) + 0.6 * Math.Sin(T * o[2]);
			y *= 1 - 0.22 * (0.5 + 0.5 * Math.Sin(T * o[3]));
			y = _lpT.Process(Math.Tanh(y * drive * 0.7));
		}
		return y;
	}
}
