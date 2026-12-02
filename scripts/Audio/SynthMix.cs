namespace Vectory.Audio;

// Mezcla del sonido del motor de los rivales (spec docs/sonido-3-motores-naves.md, 9): volumen general de su
// sintetizador y su nivel y alcance en el mundo. Sale del Inspector (bloque «Sintetizador» del Player). Tu nave usa
// EngineRecipe. Datos puros.
public sealed class SynthMix
{
	// El de tu nave (EngineRecipe.Master)
	public float Master = 1f;

	// Rivales: volumen (1 = 100 %, el de la maqueta) y distancia (m) hasta la que suenan enteros; más lejos caen como
	// alcance / d. El volumen va al bus EngineRivals. Con el 5-B eran ×4,8 y 10 m (decisión del usuario: todo ruido grave,
	// casi no se oía) y en parrilla iban unos 17 dB por encima de tu motor; el núcleo, casi tonal, destaca mucho más con la
	// misma energía. Con ×1, 5 m, el volumen de conjunto y el ralentí quedan unos 13 dB por debajo, y un adelantamiento a
	// 4 m suena como tu motor. Luego, ×1,4 (+3 dB, decisión del usuario: sin el siseo del empuje se perdían un poco).
	public float RivalVolume = 1.4f;
	public float RivalReach = 5f;

	// Al ralentí, en segundo plano: volumen de un rival parado, que llega a 1 a RivalIdleSpeed de su punta
	public float RivalIdleLevel = 0.5f;
	public float RivalIdleSpeed = 0.3f;

	// Que el grupo de rivales suene como el más fuerte de ellos, no como la suma (RivalVoiceGroup)
	public bool RivalGroup = true;

	public static SynthMix Default => new();
}
