using System;
using System.Threading;

namespace Vectory.Audio;

// Cálculo del aterrizaje fuera de la mezcla (spec docs/sonido-7-aterrizaje.md v2.0, 2.2): el fuerte tarda unos 7 ms en
// C#, demasiado para el frame en el que se aterriza, así que un hilo propio (uno por nave, en segundo plano, creado una
// vez) lo calcula con LandingGenerator y la mezcla lo recoge cuando está (TryTake), unos milisegundos después; la spec
// admite hasta 30 ms. Tres búferes reservados al crearlo: el que suena, el que se funde (5 ms) y el que se calcula; nunca
// se reescribe uno de los dos primeros. Si llegan dos aterrizajes antes de recoger el primero, vale el último. Sin hilo
// (threaded false, para las pruebas) se calcula en Request. Al crearse, calcula uno en vacío para que el JIT no retrase el
// primer aterrizaje. Sin basura al aterrizar. Lógica pura.
public sealed class LandingRenderer : IDisposable
{
	private const int Buffers = 3;

	private readonly LandingGenerator _generator;
	private readonly float[][] _buffers = new float[Buffers][];
	private readonly object _lock = new();
	private readonly AutoResetEvent _wake;
	private readonly Thread _thread;
	private volatile bool _disposed;

	// Lo pedido (bajo _lock)
	private bool _pending;
	private double _g, _k, _sc;
	private int _seed;
	// Lo calculado y aún sin recoger (bajo _lock): búfer y muestras; −1 sin nada
	private int _ready = -1, _readyLength;
	// Los que no se pueden reescribir (bajo _lock): el que suena y el que se funde
	private int _playing = -1, _fading = -1, _rendering = -1;
	private int _cancel;   // Cancel sube el número: lo que se estaba calculando antes ya no se entrega

	public LandingRenderer(double sampleRate, bool threaded = true)
	{
		_generator = new LandingGenerator(sampleRate);
		int capacity = LandingGenerator.Capacity(sampleRate);
		for (int i = 0; i < Buffers; i++)
			_buffers[i] = new float[capacity];
		if (!threaded)
			return;
		_wake = new AutoResetEvent(false);
		_thread = new Thread(Run) { IsBackground = true, Name = "LandingRenderer" };
		_thread.Start();
	}

	public LandingGenerator Generator => _generator;
	public bool Busy { get { lock (_lock) return _pending || _rendering >= 0; } }

	// Pide un aterrizaje de volumen g, brillo k y roce sc con su semilla (sin roce en suave: sc 0)
	public void Request(double g, double k, double sc, int seed)
	{
		lock (_lock)
		{
			_g = g;
			_k = k;
			_sc = sc;
			_seed = seed;
			_pending = true;
		}
		if (_thread == null)
			RenderPending();
		else
			_wake.Set();
	}

	// Lo mismo con el nivel y los ajustes de la receta; None no pide nada
	public void Request(LandingSoundLevel level, EngineRecipe r, int seed)
	{
		if (level == LandingSoundLevel.None)
			return;
		int li = (int)level - 1;
		double sc = level == LandingSoundLevel.Soft ? 0 : Math.Max(0, (double)r.LandingScrape[li]);
		Request(r.LandingG[li], r.LandingK[li], sc, seed);
	}

	// Si hay un aterrizaje calculado, lo entrega (pasa a ser el que suena; el que sonaba, el que se funde)
	public bool TryTake(out float[] buffer, out int length)
	{
		lock (_lock)
		{
			if (_ready < 0)
			{
				buffer = null;
				length = 0;
				return false;
			}
			_fading = _playing;
			_playing = _ready;
			buffer = _buffers[_ready];
			length = _readyLength;
			_ready = -1;
			return true;
		}
	}

	// Recolocación, F10, salir: lo pedido o a medio calcular ya no se entrega
	public void Cancel()
	{
		lock (_lock)
		{
			_pending = false;
			_ready = -1;
			_cancel++;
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
		// Uno en vacío (el fuerte) para el JIT: sin entregarlo
		_generator.Render(0.65, 0.75, 0.6, 1, _buffers[0]);
		while (!_disposed)
		{
			_wake.WaitOne();
			while (!_disposed && RenderPending())
			{
			}
		}
		_wake.Dispose();
	}

	// Calcula lo pedido, si hay algo; devuelve si ha calculado
	private bool RenderPending()
	{
		double g, k, sc;
		int seed, index = -1, cancel;
		lock (_lock)
		{
			if (!_pending)
				return false;
			_pending = false;
			g = _g;
			k = _k;
			sc = _sc;
			seed = _seed;
			cancel = _cancel;
			for (int i = 0; i < Buffers; i++)
				if (i != _playing && i != _fading)
					index = i;
			_rendering = index;
			if (_ready == index)
				_ready = -1;
		}
		int length = _generator.Render(g, k, sc, seed, _buffers[index]);
		lock (_lock)
		{
			_rendering = -1;
			if (cancel == _cancel)
			{
				_ready = index;
				_readyLength = length;
			}
		}
		return true;
	}
}
