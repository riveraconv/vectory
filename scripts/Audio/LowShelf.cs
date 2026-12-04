using System;

namespace Vectory.Audio;

// Graves del túnel (spec docs/sonido-9-tuneles.md, 2.2): el lowshelf de Web Audio (RBJ, pendiente S = 1). Con 0 dB deja
// pasar la señal tal cual, muestra a muestra igual (sin cuentas), pero sigue guardando la historia para entrar sin salto.
// Los coeficientes se recalculan solo cuando cambian la ganancia o la frecuencia (por bloque). Sin basura. Lógica pura.
public sealed class LowShelf
{
	private readonly double _sr;
	private double _b0 = 1, _b1, _b2, _a1, _a2;
	private double _x1, _x2, _y1, _y2;
	private double _gainDb, _frequency = -1;
	private bool _flat = true;

	public LowShelf(double sampleRate)
	{
		_sr = sampleRate;
	}

	public double GainDb => _gainDb;

	public void Set(double frequency, double gainDb)
	{
		if (gainDb == _gainDb && frequency == _frequency)
			return;
		_gainDb = gainDb;
		_frequency = frequency;
		_flat = gainDb == 0;
		if (_flat)
			return;
		double a = Math.Pow(10, gainDb / 40);
		double w = 2 * Math.PI * Math.Min(frequency, _sr * 0.45) / _sr;
		double c = Math.Cos(w);
		double alpha = Math.Sin(w) / 2 * Math.Sqrt(2);
		double k = 2 * Math.Sqrt(a) * alpha;
		double a0 = (a + 1) + (a - 1) * c + k;
		_b0 = a * ((a + 1) - (a - 1) * c + k) / a0;
		_b1 = 2 * a * ((a - 1) - (a + 1) * c) / a0;
		_b2 = a * ((a + 1) - (a - 1) * c - k) / a0;
		_a1 = -2 * ((a - 1) + (a + 1) * c) / a0;
		_a2 = ((a + 1) + (a - 1) * c - k) / a0;
	}

	public void SetGain(double gainDb) => Set(_frequency < 0 ? 110 : _frequency, gainDb);

	public double Process(double x)
	{
		double y = _flat ? x : _b0 * x + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
		_x2 = _x1;
		_x1 = x;
		_y2 = _y1;
		_y1 = y;
		return y;
	}

	public void Clear()
	{
		_x1 = _x2 = _y1 = _y2 = 0;
	}
}
