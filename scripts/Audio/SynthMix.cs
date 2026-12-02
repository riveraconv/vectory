namespace Vectory.Audio;

// Capas del sintetizador de los rivales, combo 5-B (spec docs/sonido-1b-motores-sinteticos.md, 5). El silbido, el boost
// y la antigravedad se quitaron con docs/sonido-3-motores-naves.md (etapa 2): los rivales no los usaban.
public static class SynthLayer
{
	public const int Plane = 0;      // motor avión · AFTERBURNER
	public const int Thruster = 1;
	public const int Ship = 2;       // motor nave · ANTIGRAV
	public const int Count = 3;
}

// Mezcla del sonido del motor de los rivales (spec docs/sonido-1c-motor-5b.md, 1): encendido y volumen de cada capa
// (1 = 100 %) y el volumen general. Sale del Inspector (bloque «Sintetizador» del Player). Tu nave usa EngineRecipe.
// Datos puros.
public sealed class SynthMix
{
	public readonly bool[] Layers = { true, true, true };
	// Motor avión al 60 %, no al 120 % de la spec (decisión del usuario: AFTERBURNER, casi todo ruido, ensuciaba el
	// resto del espectro)
	public readonly float[] Volumes = { 0.6f, 0.7f, 0.75f };
	public float Master = 0.7f;

	// Rivales: volumen (1 = 100 %) y distancia (m) hasta la que suenan enteros; más lejos caen como
	// alcance / d. Más que la maqueta (1 y unos 5,7 m): con esos valores casi no se oían (decisión del usuario, ×4,8 ≈ +13,6 dB).
	// El volumen va al bus EngineRivals.
	public float RivalVolume = 4.8f;
	public float RivalReach = 10f;

	public static SynthMix Default => new();
}
