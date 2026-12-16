namespace Vectory.Circuit;

// El generador de la maqueta de las ambientaciones (designs/circuito-luz-ambiente.html, rng): Park–Miller,
// s = s · 16807 mod (2³¹ − 1), y devuelve s / (2³¹ − 1). Semilla 0 = 1, como allí. Misma semilla, misma serie que la
// maqueta, así las estrellas y la lluvia salen iguales. Sin Godot.
public sealed class MockupRandom
{
	private const long Modulus = 2147483647L;
	private const long Multiplier = 16807L;

	private long _state;

	public MockupRandom(int seed)
	{
		long s = (uint)seed;
		_state = s == 0 ? 1 : s;
	}

	// En (0, 1)
	public double Next()
	{
		_state = _state * Multiplier % Modulus;
		return (double)_state / Modulus;
	}
}
