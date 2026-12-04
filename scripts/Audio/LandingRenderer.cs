using System;
using System.Collections.Generic;
using System.Threading;

namespace Vectory.Audio;

// Cálculo del aterrizaje fuera de la mezcla (spec docs/sonido-7-aterrizaje.md v2.0, 2.2): el fuerte tarda unos 7 ms en
// C#, demasiado para el frame en el que se aterriza, así que un hilo propio (en segundo plano, creado una vez) lo calcula
// con LandingGenerator y la mezcla lo recoge cuando está (TryTake), unos milisegundos después; la spec admite hasta 30 ms.
// Una plaza por nave (tu nave tiene su renderer con una; los rivales comparten uno, una plaza cada uno, AddSlot), cada
// una con tres búferes reservados al crearla: el que suena, el que se funde (5 ms) y el que se calcula; nunca se reescribe
// uno de los dos primeros. Si una plaza pide dos aterrizajes antes de recoger el primero, vale el último. Sin hilo
// (threaded false, para las pruebas) se calcula en Request. Al arrancar el hilo calcula uno en vacío para que el JIT no
// retrase el primer aterrizaje. Sin basura al aterrizar. Lógica pura.
public sealed class LandingRenderer : IDisposable
{
	private const int Buffers = 3;

	private sealed class Slot
	{
		public readonly float[][] Buffers = new float[LandingRenderer.Buffers][];
		public bool Pending;
		public double G, K, Sc;
		public int Seed;
		public int Ready = -1, ReadyLength;           // calculado y sin recoger; −1 sin nada
		public int Playing = -1, Fading = -1;          // los que no se pueden reescribir
		public bool Rendering;
		public int Cancel;                             // Cancel sube el número: lo que se calculaba ya no se entrega
	}

	private readonly double _sr;
	private readonly LandingGenerator _generator;
	private readonly List<Slot> _slots = new();
	private readonly object _lock = new();
	private readonly AutoResetEvent _wake;
	private readonly Thread _thread;
	private volatile bool _disposed;

	public LandingRenderer(double sampleRate, int slots = 1, bool threaded = true)
	{
		_sr = sampleRate;
		_generator = new LandingGenerator(sampleRate);
		for (int i = 0; i < slots; i++)
			AddSlot();
		if (!threaded)
			return;
		_wake = new AutoResetEvent(false);
		_thread = new Thread(Run) { IsBackground = true, Name = "LandingRenderer" };
		_thread.Start();
	}

	public LandingGenerator Generator => _generator;
	public int Slots { get { lock (_lock) return _slots.Count; } }
	public bool Busy
	{
		get
		{
			lock (_lock)
			{
				for (int i = 0; i < _slots.Count; i++)
					if (_slots[i].Pending || _slots[i].Rendering)
						return true;
				return false;
			}
		}
	}

	// Otra plaza, con sus tres búferes (al montar la carrera, no al aterrizar); devuelve su número
	public int AddSlot()
	{
		var slot = new Slot();
		int capacity = LandingGenerator.Capacity(_sr);
		for (int i = 0; i < Buffers; i++)
			slot.Buffers[i] = new float[capacity];
		lock (_lock)
		{
			_slots.Add(slot);
			return _slots.Count - 1;
		}
	}

	// Pide para la plaza un aterrizaje de volumen g, brillo k y roce sc con su semilla (sin roce en suave: sc 0)
	public void Request(int slot, double g, double k, double sc, int seed)
	{
		if (_disposed)
			return;
		lock (_lock)
		{
			Slot s = _slots[slot];
			s.G = g;
			s.K = k;
			s.Sc = sc;
			s.Seed = seed;
			s.Pending = true;
		}
		if (_thread == null)
			RenderPending();
		else
			_wake.Set();
	}

	// Lo mismo con el nivel y los ajustes de la receta; None no pide nada
	public void Request(int slot, LandingSoundLevel level, EngineRecipe r, int seed)
	{
		if (level == LandingSoundLevel.None)
			return;
		int li = (int)level - 1;
		double sc = level == LandingSoundLevel.Soft ? 0 : Math.Max(0, (double)r.LandingScrape[li]);
		Request(slot, r.LandingG[li], r.LandingK[li], sc, seed);
	}

	public void Request(LandingSoundLevel level, EngineRecipe r, int seed) => Request(0, level, r, seed);

	// Si la plaza tiene un aterrizaje calculado, lo entrega (pasa a ser el que suena; el que sonaba, el que se funde)
	public bool TryTake(int slot, out float[] buffer, out int length)
	{
		lock (_lock)
		{
			Slot s = _slots[slot];
			if (s.Ready < 0)
			{
				buffer = null;
				length = 0;
				return false;
			}
			s.Fading = s.Playing;
			s.Playing = s.Ready;
			buffer = s.Buffers[s.Ready];
			length = s.ReadyLength;
			s.Ready = -1;
			return true;
		}
	}

	public bool TryTake(out float[] buffer, out int length) => TryTake(0, out buffer, out length);

	// Recolocación, F10, salir: lo pedido o a medio calcular en la plaza ya no se entrega
	public void Cancel(int slot = 0)
	{
		lock (_lock)
		{
			Slot s = _slots[slot];
			s.Pending = false;
			s.Ready = -1;
			s.Cancel++;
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
		// Uno en vacío (el fuerte) para el JIT, en un búfer que aún no suena: sin entregarlo
		float[] warm;
		lock (_lock)
			warm = _slots.Count > 0 ? _slots[0].Buffers[Buffers - 1] : new float[LandingGenerator.Capacity(_sr)];
		_generator.Render(0.65, 0.75, 0.6, 1, warm);
		while (!_disposed)
		{
			_wake.WaitOne();
			while (!_disposed && RenderPending())
			{
			}
		}
	}

	// Calcula lo pedido en una plaza, si hay algo; devuelve si ha calculado
	private bool RenderPending()
	{
		Slot s = null;
		double g, k, sc;
		int seed, index = -1, cancel;
		lock (_lock)
		{
			for (int i = 0; i < _slots.Count && s == null; i++)
				if (_slots[i].Pending)
					s = _slots[i];
			if (s == null)
				return false;
			s.Pending = false;
			g = s.G;
			k = s.K;
			sc = s.Sc;
			seed = s.Seed;
			cancel = s.Cancel;
			for (int i = 0; i < Buffers; i++)
				if (i != s.Playing && i != s.Fading)
					index = i;
			s.Rendering = true;
			if (s.Ready == index)
				s.Ready = -1;
		}
		int length = _generator.Render(g, k, sc, seed, s.Buffers[index]);
		lock (_lock)
		{
			s.Rendering = false;
			if (cancel == s.Cancel)
			{
				s.Ready = index;
				s.ReadyLength = length;
			}
		}
		return true;
	}
}
