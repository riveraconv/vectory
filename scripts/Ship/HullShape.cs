using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Ship;

// Con qué choca una nave (spec docs/naves-9-colision.md, 2): la silueta en planta de su casco 3D. Los puntos van en los
// ejes de la nave, (x; f): x a la derecha y f hacia el morro, en metros.
//  - Envelope: contorno envolvente, convexo. Contra el muro: a una pared recta solo la toca la envolvente.
//  - Parts: piezas convexas, para el choque entre naves.
//  - HalfWidth, Front y Back: el rectángulo de siempre, para la IA y lo que siga usando el ancho.
// Lógica pura: no depende de Godot.
public sealed class HullShape
{
	public float HalfWidth { get; }
	public float Front { get; }
	public float Back { get; }
	public Vector2[] Envelope { get; }
	public Vector2[][] Parts { get; }

	// Normal hacia fuera de la arista que sale de cada punto de cada pieza, en los mismos ejes
	public Vector2[][] PartNormals { get; }

	// La medida más pequeña de las piezas (ancho o largo): el paso del barrido entre naves
	public float MinPartSize { get; } = float.MaxValue;

	// Piezas de un casco y puntos de una pieza, como mucho: los búferes del choque entre naves son fijos
	public const int MaxParts = 3;
	public const int MaxPartPoints = 24;

	// envelope y parts: solo el lado derecho, del morro a la popa; el izquierdo es su espejo
	public HullShape(float halfWidth, float front, float back, Vector2[] envelope, params Vector2[][] parts)
	{
		HalfWidth = halfWidth;
		Front = front;
		Back = back;
		Envelope = Mirror(envelope);
		Parts = new Vector2[parts.Length][];
		if (parts.Length > MaxParts)
			throw new ArgumentException($"A hull has {parts.Length} parts; the most is {MaxParts}");
		PartNormals = new Vector2[parts.Length][];
		for (int i = 0; i < parts.Length; i++)
		{
			Parts[i] = Mirror(parts[i]);
			if (Parts[i].Length > MaxPartPoints)
				throw new ArgumentException($"A hull part has {Parts[i].Length} points; the most is {MaxPartPoints}");
			PartNormals[i] = Normals(Parts[i]);
			MinPartSize = MathF.Min(MinPartSize, Size(Parts[i]));
		}
	}

	// Los puntos van del morro a la popa por la derecha y vuelven por la izquierda: fuera es a la izquierda de cada arista
	private static Vector2[] Normals(Vector2[] points)
	{
		var normals = new Vector2[points.Length];
		for (int i = 0; i < points.Length; i++)
		{
			Vector2 edge = points[(i + 1) % points.Length] - points[i];
			normals[i] = Vector2.Normalize(new Vector2(-edge.Y, edge.X));
		}
		return normals;
	}

	private static float Size(Vector2[] points)
	{
		Vector2 low = points[0], high = points[0];
		for (int i = 1; i < points.Length; i++)
		{
			low = Vector2.Min(low, points[i]);
			high = Vector2.Max(high, points[i]);
		}
		return MathF.Min(high.X - low.X, high.Y - low.Y);
	}

	// Una nave sin contorno propio: el rectángulo, como envolvente y como única pieza
	public static HullShape Box(float halfWidth, float front, float back)
	{
		Vector2[] side = { new(halfWidth, front), new(halfWidth, -back) };
		return new HullShape(halfWidth, front, back, side, side);
	}

	// El contorno entero: el lado derecho del morro a la popa y el izquierdo de la popa al morro
	private static Vector2[] Mirror(Vector2[] right)
	{
		var points = new List<Vector2>(right.Length * 2);
		points.AddRange(right);
		for (int i = right.Length - 1; i >= 0; i--)
		{
			if (right[i].X > 0f)
				points.Add(new Vector2(-right[i].X, right[i].Y));
		}
		return points.ToArray();
	}
}

// Hasta dónde llega un casco hacia una barrera con el rumbo de ese momento (spec docs/naves-9-colision.md, 3.1).
// Lógica pura: no depende de Godot.
public static class HullReach
{
	// headingAlong y headingLateral: el morro (unitario) a lo largo del eje y hacia la derecha de la pista; sign: +1 la
	// barrera derecha y −1 la izquierda. Devuelve los metros del origen de la nave a lo más saliente hacia ese lado;
	// point: qué punto del casco es, en los ejes de la nave.
	public static float Reach(HullShape shape, float headingAlong, float headingLateral, float sign, out Vector2 point)
	{
		float c = headingAlong * sign;
		float s = headingLateral * sign;
		Vector2[] points = shape.Envelope;
		point = points[0];
		float best = float.MinValue;
		for (int i = 0; i < points.Length; i++)
		{
			float reach = points[i].X * c + points[i].Y * s;
			// Con un costado justo paralelo empatan dos: el de delante, igual en los dos lados
			if (reach > best || (reach == best && points[i].Y > point.Y))
			{
				best = reach;
				point = points[i];
			}
		}
		return best;
	}
}
