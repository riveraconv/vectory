using System;
using System.Numerics;

namespace Vectory.Circuit;

public sealed class KerbContactSettings
{
	public float Lateral = 16.6f;     // m del eje hacia el lado del piano: desde aquí se pisa (17,2 − 0,6)
	public float RiseTime = 0.04f;    // s: τ de subida del contacto
	public float FallTime = 0.17f;    // s: τ de bajada
}

// Contacto de una nave con los pianos (spec docs/circuito-suelo-pianos-barrera.md, 8.3): pisa si está en el suelo, dentro
// de un tramo de piano y a Lateral m o más del eje hacia ese lado. Hit, de 0 a 1, lo sigue suavizado como en la maqueta
// (h += (objetivo − h) · min(1, dt / τ) en cada paso). Side: el del último piano pisado. Uno por nave. Lógica pura.
public sealed class KerbContact
{
	private readonly KerbContactSettings _settings;

	public KerbContact(KerbContactSettings settings = null) => _settings = settings ?? new KerbContactSettings();

	public float Hit { get; private set; }
	public bool OnKerb { get; private set; }
	public KitSide Side { get; private set; } = KitSide.Right;

	public void Update(TrackVisualSurface kerbs, float s, float lateral, bool airborne, float dt)
	{
		OnKerb = !airborne && kerbs != null && MathF.Abs(lateral) >= _settings.Lateral && kerbs.InSpan(s, lateral, out _);
		if (OnKerb)
			Side = lateral >= 0f ? KitSide.Right : KitSide.Left;
		float target = OnKerb ? 1f : 0f;
		float tau = target > Hit ? _settings.RiseTime : _settings.FallTime;
		float k = tau > 0f ? MathF.Min(1f, dt / tau) : 1f;
		Hit += (target - Hit) * k;
		if (Hit < 1e-4f && !OnKerb)
			Hit = 0f;
	}

	public void Reset()
	{
		Hit = 0f;
		OnKerb = false;
	}
}

// Vibración al pisar el piano (8.3): de la cámara (solo tu nave) y del casco (todas). a = hit × amplitud; time, el reloj
// de la nave (no avanza en pausa). Lógica pura.
public static class KerbShake
{
	public const float DefaultAmplitude = 0.045f;   // m

	// Cámara: (de lado 0,6 · a · sen(61 t), arriba a · sen(83 t)). scale: 1 en persecución; en cabina, 0,5 × COCKPIT SHAKE
	public static Vector2 Camera(float hit, float time, float amplitude, float scale = 1f)
	{
		float a = hit * amplitude * scale;
		if (a <= 0f)
			return Vector2.Zero;
		return new Vector2(0.6f * a * MathF.Sin(61f * time), a * MathF.Sin(83f * time));
	}

	// Casco: arriba 0,6 · a · sen(90 t)
	public static float Hull(float hit, float time, float amplitude)
	{
		float a = hit * amplitude;
		return a <= 0f ? 0f : 0.6f * a * MathF.Sin(90f * time);
	}
}
