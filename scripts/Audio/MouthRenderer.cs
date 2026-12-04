using System;
using System.Collections.Generic;
using System.Threading;

namespace Vectory.Audio;

// Cálculo del golpe de boca de los túneles fuera de la mezcla (spec docs/sonido-9-tuneles.md, 5), como LandingRenderer:
// un hilo propio (en segundo plano, creado una vez) lo calcula con MouthGenerator y la mezcla lo recoge cuando está
// (TryTake). Una plaza por nave, cada una con tres búferes de 0,75 s reservados al crearla: el que suena, el que se funde
// (5 ms) y el que se calcula; nunca se reescribe uno de los dos primeros. Si una plaza pide dos golpes antes de recoger el
// primero, vale el último. Sin hilo (threaded false, para las pruebas) se calcula en Request. Al arrancar el hilo calcula
// uno en vacío para que el JIT no retrase el primero. Sin basura al cruzar una boca. Lógica pura.
public sealed class MouthRenderer : IDisposable
{
	private const int Buffers = 3;

	private sealed class Slot
	{
		public readonly float[][] Buffers = new float[MouthRenderer.Buffers][];
		public bool Pending;
		public bool Enter;
		public double K, Amp;
		public int Seed;
		public int Ready = -1, ReadyLength;           // calculado y sin recoger; −1 sin nada
		public int Playing = -1, Fading = -1;          // los que no se pueden reescribir
		public bool Rendering;
		public int Cancel;                             // Cancel sube el número: lo que se calculaba ya no se entrega
	}

	private readonly double _sr;
	private readonly MouthGenerator _generator;
	private readonly List<Slot> _slots = new();
	private readonly object _lock = new();
	private readonly AutoResetEvent _wake;
	private readonly Thread _thread;
	private volatile bool _disposed;

	public MouthRenderer(double sampleRate, int slots = 1, bool threaded = true)
	{
		_sr = sampleRate;
		_generator = new MouthGenerator(sampleRate);
		for (int i = 0; i < slots; i++)
			AddSlot();
		if (!threaded)
			return;
		_wake = new AutoResetEvent(false);
		_thread = new Thread(Run) { IsBackground = true, Name = "MouthRenderer" };
		_thread.Start();
	}

	// Otra plaza, con sus tres búferes (al montar la carrera); devuelve su número
	public int AddSlot()
	{
		var slot = new Slot();
		int capacity = MouthGenerator.Capacity(_sr);
		for (int i = 0; i < Buffers; i++)
			slot.Buffers[i] = new float[capacity];
		lock (_lock)
		{
			_slots.Add(slot);
			return _slots.Count - 1;
		}
	}

	// Pide para la plaza el golpe de entrada (enter) o de salida, con k, amplitud y semilla
	public void Request(int slot, bool enter, double k, double amp, int seed)
	{
		if (_disposed)
			return;
		lock (_lock)
		{
			Slot s = _slots[slot];
			s.Enter = enter;
			s.K = k;
			s.Amp = amp;
			s.Seed = seed;
			s.Pending = true;
		}
		if (_thread == null)
			RenderPending();
		else
			_wake.Set();
	}

	// Si la plaza tiene un golpe calculado, lo entrega (pasa a ser el que suena; el que sonaba, el que se funde)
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

	// F10, RESTART, salir: lo pedido o a medio calcular en la plaza ya no se entrega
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
		// Uno en vacío para el JIT, en un búfer que aún no suena: sin entregarlo
		float[] warm;
		lock (_lock)
			warm = _slots.Count > 0 ? _slots[0].Buffers[Buffers - 1] : new float[MouthGenerator.Capacity(_sr)];
		_generator.Render(false, 1, 1, 1, warm);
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
		bool enter;
		double k, amp;
		int seed, index = -1, cancel;
		lock (_lock)
		{
			for (int i = 0; i < _slots.Count && s == null; i++)
				if (_slots[i].Pending)
					s = _slots[i];
			if (s == null)
				return false;
			s.Pending = false;
			enter = s.Enter;
			k = s.K;
			amp = s.Amp;
			seed = s.Seed;
			cancel = s.Cancel;
			for (int i = 0; i < Buffers; i++)
				if (i != s.Playing && i != s.Fading)
					index = i;
			s.Rendering = true;
			if (s.Ready == index)
				s.Ready = -1;
		}
		int length = _generator.Render(enter, k, amp, seed, s.Buffers[index]);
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
