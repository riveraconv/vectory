using System;
using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Filtro de cabina de lo que pasa fuera de la nave (decisión del usuario en docs/sonido-7-aterrizaje.md: golpes, roces y
// demás, oídos desde cabina, con filtro): realce de graves a 120 Hz y paso bajo, como la vista de cabina de la maqueta
// designs/sonido-aterrizaje.html. Al cambiar de vista entra y sale en mezcla (τ 0,05 s, en rampa dentro de cada bloque);
// fuera de cabina, ya asentado, deja pasar la señal tal cual (sin filtros: igual muestra a muestra que sin él). Sin basura.
// Lógica pura.
public sealed class CabinFilter
{
	private const double Tau = 0.05;
	private const double ShelfFrequency = 120;
	private const double ShelfQ = 0.70710678118654752;   // pendiente S = 1, la de Web Audio
	private static readonly double LowPassQ = Math.Pow(10, 1 / 20.0);   // 1 dB de Web Audio (la de serie)
	private const double Snap = 1e-4;

	private readonly double _sr;
	private readonly Biquad _shelf = new(), _lp = new();
	private double _from, _step, _cutoff = -1, _shelfDb = double.NaN;
	private bool _running;

	public CabinFilter(double sampleRate)
	{
		_sr = sampleRate;
	}

	// De 0 (fuera) a 1 (en cabina), suavizado
	public double Amount { get; private set; }

	// Al empezar cada bloque de n muestras: hacia la vista de ahora, con el corte y el realce del Inspector
	public void Block(int n, bool cockpit, double cutoff, double shelfDb)
	{
		double a0 = Amount;
		double a1 = SynthMath.Follow(a0, cockpit ? 1 : 0, Tau, n / _sr);
		if (!cockpit && a1 < Snap)
			a1 = 0;
		Amount = a1;
		_from = a0;
		_step = n > 0 ? (a1 - a0) / n : 0;
		if (a0 <= 0 && a1 <= 0)
		{
			_running = false;
			return;
		}
		if (!_running)
		{
			_shelf.Clear();
			_lp.Clear();
			_running = true;
		}
		if (cutoff != _cutoff || shelfDb != _shelfDb)
		{
			_cutoff = cutoff;
			_shelfDb = shelfDb;
			_shelf.Set(BiquadType.LowShelf, ShelfFrequency, ShelfQ, shelfDb, _sr);
			_lp.Set(BiquadType.LowPass, cutoff, LowPassQ, 0, _sr);
		}
	}

	// Sin señal de fuera en este bloque: los filtros se vacían (no se quedan arrastrando restos) y empiezan de cero
	public void Idle()
	{
		if (!_running)
			return;
		_shelf.Clear();
		_lp.Clear();
	}

	// La muestra i del bloque
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public double Process(double x, int i)
	{
		if (!_running)
			return x;
		double a = _from + _step * (i + 1);
		double wet = _lp.Process(_shelf.Process(x));
		return x + (wet - x) * a;
	}
}
