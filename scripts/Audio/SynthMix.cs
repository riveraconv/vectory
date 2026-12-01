namespace Vectory.Audio;

// Capas del sintetizador, con los índices de la maqueta (spec docs/sonido-1b-motores-sinteticos.md, 5)
public static class SynthLayer
{
	public const int Plane = 0;      // motor avión · AFTERBURNER
	public const int Thruster = 1;
	public const int Air = 2;        // silbido
	public const int Boost = 3;
	public const int AntiGrav = 4;
	public const int Ship = 5;       // motor nave · ANTIGRAV
	public const int Count = 6;
}

// Mezcla del sonido del motor (spec docs/sonido-1c-motor-5b.md, 1): encendido y volumen de cada capa (1 = 100 %) y el
// volumen general. Sale del Inspector (bloque «Sintetizador» del Player); la usan tu nave y los rivales. Datos puros.
public sealed class SynthMix
{
	public readonly bool[] Layers = { true, true, true, true, true, true };
	// Motor avión al 60 % y silbido al 50 %, no al 120 % y al 100 % de la spec (decisión del usuario: AFTERBURNER, casi todo
	// ruido, ensuciaba el resto del espectro)
	public readonly float[] Volumes = { 0.6f, 0.7f, 0.5f, 1f, 1f, 0.75f };
	public float Master = 0.7f;

	// Rivales: volumen (1 = 100 %) y distancia (m) hasta la que suenan enteros; más lejos caen como
	// alcance / d. Más que la maqueta (1 y unos 5,7 m): con esos valores casi no se oían (decisión del usuario, ×4,8 ≈ +13,6 dB).
	// El volumen va al bus EngineRivals.
	public float RivalVolume = 4.8f;
	public float RivalReach = 10f;

	public static SynthMix Default => new();
}
