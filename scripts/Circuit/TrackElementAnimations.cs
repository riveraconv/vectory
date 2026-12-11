using System;

namespace Vectory.Circuit;

// Animaciones de los elementos del circuito (spec docs/elementos-circuito.md, 11): tiempo → brillo / mezcla con blanco.
// Lógica pura: los nodos solo pasan el resultado a sus materiales.

// Destello de un pórtico (meta y checkpoints): al dispararlo sube al pico y vuelve al brillo base en
// "duration" s con caída cuadrática (rápida al principio y suave al final). Volver a dispararlo lo reinicia.
public sealed class GateFlash
{
	private readonly float _duration;
	private readonly float _baseBrightness;
	private readonly float _peakBrightness;
	private readonly float _peakWhite;
	private float _elapsed;
	private bool _active;

	public GateFlash(float duration, float baseBrightness, float peakBrightness, float peakWhite)
	{
		_duration = MathF.Max(0.001f, duration);
		_baseBrightness = baseBrightness;
		_peakBrightness = peakBrightness;
		_peakWhite = peakWhite;
	}

	// 1 en el disparo, 0 al terminar
	public float Level
	{
		get
		{
			if (!_active)
				return 0f;
			float k = 1f - _elapsed / _duration;
			return k > 0f ? k * k : 0f;
		}
	}

	public float Brightness => _baseBrightness + (_peakBrightness - _baseBrightness) * Level;

	// Cuánto se mezcla el color con blanco (0 = color normal)
	public float WhiteMix => _peakWhite * Level;

	public void Trigger()
	{
		_active = true;
		_elapsed = 0f;
	}

	public void Update(float delta)
	{
		if (!_active || delta <= 0f)
			return;
		_elapsed += delta;
		if (_elapsed >= _duration)
			_active = false;
	}
}

// Latido del túnel (spec docs/circuito-tunel.md, 4.3; circuito-tunel-wipeout, 5.2): el beatC de la maqueta, dos golpes
// (el segundo al 60 %) por ciclo. Lo calcula el patrón 9 de kit_emissive.gdshader (línea del techo) y lo usan las luces
// reales del túnel (TunnelLightLayout); aquí, la misma fórmula para probarla.
public static class TunnelBeat
{
	public const float DefaultSpeed = 250f;      // m/s: lo que avanza el latido por el túnel
	public const float DefaultFrequency = 1.1f;  // ciclos por segundo

	// Fase del ciclo en el instante "time" a "s" m de la entrada
	public static float Phase(float time, float s, float speed = DefaultSpeed, float frequency = DefaultFrequency)
	{
		float x = (time - s / speed) * frequency;
		return x - MathF.Floor(x);
	}

	// beat = e(f / 0,05) + 0,6 · e((f − 0,2) / 0,05) + e((f − 1) / 0,05), con e(x) = exp(−x²)
	public static float Beat(float f) => E(f / 0.05f) + 0.6f * E((f - 0.2f) / 0.05f) + E((f - 1f) / 0.05f);

	private static float E(float x) => MathF.Exp(-x * x);
}

// Ola de los chevrons: se repite "frequency" veces por segundo con un desfase de un ciclo cada "cycleLength" m,
// así avanza en el sentido de la marcha. Pico gaussiano estrecho (0 lejos de la ola, 1 en su centro).
public static class ChevronWave
{
	public const float BaseBrightness = 0.55f;
	public const float PeakBrightness = 2.15f;
	public const float PeakWhite = 0.4f;

	public static float Glow(float time, float distanceFromStart, float frequency, float cycleLength)
	{
		float phase = time * frequency - distanceFromStart / MathF.Max(0.001f, cycleLength);
		phase -= MathF.Floor(phase);
		float x = (phase - 0.1f) / 0.09f;
		return MathF.Exp(-x * x);
	}

	public static float Brightness(float glow) => BaseBrightness + (PeakBrightness - BaseBrightness) * glow;
}

// Latido suave: brillo entre min y max con una frecuencia en Hz
public static class Heartbeat
{
	public static float Brightness(float time, float frequency, float min, float max)
	{
		float k = 0.5f + 0.5f * MathF.Sin(2f * MathF.PI * frequency * time);
		return min + (max - min) * k;
	}
}

// Estado del semáforo de la meta a partir de la secuencia de salida: luces encendidas y destello cian del GO
// (1 en la salida, 0 a los "flashDuration" s, con caída cuadrática). Después todo queda apagado.
public readonly struct StartLightsState
{
	public readonly int LightsOn;
	public readonly float GoFlash;

	public StartLightsState(int lightsOn, float goFlash)
	{
		LightsOn = lightsOn;
		GoFlash = goFlash;
	}

	public static StartLightsState From(StartSequence sequence, float flashDuration)
	{
		if (sequence == null)
			return new StartLightsState(0, 0f);
		if (!sequence.HasStarted)
			return new StartLightsState(sequence.LightsOn, 0f);

		float k = 1f - (float)(sequence.Elapsed - sequence.GoTime) / MathF.Max(0.001f, flashDuration);
		return new StartLightsState(0, k > 0f ? k * k : 0f);
	}
}

// Marcas de parrilla: opacidad 1 hasta el GO y 0 a los "fadeTime" s; ya no vuelven
public static class GridMarksFade
{
	// timeSinceGo: null antes de la salida
	public static float Opacity(double? timeSinceGo, float fadeTime)
	{
		if (!timeSinceGo.HasValue || timeSinceGo.Value <= 0)
			return 1f;
		if (fadeTime <= 0f)
			return 0f;
		return Math.Clamp(1f - (float)timeSinceGo.Value / fadeTime, 0f, 1f);
	}

	// Tiempo desde el GO de una secuencia de salida (null si no hay o aún no se ha dado)
	public static double? TimeSinceGo(StartSequence sequence)
	{
		if (sequence == null || !sequence.HasStarted)
			return null;
		return sequence.Elapsed - sequence.GoTime;
	}
}

// Texto que se ve un tiempo: aparece en "fadeIn" s y se desvanece en los últimos "fadeOut" s
public static class TimedDisplay
{
	public static float Opacity(float elapsed, float visibleTime, float fadeIn, float fadeOut)
	{
		if (elapsed < 0f || elapsed >= visibleTime)
			return 0f;
		float a = fadeIn > 0f ? MathF.Min(1f, elapsed / fadeIn) : 1f;
		float remaining = visibleTime - elapsed;
		if (fadeOut > 0f && remaining < fadeOut)
			a = MathF.Min(a, remaining / fadeOut);
		return a;
	}
}
