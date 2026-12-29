using System.Runtime.CompilerServices;

namespace Vectory.Audio;

// Generador aleatorio rápido con semilla para el sintetizador (spec docs/sonido-1b-motores-sinteticos.md, 4.1):
// xorshift32, uno por nave. Sustituye a Math.random() de la maqueta. Lógica pura.
public sealed class SynthRandom
{
	private uint _state;

	public SynthRandom(int seed)
	{
		Reseed(seed);
	}

	// Vuelve a empezar con otra semilla, sin crear otro generador
	public void Reseed(int seed)
	{
		_state = (uint)seed;
		if (_state == 0)
			_state = 0x9E3779B9u;
	}

	// Uniforme en 0…1
	public double Next()
	{
		uint x = _state;
		x ^= x << 13;
		x ^= x >> 17;
		x ^= x << 5;
		_state = x;
		return (x >> 8) * (1.0 / 16777216.0);
	}

	// Uniforme en −1…1
	public double NextSigned() => Next() * 2.0 - 1.0;

	// n valores en −scale…scale, los mismos que NextSigned uno a uno
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void Fill(double[] output, int n, double scale)
	{
		uint x = _state;
		for (int i = 0; i < n; i++)
		{
			x ^= x << 13;
			x ^= x >> 17;
			x ^= x << 5;
			output[i] = ((x >> 8) * (1.0 / 16777216.0) * 2.0 - 1.0) * scale;
		}
		_state = x;
	}
}
