using System;

namespace Vectory.Ship;

// El rojo de los desgarros de un casco roto (spec docs/naves-13-destruccion.md, 4.4): nace muy vivo y se enfría en unos
// segundos, pero no se apaga: se queda en un 42 %. Los números, de la maqueta (heat). Lógica pura.
public static class DestroyedHeat
{
	public const float Start = 1.25f;
	public const float Rest = 0.42f;
	public const float Seconds = 5f;   // constante de tiempo del enfriado

	// age: segundos desde que se rompió
	public static float At(float age) => Rest + (Start - Rest) * MathF.Exp(-MathF.Max(0f, age) / Seconds);

	// Con el latido de las brasas
	public static float Shown(float age) => At(age) * (0.85f + 0.15f * MathF.Sin(age * 5f));
}
