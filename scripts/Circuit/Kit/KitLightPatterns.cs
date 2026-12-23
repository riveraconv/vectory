using System;

namespace Vectory.Circuit;

// Fórmulas de las luces animadas del kit (spec docs/circuito-suelo-pianos-barrera.md, 7 y 4.4), puras. Los shaders del
// kit (kit_common.gdshaderinc) hacen las mismas cuentas; aquí están para probarlas.
public static class KitLightPatterns
{
	public const float WaveLead = 10f;     // m: el pico de la ola va por delante de tu nave
	public const float WaveWidth = 26f;
	public const float SweepRate = 2.2f;   // barridos por segundo
	public const float SweepLength = 45f;  // m de s por barrido
	public const float SweepBase = 0.7f;
	public const float SweepPeak = 2.2f;
	public const float SweepWidth = 0.07f;
	public const float CrestBase = 2.2f;
	public const float CrestBeatHz = 0.8f;

	// s − s_tuya, envuelta a ± media vuelta
	public static float WrapDelta(float s, float ship, float lapLength)
	{
		float ds = s - ship;
		if (lapLength <= 0f)
			return ds;
		ds -= MathF.Floor(ds / lapLength + 0.5f) * lapLength;
		return ds;
	}

	// 7.1: I = base + ola · exp(−((ds − 10) / 26)²)
	public static float Wave(float ds, float baseIntensity, float wave) =>
		baseIntensity + wave * MathF.Exp(-Sq((ds - WaveLead) / WaveWidth));

	// 7.2: f = fract(2,2 · t − s / 45)
	public static float SweepPhase(float time, float s) => Fract(SweepRate * time - s / SweepLength);

	// 7.2: I = 0,7 + 2,2 · exp(−((f − 0,5) / 0,07)²)
	public static float Sweep(float f) => SweepBase + SweepPeak * MathF.Exp(-Sq((f - 0.5f) / SweepWidth));

	// 15.1.3: barrido del holograma, el de 7.2 × su intensidad (1,2)
	public const float HoloIntensity = 1.2f;
	public static float HoloSweep(float f, float intensity = HoloIntensity) => Sweep(f) * intensity;

	// 4.4: 2,2 × (1,2 + 0,3 · sen(2π · 0,8 · t))
	public static float CrestBeat(float time) => CrestBase * (1.2f + 0.3f * MathF.Sin(2f * MathF.PI * CrestBeatHz * time));

	private static float Sq(float x) => x * x;

	private static float Fract(float x) => x - MathF.Floor(x);
}
