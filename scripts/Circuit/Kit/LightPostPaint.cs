using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Medidas de la luz pintada y del haz de los postes (spec docs/circuito-postes.md, 6), en m
public sealed class LightPostPaintSettings
{
	public float PoolWidth = 19.5f;         // la elipse, a lo ancho de la pista…
	public float PoolLength = 15f;          // …y a lo largo
	public float GantryPoolWidth = 17f;
	public float GantryPoolLength = 13f;
	public int PoolColumns = 12;            // celdas a lo ancho…
	public int PoolRows = 10;               // …y a lo largo
	public float PoolLift = 0.02f;          // sobre el suelo y los pianos
	public float PoolLateralMax = 20.4f;    // recorte: no se sube a la barrera
	public float BeamRadius = 7.5f;         // el haz, en la pista
}

// La malla de todos los charcos de un circuito, en el mundo. Uv: el punto dentro de la elipse (0 en el centro, 1 en el
// borde); Uv2.X: la s del poste, la misma en todo el parche (de ella sale w en el shader)
public sealed class LightPostPoolMesh
{
	public readonly List<Vector3> Vertices = new();
	public readonly List<Vector2> Uv = new();
	public readonly List<Vector2> Uv2 = new();
	public readonly List<int> Indices = new();
}

// Un haz: el cono de malla unidad (vértice en el origen, base en y = −1 de radio 1) con su sitio y su tamaño. X y Z miden
// el radio e Y, el largo, de la pista hacia la luz
public readonly struct LightPostBeam
{
	public readonly float S;
	public readonly Vector3 Origin;
	public readonly Vector3 X;
	public readonly Vector3 Y;
	public readonly Vector3 Z;

	public LightPostBeam(float s, Vector3 origin, Vector3 x, Vector3 y, Vector3 z)
	{
		S = s;
		Origin = origin;
		X = x;
		Y = y;
		Z = z;
	}
}

// Luz pintada y haces de los postes de luz (spec docs/circuito-postes.md, 6): sus puntos, la malla de los charcos y la
// transformación de los conos. El centro de cada charco es donde la dirección de su luz corta la pista: 2 m hacia la
// pista desde la luz en A, C y E, y justo debajo en el pórtico, también con peralte. Puro: sin Godot.
public static class LightPostPaint
{
	// Las cuatro luminarias del pórtico (3.5): x desde el eje, a la altura de sus L_*. Sus luces reales son dos
	private static readonly float[] GantryLuminaires = { -13.85f, -4.35f, 4.35f, 13.85f };
	private const float GantryHeight = 10.25f;
	private static readonly float[] Down = { 0f, -1f, 0f };

	// Un punto por luminaria: los L_* del manifiesto en A, C y E; en el pórtico, las cuatro
	public static List<LightPostPoint> Points(IReadOnlyList<KitManifestLight> lights, string obj, PostStyle style,
		IReadOnlyList<LightPostSpot> spots, Func<float, FramePoint> frame, float halfWidth)
	{
		if (style == PostStyle.Gantry)
		{
			var luminaires = new List<KitManifestLight>();
			foreach (float x in GantryLuminaires)
				luminaires.Add(new KitManifestLight { Object = obj, Position = new[] { x, GantryHeight, 0f }, SpotAngle = 60f, Direction = Down });
			lights = luminaires;
		}
		return LightPostLights.Points(lights, obj, style, spots, frame, halfWidth);
	}

	// Donde la dirección de una luz corta la superficie de la pista (sin los pianos)
	public static SurfacePoint Hit(TrackFrame frame, in LightPostPoint light)
	{
		SurfacePoint hit = frame.SurfaceUnder(light.Position.X, light.Position.Z, light.Position.Y);
		for (int i = 0; i < 8 && MathF.Abs(hit.Height) > 1e-3f; i++)
		{
			FramePoint f = hit.Frame;
			float facing = Vector3.Dot(light.Direction, f.Normal);
			if (facing > -0.05f)
				break;   // la luz no mira a la pista: se queda debajo de ella
			Vector3 p = light.Position + light.Direction * (Vector3.Dot(f.Position - light.Position, f.Normal) / facing);
			hit = frame.SurfaceUnder(p.X, p.Z, p.Y);
		}
		return hit;
	}

	// ---------- Charcos (6.1) ----------

	public static LightPostPoolMesh PoolMesh(IReadOnlyList<LightPostPoint> points, PostStyle style, TrackFrame frame,
		TrackVisualSurface surface, LightPostPaintSettings settings)
	{
		bool gantry = style == PostStyle.Gantry;
		float halfWidth = (gantry ? settings.GantryPoolWidth : settings.PoolWidth) * 0.5f;
		float halfLength = (gantry ? settings.GantryPoolLength : settings.PoolLength) * 0.5f;
		var mesh = new LightPostPoolMesh();
		var columns = new List<float>();
		var rows = new List<float>();
		var heights = new List<float>();
		foreach (LightPostPoint point in points)
		{
			SurfacePoint center = Hit(frame, point);
			float from = MathF.Max(center.Lateral - halfWidth, -settings.PoolLateralMax);
			float to = MathF.Min(center.Lateral + halfWidth, settings.PoolLateralMax);
			if (to <= from)
				continue;
			// En curva, un metro de s no mide un metro fuera del eje
			float metersPerS = Vector3.Distance(frame.PointAt(center.Distance + 0.5f, center.Lateral, 0f),
				frame.PointAt(center.Distance - 0.5f, center.Lateral, 0f));
			float reach = halfLength / MathF.Max(metersPerS, 0.1f);

			columns.Clear();
			rows.Clear();
			for (int i = 0; i <= settings.PoolColumns; i++)
				columns.Add(from + (to - from) * i / settings.PoolColumns);
			for (int i = 0; i <= settings.PoolRows; i++)
				rows.Add(reach * (2f * i / settings.PoolRows - 1f));
			// Con un piano debajo, también los quiebros de su perfil y de sus tapas: entre dos vértices no lo atraviesa
			surface.AddBreaks(center.Distance, reach, from, to, rows, columns);
			Clean(columns);
			Clean(rows);

			heights.Clear();
			int first = mesh.Vertices.Count;
			foreach (float ds in rows)
			{
				FramePoint f = frame.At(center.Distance + ds);
				foreach (float lateral in columns)
				{
					float height = surface.Extra(f.Distance, lateral);
					heights.Add(height);
					mesh.Vertices.Add(f.PointAt(lateral, height + settings.PoolLift));
					mesh.Uv.Add(new Vector2((lateral - center.Lateral) / halfWidth, ds / reach));
					mesh.Uv2.Add(new Vector2(point.S, 0f));
				}
			}
			int n = columns.Count;
			for (int r = 0; r + 1 < rows.Count; r++)
			{
				for (int c = 0; c + 1 < n; c++)
				{
					int k = r * n + c;
					int a = first + k;
					// Se parte por la diagonal más alta: por la otra, en las tapas de los pianos quedaría por debajo de ellos
					bool main = heights[k] + heights[k + n + 1] > heights[k + 1] + heights[k + n];
					mesh.Indices.Add(a);
					mesh.Indices.Add(a + n);
					mesh.Indices.Add(main ? a + n + 1 : a + 1);
					mesh.Indices.Add(a + 1);
					mesh.Indices.Add(main ? a : a + n);
					mesh.Indices.Add(a + n + 1);
				}
			}
		}
		return mesh;
	}

	// En orden y sin repetidos (a menos de 1 mm)
	private static void Clean(List<float> values)
	{
		values.Sort();
		for (int i = values.Count - 1; i > 0; i--)
		{
			if (values[i] - values[i - 1] < 1e-3f)
				values.RemoveAt(i);
		}
	}

	// ---------- Haces (6.2) ----------

	public static List<LightPostBeam> Beams(IReadOnlyList<LightPostPoint> points, TrackFrame frame, LightPostPaintSettings settings)
	{
		var beams = new List<LightPostBeam>(points.Count);
		foreach (LightPostPoint point in points)
		{
			SurfacePoint hit = Hit(frame, point);
			Vector3 axis = point.Position - hit.Frame.PointAt(hit.Lateral, 0f);
			float length = axis.Length();
			if (length < 0.1f)
				continue;
			Vector3 y = axis / length;
			Vector3 x = Vector3.Normalize(point.Up - y * Vector3.Dot(point.Up, y));
			beams.Add(new LightPostBeam(point.S, point.Position, x * settings.BeamRadius, axis,
				Vector3.Cross(x, y) * settings.BeamRadius));
		}
		return beams;
	}
}
