using System;

namespace Vectory.Audio;

// Reloj de la salida de tu nave: si ya suena y la muestra suya que suena ahora (empujadas − las que aún esperan en su
// generador). Hasta que suena, los rivales no se alinean con ella
public interface ITunnelClock
{
	bool Running { get; }
	long Playhead { get; }
}

// Envíos de los rivales al efecto del túnel (spec docs/sonido-9-tuneles.md, 4.3): un búfer en anillo contado en muestras
// de la salida de tu nave. Cada rival suma su envío en la posición de tu nave que le toca (Write, con el desfase que le da
// Offset) y tu nave lo lee y lo vacía Latency muestras por detrás de lo que llena (Read), así que lo de los rivales del
// mismo tramo de tiempo ya está. Los rivales se llenan antes que tu nave en cada frame. Lo que llega tarde (ya leído) o
// demasiado pronto (fuera del anillo) se pierde. Sin Godot y sin basura. Lógica pura.
public sealed class TunnelSendBus
{
	public const int Size = 16384;          // muestras del anillo (≈ 0,34 s a 48 kHz)
	public const int Latency = 1024;        // tu nave lee esto por detrás de lo que llena (≈ 21 ms a 48 kHz)
	public const int ResyncSamples = 512;   // desfase que cambia más que esto: se vuelve a medir (tirón, generador vacío);
	                                        // menos que Latency, para que un desfase mal medido no deje el envío tarde
	private const int Mask = Size - 1;

	private readonly float[] _ring = new float[Size];
	private long _read;   // primera posición sin leer: lo de antes ya se leyó

	// La salida de tu nave (EngineSynthView); sin ella, los rivales no mandan nada
	public ITunnelClock Clock { get; set; }

	public long ReadPosition => _read;

	// El desfase de un rival frente a tu nave (posición de tu nave − posición del rival que suena ahora): se queda el que
	// tenía salvo que cambie más de ResyncSamples, para que sus posiciones sigan seguidas, sin huecos ni solapes
	public static long Offset(long current, bool synced, long ownPlayhead, long listenerPlayhead)
	{
		long measured = listenerPlayhead - ownPlayhead;
		return synced && Math.Abs(measured - current) <= ResyncSamples ? current : measured;
	}

	// Suma n muestras de source desde position (de tu nave)
	public void Write(long position, float[] source, int n)
	{
		for (int i = 0; i < n; i++)
		{
			long p = position + i;
			if (p < _read || p >= _read + Size)
				continue;
			_ring[(int)(p & Mask)] += source[i];
		}
	}

	// Saca n muestras desde position a target (lo que no hay, 0) y las vacía. Si salta hacia delante, lo saltado se borra
	public void Read(long position, float[] target, int n)
	{
		if (position > _read)
		{
			long skip = Math.Min(position - _read, Size);
			for (long p = _read; p < _read + skip; p++)
				_ring[(int)(p & Mask)] = 0f;
			_read = position;
		}
		for (int i = 0; i < n; i++)
		{
			long p = position + i;
			if (p < _read || p >= _read + Size)
			{
				target[i] = 0f;
				continue;
			}
			int k = (int)(p & Mask);
			target[i] = _ring[k];
			_ring[k] = 0f;
		}
		if (position + n > _read)
			_read = position + n;
	}

	// F10, RESTART: todo a 0
	public void Reset()
	{
		Array.Clear(_ring);
	}
}
