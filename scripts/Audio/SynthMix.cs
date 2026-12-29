namespace Vectory.Audio;

// Mezcla del sonido del motor de los rivales (spec docs/sonido-3-motores-naves.md, 9): volumen general de su
// sintetizador y su nivel y alcance en el mundo. Sale del Inspector (bloque «Sintetizador» del Player). Tu nave usa
// EngineRecipe. Datos puros.
public sealed class SynthMix
{
	// El de tu nave (EngineRecipe.Master)
	public float Master = 1f;

	// Adelanto del sonido sobre el reproductor, s (GeneratorLead), para tu nave y los rivales: lo que tarda en oírse lo que
	// se dispara. Menos, antes se oye; demasiado poco, cortes si un frame tarda más que esto
	public float AudioLead = GeneratorLead.DefaultSeconds;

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

	// Capas de los rivales (spec docs/sonido-5-rivales-completos.md, 11; bloque «Rivales» de la maqueta): 1 = 100 %; a 0 no
	// se calculan. El resto de valores salen de la receta de tu nave
	public float RivalCoreLayer = 1f;       // rcore: núcleo (soplo), × 0,87
	public float RivalThrustLayer = 1f;     // rthr: empuje, 0,075·g
	public float RivalAntiGravLayer = 1f;   // rag2: núcleo 2 antigravedad, × 0,87
	public float RivalPassLayer = 1f;       // rpass: soplido al pasar
	public float RivalKickLayer = 1f;       // rkick: golpe al retomar el gas, con su eco y su pop, × 0,87
	public float RivalSignatureLayer = 1f;  // rsig: firma de la nave, × 0,87
	public float RivalEventsLayer = 1f;     // revt: tsik de BLADE y quejido de HAMMER, × 0,87
	public float RivalTail = 0.87f;         // cola del boost (sonido-6, 5): × sobre la de tu nave (la maqueta, sin el 0,87)
	public float RivalLanding = 1f;         // aterrizaje (sonido-7, 5): × sobre el de tu nave, sin tanh (la spec, 0,87 con él; decisión del usuario)
	public float RivalLandingFar = 0.7f;   // aterrizaje de lejos: × (d / RivalReach)^esto (0, sin compensar la distancia)
	public float RivalCollision = 1f;      // golpes de choque y roce (sonido-8, 6): × sobre los de tu nave, como el aterrizaje (sin tanh, con la ley de lejos)
	public float RivalWall = 1f;           // rwall: soplido de muros (sonido-10, 6), × el volumen de tu cámara
	public float RivalKerb = 1f;           // rkerb: pianos (circuito-suelo-pianos-barrera 15.2.4), × el volumen de tu cámara
	public float RivalHover = 0.5f;        // idle: zumbido, thrusters y vapor, × sobre los de tu nave (naves-7-idle 6.3)
	// Doppler (receta.rDop): 1 = el real; fac = clamp(1 + (real − 1)·esto; 0,6; 1,6)
	public float RivalDoppler = 1f;
	// Gas y freno retenidos para el sonido (RivalDriveHold), s
	public float RivalGasHold = RivalDriveHold.DefaultGasHold;
	public float RivalBrakeHold = RivalDriveHold.DefaultBrakeHold;

	public static SynthMix Default => new();
}
