using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// El compresor de la maqueta a la salida de tu motor (spec docs/sonido-4-nucleo2-firma.md, decisión del usuario: que suene
// exactamente como la maqueta, que acaba en un DynamicsCompressorNode de Web Audio con umbral −14 dB, ratio 4 y el resto de
// serie: knee 30 dB, ataque 3 ms, relajación 250 ms). Curva estática la de Chromium: lineal hasta el umbral, curva
// exponencial en el knee con pendiente 1/ratio al final, 1/ratio por encima, y makeup (1 / ganancia a 0 dB)^0,6 (+0,59 dB
// con estos valores, el medido en la maqueta). Detector de pico ligado entre los dos canales, con ataque y relajación de un
// polo (aproximación: Chromium tiene su propia curva de relajación). La curva se evalúa cada 32 muestras, como Chromium.
// Sin el retardo de 6 ms de Chromium (solo retrasa). Sin basura. Lógica pura.
public sealed class BrowserCompressor
{
	private const int Division = 32;

	private readonly double _sr;
	private readonly double _t, _kt, _ktDb, _ykDb, _ratio, _k, _makeup;
	private readonly double _envAttack, _envRelease, _gainAttack, _gainRelease;
	private double _env, _gain;

	public BrowserCompressor(double sampleRate, double thresholdDb = -14, double kneeDb = 30, double ratio = 4,
		double attack = 0.003, double release = 0.25)
	{
		_sr = sampleRate;
		_ratio = ratio;
		_t = DbToLin(thresholdDb);
		_ktDb = thresholdDb + kneeDb;
		_kt = DbToLin(_ktDb);
		_k = SolveK();
		_ykDb = LinToDb(Knee(_kt));
		_makeup = Math.Pow(1 / Curve(1), 0.6);
		_envAttack = 1 - Math.Exp(-1 / (attack * sampleRate));
		_envRelease = 1 - Math.Exp(-1 / (release * sampleRate));
		_gainAttack = 1 - Math.Exp(-Division / (attack * sampleRate));
		_gainRelease = 1 - Math.Exp(-Division / (release * sampleRate));
		_gain = _makeup;
	}

	public double Makeup => _makeup;
	public double Gain => _gain;   // ganancia actual, con el makeup

	// Ganancia estática (con el makeup) para un pico de x (lineal)
	public double StaticGain(double x) => x <= 1e-9 ? _makeup : Curve(x) / x * _makeup;

	// Comprime los dos canales en su sitio
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void Process(float[] left, float[] right, int n)
	{
		double env = _env, gain = _gain;
		for (int start = 0; start < n; start += Division)
		{
			int end = Math.Min(n, start + Division);
			double g0 = gain;
			for (int i = start; i < end; i++)
			{
				double x = Math.Max(Math.Abs(left[i]), Math.Abs(right[i]));
				env += (x - env) * (x > env ? _envAttack : _envRelease);
			}
			double target = StaticGain(env);
			gain += (target - gain) * (target < gain ? _gainAttack : _gainRelease);
			double step = (gain - g0) / (end - start);
			for (int i = start; i < end; i++)
			{
				double gi = g0 + step * (i - start + 1);
				left[i] = (float)(left[i] * gi);
				right[i] = (float)(right[i] * gi);
			}
		}
		_env = env;
		_gain = gain;
	}

	private double Knee(double x) => x < _t ? x : _t + (1 - Math.Exp(-_k * (x - _t))) / _k;

	private double Curve(double x) => x < _kt ? Knee(x) : DbToLin(_ykDb + (LinToDb(x) - _ktDb) / _ratio);

	// k tal que la pendiente (en dB) al final del knee sea 1/ratio, por búsqueda geométrica como Chromium
	private double SolveK()
	{
		double lo = 0.1, hi = 10000, k = 5;
		for (int i = 0; i < 40; i++)
		{
			double x2 = _kt * 1.001;
			double y = KneeK(_kt, k), y2 = KneeK(x2, k);
			double slope = (LinToDb(y2) - LinToDb(y)) / (LinToDb(x2) - LinToDb(_kt));
			if (slope < 1 / _ratio)
				hi = k;
			else
				lo = k;
			k = Math.Sqrt(lo * hi);
		}
		return k;
	}

	private double KneeK(double x, double k) => x < _t ? x : _t + (1 - Math.Exp(-k * (x - _t))) / k;

	private static double DbToLin(double db) => Math.Pow(10, db / 20);
	private static double LinToDb(double x) => 20 * Math.Log10(x);
}
