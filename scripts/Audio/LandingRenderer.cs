using System;
using System.Collections.Generic;
using System.Threading;

namespace Vectory.Audio;

// Cálculo del aterrizaje fuera de la mezcla (spec docs/sonido-7-aterrizaje.md v3.0, 2.2): tarda varios ms, demasiado
// para el frame en el que se aterriza, así que un hilo propio (en segundo plano, creado una vez) lo calcula con
// CollisionGenerator.RenderLanding (el golpe medio entre naves, v3.0) y la mezcla lo recoge cuando está (TryTake), unos milisegundos después; la spec admite hasta 30 ms.
// Una plaza por nave (tu nave tiene su renderer con una; los rivales comparten uno, una plaza cada uno, AddSlot), cada
// una con tres búferes de 3 s reservados al crearla (el aterrizaje dura 2,97 s): el que suena, el que se funde (5 ms) y el que se calcula; nunca se reescribe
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
		public LandingSoundLevel Level;
		public double G, K;
		public double Volume = 1, ReadyVolume = 1;    // no entra en el cálculo: lo aplica quien lo reproduce
		public int Seed;
		public int Ready = -1, ReadyLength;           // calculado y sin recoger; −1 sin nada
		public int Playing = -1, Fading = -1;          // los que no se pueden reescribir
		public bool Rendering;
		public int Cancel;                             // Cancel sube el número: lo que se calculaba ya no se entrega
	}

	private readonly double _sr;
	public const double BufferSeconds = 3;
	private readonly CollisionGenerator _generator;
	private readonly List<Slot> _slots = new();
	private readonly object _lock = new();
	private readonly AutoResetEvent _wake;
	private readonly Thread _thread;
	private volatile bool _disposed;

	public LandingRenderer(double sampleRate, int slots = 1, bool threaded = true)
	{
		_sr = sampleRate;
		_generator = new CollisionGenerator(sampleRate);
		for (int i = 0; i < slots; i++)
			AddSlot();
		if (!threaded)
			return;
		_wake = new AutoResetEvent(false);
		_thread = new Thread(Run) { IsBackground = true, Name = "LandingRenderer" };
		_thread.Start();
	}

	public CollisionGenerator Generator => _generator;
	public static int Capacity(double sampleRate) => (int)Math.Ceiling(sampleRate * BufferSeconds);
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
		int capacity = Capacity(_sr);
		for (int i = 0; i < Buffers; i++)
			slot.Buffers[i] = new float[capacity];
		lock (_lock)
		{
			_slots.Add(slot);
			return _slots.Count - 1;
		}
	}

	// Pide para la plaza un aterrizaje de ese nivel con volumen g y brillo k y su semilla (el suave, sin roce ni siseo). volume: lo
	// que se le aplica después (las caídas de un siniestro)
	public void Request(int slot, LandingSoundLevel level, double g, double k, int seed, double volume = 1)
	{
		if (_disposed || level == LandingSoundLevel.None)
			return;
		lock (_lock)
		{
			Slot s = _slots[slot];
			s.Level = level;
			s.G = g;
			s.K = k;
			s.Seed = seed;
			s.Volume = volume;
			s.Pending = true;
		}
		if (_thread == null)
			RenderPending();
		else
			_wake.Set();
	}

	// Lo mismo con el nivel y los ajustes de la receta; None no pide nada
	public void Request(int slot, LandingSoundLevel level, EngineRecipe r, int seed, double volume = 1)
	{
		if (level == LandingSoundLevel.None)
			return;
		int li = (int)level - 1;
		Request(slot, level, r.LandingG[li], r.LandingK[li], seed, volume);
	}

	public void Request(LandingSoundLevel level, EngineRecipe r, int seed) => Request(0, level, r, seed);

	// Si la plaza tiene un aterrizaje calculado, lo entrega (pasa a ser el que suena; el que sonaba, el que se funde)
	public bool TryTake(int slot, out float[] buffer, out int length) => TryTake(slot, out buffer, out length, out _);

	public bool TryTake(int slot, out float[] buffer, out int length, out double volume)
	{
		lock (_lock)
		{
			Slot s = _slots[slot];
			volume = s.ReadyVolume;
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
			warm = _slots.Count > 0 ? _slots[0].Buffers[Buffers - 1] : new float[Capacity(_sr)];
		_generator.RenderLanding(LandingSoundLevel.Strong, 0.65, 0.75, 1, warm);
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
		LandingSoundLevel level;
		double g, k, volume;
		int seed, index = -1, cancel;
		lock (_lock)
		{
			for (int i = 0; i < _slots.Count && s == null; i++)
				if (_slots[i].Pending)
					s = _slots[i];
			if (s == null)
				return false;
			s.Pending = false;
			level = s.Level;
			g = s.G;
			k = s.K;
			seed = s.Seed;
			volume = s.Volume;
			cancel = s.Cancel;
			for (int i = 0; i < Buffers; i++)
				if (i != s.Playing && i != s.Fading)
					index = i;
			s.Rendering = true;
			if (s.Ready == index)
				s.Ready = -1;
		}
		int length = _generator.RenderLanding(level, g, k, seed, s.Buffers[index]);
		lock (_lock)
		{
			s.Rendering = false;
			if (cancel == s.Cancel)
			{
				s.Ready = index;
				s.ReadyLength = length;
				s.ReadyVolume = volume;
			}
		}
		return true;
	}
}
