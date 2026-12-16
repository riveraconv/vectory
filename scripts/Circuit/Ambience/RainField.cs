using System;
using System.Numerics;

namespace Vectory.Circuit;

// Lluvia de las ambientaciones con Rain (spec docs/circuito-luz-ambiente.md, 5.4), la de la maqueta. Sin Godot.
//
//   Semillas: en una caja alrededor de la cámara, x y z en [−35, 35) e y en [−8, 34), con la semilla 41.
//   Cada frame (lo hace el shader ambience_rain.gdshader con Offset): caen a 26 m/s y se envuelven en y (de −8 a 34);
//   en x y z quedan quietas en el mundo y se envuelven en la caja, que sigue a la cámara.
//   Trazo: abajo en p y arriba en p + (vx · 0,012, 0,9, vz · 0,012), con v la velocidad de tu nave en el plano (m/s).
//   Cantidad según PARTICLES: 1.200 LOW, 3.200 MEDIUM y 5.000 HIGH.
//   Dentro del túnel no llueve: cantidad 1 − u, con u (0–1) de TunnelAmbient.Inside.
public static class RainField
{
	public const int DefaultSeed = 41;
	public const float DefaultHalfWidth = 35f;     // m: medio lado de la caja en x y z
	public const float DefaultBottom = -8f;        // m: bajo la cámara
	public const float DefaultTop = 34f;           // m: sobre la cámara
	public const float DefaultFallSpeed = 26f;     // m/s
	public const float DefaultStrokeLength = 0.9f; // m: alto del trazo
	public const float DefaultDrag = 0.012f;       // s: inclinación del trazo por la velocidad de tu nave
	public const int DefaultLowCount = 1200;
	public const int DefaultMediumCount = 3200;
	public const int DefaultHighCount = 5000;

	// Trazos según el nivel de PARTICLES (0 LOW, 1 MEDIUM, 2 HIGH; fuera de rango, el más cercano)
	public static int CountFor(int particlesLevel, int low = DefaultLowCount, int medium = DefaultMediumCount,
		int high = DefaultHighCount)
	{
		int n = particlesLevel <= 0 ? low : particlesLevel == 1 ? medium : high;
		return Math.Max(0, n);
	}

	// Las semillas de la caja, en el orden de la maqueta (x, y, z por trazo). Se generan todas las del nivel más alto y
	// se dibujan las primeras de la cantidad del nivel
	public static Vector3[] Seeds(int count, int seed = DefaultSeed, float halfWidth = DefaultHalfWidth,
		float bottom = DefaultBottom, float top = DefaultTop)
	{
		var seeds = new Vector3[Math.Max(0, count)];
		var r = new MockupRandom(seed);
		float width = 2f * halfWidth;
		float height = top - bottom;
		for (int i = 0; i < seeds.Length; i++)
		{
			float x = (float)((r.Next() - 0.5) * width);
			float y = (float)(r.Next() * height + bottom);
			float z = (float)((r.Next() - 0.5) * width);
			seeds[i] = new Vector3(x, y, z);
		}
		return seeds;
	}

	// Vector del trazo, de abajo a arriba, con la velocidad de tu nave en el plano (x, z del mundo)
	public static Vector3 Stroke(Vector2 planVelocity, float length = DefaultStrokeLength, float drag = DefaultDrag) =>
		new(planVelocity.X * drag, length, planVelocity.Y * drag);

	// Cuánta lluvia queda con u del túnel: 1 fuera, 0 dentro
	public static float Amount(float u) => 1f - Math.Clamp(u, 0f, 1f);

	// Dónde está el extremo de abajo de un trazo respecto a la cámara (lo mismo que calcula el shader): x y z quietas en
	// el mundo y envueltas en la caja alrededor de la cámara; y relativa a la cámara, cayendo y envuelta
	public static Vector3 Offset(Vector3 seed, Vector3 camera, float time, float fallSpeed = DefaultFallSpeed,
		float halfWidth = DefaultHalfWidth, float bottom = DefaultBottom, float top = DefaultTop)
	{
		float width = 2f * halfWidth;
		float height = top - bottom;
		return new Vector3(
			Wrap(seed.X - camera.X + halfWidth, width) - halfWidth,
			Wrap(seed.Y - time * fallSpeed - bottom, height) + bottom,
			Wrap(seed.Z - camera.Z + halfWidth, width) - halfWidth);
	}

	// x mod m en [0, m), como mod() de GLSL
	private static float Wrap(float x, float m) => m <= 0f ? 0f : x - m * MathF.Floor(x / m);
}
