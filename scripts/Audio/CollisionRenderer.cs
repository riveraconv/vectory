using System;
using System.Collections.Generic;
using System.Threading;

namespace Vectory.Audio;

// Cálculo de los golpes de choque fuera de la mezcla (spec docs/sonido-8-choques.md, 3.1): como LandingRenderer, un hilo
// propio (en segundo plano, creado una vez) los calcula con CollisionGenerator y la mezcla los recoge cuando están
// (TryTake); la spec admite hasta 30 ms. Hilo aparte del aterrizaje: los dos juntos pasarían de ese margen. Cada plaza es
// una voz de golpe (tu nave tiene dos, barrera y naves), con tres búferes de 4 s reservados al crearla: el que suena, el que
// se funde (5 ms, al llegar uno más fuerte) y el que se calcula; nunca se reescribe uno de los dos primeros. Si una plaza
// pide dos golpes antes de recoger el primero, vale el último. Sin hilo (threaded false, para las pruebas) se calcula en
// Request. Al arrancar el hilo calcula uno en vacío para que el JIT no retrase el primer golpe. Sin basura al chocar.
// Lógica pura.
public sealed class CollisionRenderer : IDisposable
{
	private const int Buffers = 3;

	private sealed class Slot
	{
		public readonly float[][] Buffers = new float[CollisionRenderer.Buffers][];
		public bool Pending;
		public HitSoundKind Kind;
		public HitSoundLevel Level;
		public double G, K;
		public int Seed;
		public bool Cockpit;                          // tu vista al pedirlo (el fuerte entre naves, F2 o F3; 1.2)
		public bool Wreck, ReadyWreck;                // el golpe de un siniestro: se calcula igual y lo nota quien lo reproduce
		public int Ready = -1, ReadyLength;           // calculado y sin recoger; −1 sin nada
		public int Playing = -1, Fading = -1;          // los que no se pueden reescribir
		public bool Rendering;
		public int Cancel;                             // Cancel sube el número: lo que se calculaba ya no se entrega
	}

	private readonly double _sr;
	private readonly CollisionGenerator _generator;
	private readonly List<Slot> _slots = new();
	private readonly object _lock = new();
	private readonly AutoResetEvent _wake;
	private readonly Thread _thread;
	private volatile bool _disposed;

	public CollisionRenderer(double sampleRate, int slots = 1, bool threaded = true)
	{
		_sr = sampleRate;
		_generator = new CollisionGenerator(sampleRate);
		for (int i = 0; i < slots; i++)
			AddSlot();
		if (!threaded)
			return;
		_wake = new AutoResetEvent(false);
		_thread = new Thread(Run) { IsBackground = true, Name = "CollisionRenderer" };
		_thread.Start();
	}

	public CollisionGenerator Generator => _generator;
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

	// Otra plaza, con sus tres búferes (al montar la carrera, no al chocar); devuelve su número
	public int AddSlot()
	{
		var slot = new Slot();
		int capacity = CollisionGenerator.Capacity(_sr);
		for (int i = 0; i < Buffers; i++)
			slot.Buffers[i] = new float[capacity];
		lock (_lock)
		{
			_slots.Add(slot);
			return _slots.Count - 1;
		}
	}

	// Pide para la plaza un golpe de ese tipo y nivel, con G y k, su semilla y tu vista (cabina o no) al pedirlo
	public void Request(int slot, HitSoundKind kind, HitSoundLevel level, double g, double k, int seed, bool cockpit = false,
		bool wreck = false)
	{
		if (_disposed)
			return;
		lock (_lock)
		{
			Slot s = _slots[slot];
			s.Kind = kind;
			s.Level = level;
			s.G = g;
			s.K = k;
			s.Seed = seed;
			s.Cockpit = cockpit;
			s.Wreck = wreck;
			s.Pending = true;
		}
		if (_thread == null)
			RenderPending();
		else
			_wake.Set();
	}

	// Si la plaza tiene un golpe calculado, lo entrega (pasa a ser el que suena; el que sonaba, el que se funde)
	public bool TryTake(int slot, out float[] buffer, out int length) => TryTake(slot, out buffer, out length, out _);

	// wreck: si se pidió como el de un siniestro
	public bool TryTake(int slot, out float[] buffer, out int length, out bool wreck)
	{
		lock (_lock)
		{
			Slot s = _slots[slot];
			wreck = s.ReadyWreck;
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

	// Recolocación, F10, salir: lo pedido o a medio calcular en la plaza ya no se entrega
	public void Cancel(int slot)
	{
		lock (_lock)
		{
			Slot s = _slots[slot];
			s.Pending = false;
			s.Ready = -1;
			s.Cancel++;
		}
	}

	public void CancelAll()
	{
		lock (_lock)
			for (int i = 0; i < _slots.Count; i++)
			{
				Slot s = _slots[i];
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
		// Uno en vacío (el más largo) para el JIT, en un búfer que aún no suena: sin entregarlo
		float[] warm;
		lock (_lock)
			warm = _slots.Count > 0 ? _slots[0].Buffers[Buffers - 1] : new float[CollisionGenerator.Capacity(_sr)];
		_generator.Render(HitSoundKind.Barrier, HitSoundLevel.Strong, 1, warm);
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
		HitSoundKind kind;
		HitSoundLevel level;
		double g, k;
		int seed, index = -1, cancel;
		bool cockpit, wreck;
		lock (_lock)
		{
			for (int i = 0; i < _slots.Count && s == null; i++)
				if (_slots[i].Pending)
					s = _slots[i];
			if (s == null)
				return false;
			s.Pending = false;
			kind = s.Kind;
			level = s.Level;
			g = s.G;
			k = s.K;
			seed = s.Seed;
			cockpit = s.Cockpit;
			wreck = s.Wreck;
			cancel = s.Cancel;
			for (int i = 0; i < Buffers; i++)
				if (i != s.Playing && i != s.Fading)
					index = i;
			s.Rendering = true;
			if (s.Ready == index)
				s.Ready = -1;
		}
		int length = _generator.Render(kind, level, g, k, seed, s.Buffers[index], cockpit);
		lock (_lock)
		{
			s.Rendering = false;
			if (cancel == s.Cancel)
			{
				s.Ready = index;
				s.ReadyLength = length;
				s.ReadyWreck = wreck;
			}
		}
		return true;
	}
}
