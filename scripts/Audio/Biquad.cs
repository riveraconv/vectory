using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

public enum BiquadType
{
	LowPass,
	HighPass,
	BandPass,   // pico de 0 dB
	LowShelf,
	HighShelf,
	Peaking     // campana: gainDb en la frecuencia, con su Q
}

// Filtro biquad de la «Audio EQ Cookbook» (spec docs/sonido-1b-motores-sinteticos.md, 4.3; clase BQ de la maqueta
// designs/sonido-motor-sintetico.html, portada tal cual, en double como JavaScript). La frecuencia se limita a
// 10 Hz – 0,45·sr. Lógica pura.
public sealed class Biquad
{
	private double _b0 = 1, _b1, _b2, _a1, _a2;
	private double _x1, _x2, _y1, _y2;

	public void Set(BiquadType type, double frequency, double q, double gainDb, double sampleRate)
	{
		double a = Math.Pow(10.0, gainDb / 40.0);
		double w = 2.0 * Math.PI * Math.Min(Math.Max(frequency, 10.0), sampleRate * 0.45) / sampleRate;
		double c = Math.Cos(w), sn = Math.Sin(w), al = sn / (2.0 * q);
		double b0, b1, b2, a0, a1, a2;
		switch (type)
		{
			case BiquadType.LowPass:
				b0 = (1 - c) / 2; b1 = 1 - c; b2 = b0; a0 = 1 + al; a1 = -2 * c; a2 = 1 - al;
				break;
			case BiquadType.HighPass:
				b0 = (1 + c) / 2; b1 = -(1 + c); b2 = b0; a0 = 1 + al; a1 = -2 * c; a2 = 1 - al;
				break;
			case BiquadType.BandPass:
				b0 = al; b1 = 0; b2 = -al; a0 = 1 + al; a1 = -2 * c; a2 = 1 - al;
				break;
			case BiquadType.Peaking:
				b0 = 1 + al * a; b1 = -2 * c; b2 = 1 - al * a; a0 = 1 + al / a; a1 = -2 * c; a2 = 1 - al / a;
				break;
			case BiquadType.LowShelf:
			{
				double k = 2 * Math.Sqrt(a) * al;
				b0 = a * ((a + 1) - (a - 1) * c + k); b1 = 2 * a * ((a - 1) - (a + 1) * c); b2 = a * ((a + 1) - (a - 1) * c - k);
				a0 = (a + 1) + (a - 1) * c + k; a1 = -2 * ((a - 1) + (a + 1) * c); a2 = (a + 1) + (a - 1) * c - k;
				break;
			}
			default:
			{
				double k = 2 * Math.Sqrt(a) * al;
				b0 = a * ((a + 1) + (a - 1) * c + k); b1 = -2 * a * ((a - 1) + (a + 1) * c); b2 = a * ((a + 1) + (a - 1) * c - k);
				a0 = (a + 1) - (a - 1) * c + k; a1 = 2 * ((a - 1) - (a + 1) * c); a2 = (a + 1) - (a - 1) * c - k;
				break;
			}
		}
		_b0 = b0 / a0; _b1 = b1 / a0; _b2 = b2 / a0; _a1 = a1 / a0; _a2 = a2 / a0;
	}

	public double Process(double x)
	{
		double y = _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
		_x2 = _x1; _x1 = x; _y2 = _y1; _y1 = y;
		return y;
	}

	// Lo mismo, n muestras de una vez y en el mismo búfer: en Debug, llamar muestra a muestra cuesta varias veces más
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void Process(double[] x, int n)
	{
		double b0 = _b0, b1 = _b1, b2 = _b2, a1 = _a1, a2 = _a2, x1 = _x1, x2 = _x2, y1 = _y1, y2 = _y2;
		for (int i = 0; i < n; i++)
		{
			double v = x[i], y = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
			x2 = x1; x1 = v; y2 = y1; y1 = y;
			x[i] = y;
		}
		_x1 = x1; _x2 = x2; _y1 = y1; _y2 = y2;
	}

	public void Clear()
	{
		_x1 = _x2 = _y1 = _y2 = 0;
	}
}
