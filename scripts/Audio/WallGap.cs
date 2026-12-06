using System;

namespace Vectory.Audio;

// Distancia al muro para el soplido (spec docs/sonido-10-muros.md, 3): metros entre el costado de la nave y la barrera más
// cercana y de qué lado está. La barrera se mide donde está de verdad (BarrierOffset, medio ancho de pista + 0,5 m; decisión
// del usuario en el inventario), así que gap 0 es justo el contacto. Lateral positivo = derecha, como BarrierCollision.
// Lógica pura.
public static class WallGap
{
	public const float Far = 1000f;   // sin suelo debajo (en el aire) o sin pista: lejos de todo

	// Metros hasta la barrera más cercana; negativo vale 0
	public static float Gap(float lateral, float barrierOffset, float shipHalfWidth) =>
		MathF.Max(0f, barrierOffset - MathF.Abs(lateral) - shipHalfWidth);

	// −1 si el muro cercano es el izquierdo y +1 si es el derecho (en el sentido de la marcha)
	public static int Side(float lateral) => lateral < 0f ? -1 : 1;
}
