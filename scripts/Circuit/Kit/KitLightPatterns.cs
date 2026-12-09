using System;

namespace Vectory.Circuit;

// Parpadeo propio de las luces de la barrera (decisión del usuario en la etapa 3 de circuito-suelo-pianos-barrera: todas
// encendidas en toda la vuelta, cada una con su ritmo, haya nave o no). Lo leen igual los shaders (vectory_blink) y las
// luces reales: tienen que ir a la par.
public sealed class KitBlinkSettings
{
	public float Period = 1.6f;   // s de un ciclo
	public float Duty = 0.72f;    // parte del ciclo encendida
	public float Fade = 0.18f;    // s de fundido al encender y al apagar
	public float Low = 0f;        // brillo apagada (0–1)
}

// Fórmulas de las luces animadas del kit (spec docs/circuito-suelo-pianos-barrera.md, 7 y 4.4), puras. Los shaders del
// kit (kit_common.gdshaderinc) hacen las mismas cuentas; aquí están para probarlas y para las luces reales.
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
	public const float GoldenStep = 0.618034f;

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

	// Desfase de la luz n.º index de un lado (los dos lados, a medio ciclo): vecinas nunca a la par
	public static float BlinkPhase(int index, bool left) => Fract(index * GoldenStep + (left ? 0.5f : 0f));

	// Brillo de una luz con su desfase: encendida Duty del ciclo, con fundidos de Fade s; de Low a 1
	public static float Blink(float time, float phase, KitBlinkSettings settings)
	{
		settings ??= new KitBlinkSettings();
		float period = MathF.Max(0.05f, settings.Period);
		float f = Math.Clamp(settings.Fade / period, 1e-4f, 0.5f);
		float duty = Math.Clamp(settings.Duty, f, 1f - f);
		float u = Fract(time / period + phase);
		float on = SmoothStep(0f, f, u) * (1f - SmoothStep(duty, duty + f, u));
		return settings.Low + (1f - settings.Low) * on;
	}

	// Difuminado de las luces de la barrera con la velocidad (m/s): 0 hasta from, 1 desde to, en curva suave. Con 1, las
	// luces reales de alrededor de tu nave ya se han apagado y todas son las pintadas, estiradas a lo largo
	public static float SpeedBlur(float speed, float from, float to)
	{
		if (to <= from)
			return speed >= to ? 1f : 0f;
		return SmoothStep(from, to, MathF.Abs(speed));
	}

	private static float Sq(float x) => x * x;

	private static float Fract(float x) => x - MathF.Floor(x);

	private static float SmoothStep(float a, float b, float x)
	{
		float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}
