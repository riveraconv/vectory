using System;

namespace Vectory.Circuit;

// Luces animadas del túnel 2.0 (spec docs/circuito-tunel-wipeout.md, 5.2), puras. KitEmissive (kit_emissive.gdshader,
// patrones 8–11) hace las mismas cuentas sobre s = UV2.x y vectory_time; aquí están para probarlas. Con e(x) = exp(−x²):
// cometas p = e((fract((s − 190·t) / 150) − 0,5) / 0,03), latido el de TunnelBeat, respiración 0,5 + 0,5·sen(2,5·t +
// 0,15·s) y seguidilla p = e((fract(1,4·t − s / 90) − 0,5) / 0,07). Intensidad I = base + amplitud · p y color C · I
// mezclado hacia blanco en el pico (Peak).
public static class TunnelLightPatterns
{
	// Número de patrón en KitEmissive
	public const int CometPattern = 8;
	public const int BeatPattern = 9;
	public const int BreathPattern = 10;
	public const int ChasePattern = 11;

	public const float CometSpeed = 190f;     // m/s
	public const float CometSpacing = 150f;   // m entre cometas
	public const float CometWidth = 0.03f;    // de la fase (unos 9 m)
	public const float CometBase = 1.3f;
	public const float CometAmplitude = 3.2f;

	public const float BeatBase = 1.6f;
	public const float BeatAmplitude = 0.4f;

	public const float BreathRate = 2.5f;     // rad/s
	public const float BreathScale = 0.15f;   // rad/m
	public const float BreathBase = 1.6f;
	public const float BreathAmplitude = 0.25f;

	public const float ChaseRate = 1.4f;      // ciclos por segundo
	public const float ChaseLength = 90f;     // m de s por ciclo
	public const float ChaseWidth = 0.07f;
	public const float ChaseBase = 0.5f;
	public const float ChaseAmplitude = 3.5f;

	public const float PeakDivisor = 6f;      // mezcla hacia blanco: clamp(A · p / 6, 0, 0,4)
	public const float PeakMax = 0.4f;

	public static float Comet(float s, float time, float speed = CometSpeed, float spacing = CometSpacing, float width = CometWidth) =>
		E((Fract((s - speed * time) / MathF.Max(spacing, 1e-3f)) - 0.5f) / MathF.Max(width, 1e-4f));

	public static float Beat(float s, float time, float speed = TunnelBeat.DefaultSpeed, float frequency = TunnelBeat.DefaultFrequency) =>
		TunnelBeat.Beat(TunnelBeat.Phase(time, s, MathF.Max(speed, 1e-3f), frequency));

	public static float Breath(float s, float time, float rate = BreathRate, float scale = BreathScale) =>
		0.5f + 0.5f * MathF.Sin(rate * time + scale * s);

	public static float Chase(float s, float time, float rate = ChaseRate, float length = ChaseLength, float width = ChaseWidth) =>
		E((Fract(rate * time - s / MathF.Max(length, 1e-3f)) - 0.5f) / MathF.Max(width, 1e-4f));

	// I = base + amplitud · p
	public static float Intensity(float baseIntensity, float amplitude, float p) => baseIntensity + amplitude * p;

	// Cuánto va hacia blanco (C · 0,4 + 0,6) en el pico
	public static float Peak(float amplitude, float p) => Math.Clamp(amplitude * p / PeakDivisor, 0f, PeakMax);

	private static float E(float x) => MathF.Exp(-x * x);

	private static float Fract(float x) => x - MathF.Floor(x);
}
