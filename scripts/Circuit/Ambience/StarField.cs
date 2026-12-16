using System;
using System.Numerics;

namespace Vectory.Circuit;

// Estrellas de las ambientaciones con Stars (spec docs/circuito-luz-ambiente.md, 5.4), las de la maqueta: puntos fijos
// en una esfera alrededor de la cámara, todos por encima del horizonte. Con la semilla s:
//
//   a = r · 2π;  y = r^0,7 · 0,98 + 0,02;  rr = √(1 − y²);  p = (cos a · rr, y, sin a · rr) · radio
//
// Las posiciones son relativas a la cámara: el shader les suma su posición. Sin Godot.
public static class StarField
{
	public const int DefaultCount = 2500;
	public const int DefaultSeed = 31;
	public const float DefaultRadius = 3800f;
	public const float MinHeight = 0.02f;   // y mínima de la dirección (sobre el horizonte)

	public static Vector3[] Generate(int count = DefaultCount, int seed = DefaultSeed, float radius = DefaultRadius)
	{
		var stars = new Vector3[Math.Max(0, count)];
		var r = new MockupRandom(seed);
		for (int k = 0; k < stars.Length; k++)
		{
			double a = r.Next() * Math.PI * 2.0;
			double y = Math.Pow(r.Next(), 0.7) * 0.98 + MinHeight;
			double rr = Math.Sqrt(Math.Max(0.0, 1.0 - y * y));
			stars[k] = new Vector3((float)(Math.Cos(a) * rr * radius), (float)(y * radius), (float)(Math.Sin(a) * rr * radius));
		}
		return stars;
	}
}
