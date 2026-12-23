using System;
using Vectory.Circuit;

namespace Vectory.Ship;

// Sombra de contacto de una nave (spec docs/circuito-luz-naves.md, 4): cuánto se ve y cómo crece según su altura, y
// cuánto hay que subirla para que un piano no la corte. La altura h es la de la nave por encima de la de vuelo. Puro.
public readonly record struct ContactShadow
{
	public ContactShadow() { }

	public float Opacity { get; init; } = 0.95f;      // en vuelo normal
	public float FadeHeight { get; init; } = 9f;      // m: a esta altura ya no se ve
	public float GrowHeight { get; init; } = 5f;      // m: a esta altura mide el doble
	public float DayFactor { get; init; } = 0.75f;    // × en las ambientaciones de día

	public float OpacityAt(float h, bool night) =>
		FadeHeight <= 0f ? 0f : Opacity * Math.Clamp(1f - MathF.Max(0f, h) / FadeHeight, 0f, 1f) * (night ? 1f : DayFactor);

	public float ScaleAt(float h) => GrowHeight <= 0f ? 1f : 1f + MathF.Max(0f, h) / GrowHeight;

	// La altura del piano más alto que pisa una sombra de width × length m, centrada en (s, lateral) y girada: along y
	// across son las partes del rumbo de la nave a lo largo de la pista y hacia su derecha (unitario)
	public static float KerbLift(TrackVisualSurface surface, float s, float lateral, float width, float length, float along,
		float across)
	{
		if (surface == null || surface.Count == 0)
			return 0f;
		float a = MathF.Abs(along), c = MathF.Abs(across);
		float halfS = (a * length + c * width) * 0.5f;
		float halfLateral = (a * width + c * length) * 0.5f;
		return surface.MaxExtra(s, halfS, lateral - halfLateral, lateral + halfLateral);
	}
}
