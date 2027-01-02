using System;
using System.Numerics;

namespace Vectory.Circuit;

// Haces de anclaje (spec docs/circuito-luz-ambiente.md, 5.2), los de la maqueta: cada Spacing m de s (0, 45, 90… hasta
// la vuelta), a los dos lados del canto de la losa (primero el derecho), una línea que cuelga Length m en vertical desde
// el canto, en Segments tramos. El arranque sigue el marco de la pista (crestas y peraltes): P(s) + B · ±canto + N · Top.
// Cada vértice lleva su peso (1 − a)^FadePower, con a de 0 arriba a 1 abajo: el shader pasa del fondo al cian con él.
// Sin Godot.
public static class AnchorField
{
	public const float DefaultSpacing = 45f;
	public const float DefaultLength = 160f;
	public const int DefaultSegments = 8;
	public const float DefaultTop = -1.2f;      // m a lo largo de N: el canto de la losa, a media altura
	public const float DefaultFadePower = 1.8f;
	public const float CrossingMargin = 3f;     // m: tampoco cuelgan pegadas al canto del tramo de abajo

	// Distancias de las estaciones: 0, spacing, 2·spacing… mientras sean menores que la vuelta
	public static int StationCount(float lap, float spacing = DefaultSpacing)
	{
		if (lap <= 0f || spacing <= 0f)
			return 0;
		int n = 0;
		while (n * spacing < lap)
			n++;
		return n;
	}

	// Arranques de las líneas: dos por estación (derecha y luego izquierda)
	public static Vector3[] Tops(Func<float, FramePoint> frame, float lap, float edge, float top = DefaultTop,
		float spacing = DefaultSpacing)
	{
		int n = StationCount(lap, spacing);
		var tops = new Vector3[n * 2];
		for (int k = 0; k < n; k++)
		{
			FramePoint f = frame(k * spacing);
			tops[2 * k] = f.PointAt(edge, top);
			tops[2 * k + 1] = f.PointAt(-edge, top);
		}
		return tops;
	}

	// Sin las líneas que caen sobre otro tramo más bajo de la pista, o a menos de CrossingMargin m de su canto
	// (spec docs/circuito-amber-1-trazado.md, 2.3). tops: los de Tops, con el mismo canto y la misma separación. Si el
	// circuito no se pisa a sí mismo, los mismos.
	public static Vector3[] WithoutCrossings(Vector3[] tops, TrackFrame frame, float edge, float length = DefaultLength,
		float spacing = DefaultSpacing)
	{
		if (!frame.CrossesItself)
			return tops;
		var kept = new System.Collections.Generic.List<Vector3>(tops.Length);
		for (int i = 0; i < tops.Length; i++)
		{
			if (!frame.IsOverLowerStretch(tops[i], i / 2 * spacing, edge + CrossingMargin, length))
				kept.Add(tops[i]);
		}
		return kept.ToArray();
	}

	public static float Weight(float a, float power = DefaultFadePower) =>
		MathF.Pow(Math.Clamp(1f - a, 0f, 1f), power);

	// Los tramos de todas las líneas: 2 vértices por tramo (arriba y abajo) con su peso
	public static void Segments(Vector3[] tops, out Vector3[] positions, out float[] weights, float length = DefaultLength,
		int segments = DefaultSegments, float power = DefaultFadePower)
	{
		int perLine = Math.Max(0, segments);
		int count = (tops?.Length ?? 0) * perLine * 2;
		positions = new Vector3[count];
		weights = new float[count];
		int v = 0;
		for (int i = 0; i < (tops?.Length ?? 0); i++)
		{
			for (int k = 0; k < perLine; k++)
			{
				float a = (float)k / perLine;
				float b = (float)(k + 1) / perLine;
				positions[v] = tops[i] - new Vector3(0f, length * a, 0f);
				weights[v++] = Weight(a, power);
				positions[v] = tops[i] - new Vector3(0f, length * b, 0f);
				weights[v++] = Weight(b, power);
			}
		}
	}
}
