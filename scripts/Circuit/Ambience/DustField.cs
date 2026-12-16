using System;
using System.Numerics;

namespace Vectory.Circuit;

// Polvo de luz (spec docs/circuito-luz-ambiente.md, 5.3), el de la maqueta: una mota cada Spacing m de s, a un lado al
// azar, de LateralMin a LateralMin + LateralRange m del eje y de HeightMin a HeightMin + HeightRange m respecto a la
// pista, en el marco (P(s) + B · x + N · y; la W(s, x, y) de la maqueta, que en ella es plana), con la semilla 21.
// PARTICLES manda la parte que se dibuja (LOW 50 %, MEDIUM 75 %, HIGH 100 %) sin rehacer la malla: cada mota lleva su
// rango, fract(i · 0,618…), repartido por toda la vuelta, y el shader dibuja las de rango menor que la fracción. Sin Godot.
public static class DustField
{
	public const int DefaultSeed = 21;
	public const float DefaultSpacing = 1.5f;
	public const float DefaultLateralMin = 26f;
	public const float DefaultLateralRange = 70f;
	public const float DefaultHeightMin = -40f;
	public const float DefaultHeightRange = 90f;
	public const float DefaultLow = 0.5f;
	public const float DefaultMedium = 0.75f;
	public const float DefaultHigh = 1f;

	private const double Golden = 0.6180339887498949;

	public static Vector3[] Generate(Func<float, FramePoint> frame, float lap, float spacing = DefaultSpacing,
		float lateralMin = DefaultLateralMin, float lateralRange = DefaultLateralRange, float heightMin = DefaultHeightMin,
		float heightRange = DefaultHeightRange, int seed = DefaultSeed)
	{
		if (lap <= 0f || spacing <= 0f)
			return Array.Empty<Vector3>();
		int n = 0;
		while (n * spacing < lap)
			n++;
		var motes = new Vector3[n];
		var r = new MockupRandom(seed);
		for (int i = 0; i < n; i++)
		{
			float side = r.Next() < 0.5 ? 1f : -1f;
			float x = side * (lateralMin + (float)r.Next() * lateralRange);
			float y = heightMin + (float)r.Next() * heightRange;
			motes[i] = frame(i * spacing).PointAt(x, y);
		}
		return motes;
	}

	// Rango de la mota i en [0, 1): se dibuja si es menor que la fracción de PARTICLES
	public static float Rank(int i)
	{
		double v = i * Golden;
		return (float)(v - Math.Floor(v));
	}

	// Fracción de motas según el nivel de PARTICLES (0 LOW, 1 MEDIUM, 2 HIGH; fuera de rango, el más cercano)
	public static float Fraction(int particlesLevel, float low = DefaultLow, float medium = DefaultMedium,
		float high = DefaultHigh)
	{
		float f = particlesLevel <= 0 ? low : particlesLevel == 1 ? medium : high;
		return Math.Clamp(f, 0f, 1f);
	}

	// Cuántas de count se dibujan con esa fracción (lo mismo que recorta el shader)
	public static int Drawn(int count, float fraction)
	{
		int n = 0;
		for (int i = 0; i < count; i++)
		{
			if (Rank(i) < fraction)
				n++;
		}
		return n;
	}
}
