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

	// envelope y parts: solo el lado derecho, del morro a la popa; el izquierdo es su espejo
	public HullShape(float halfWidth, float front, float back, Vector2[] envelope, params Vector2[][] parts)
	{
		HalfWidth = halfWidth;
		Front = front;
		Back = back;
		Envelope = Mirror(envelope);
		Parts = new Vector2[parts.Length][];
		for (int i = 0; i < parts.Length; i++)
			Parts[i] = Mirror(parts[i]);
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
			if (reach > best)
			{
				best = reach;
				point = points[i];
			}
		}
		return best;
	}
}
