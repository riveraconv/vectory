using System;
using System.Numerics;
using Vectory.Ship;

namespace Vectory.Contact;

// Contacto entre dos cascos: normal y profundidad, y qué pieza de cada uno es la que toca
public readonly record struct HullHit(ContactHit Hit, int PartA, int PartB);

// Una nave para la detección con su casco: las posiciones en planta, el rumbo, la altura y su contorno
public readonly record struct HullBody(Vector2 Position, Vector2 Previous, float Yaw, float Height, HullShape Shape);

// Detección del contacto entre dos naves con las piezas convexas de sus cascos (spec docs/naves-9-colision.md, 6.1): chocan
// si alguna pieza de una se solapa con alguna de la otra. Primero, el rectángulo de siempre: solo si se tocan se miran las
// piezas. La normal y la profundidad son las de la pareja de piezas con más solape, por su eje de menor solape.
// El barrido es el de ShipContactDetector: si ya se solapaban al empezar el paso, lo de ahora; si no, se busca dónde
// empiezan a tocarse, y la normal es el eje que más separaba a esas dos piezas justo antes.
// Lógica pura: no depende de Godot.
public static class HullContact
{
	private const int MaxPoints = HullShape.MaxPartPoints;

	public static bool Detect(in HullBody a, in HullBody b, float maxHeight, out HullHit hit)
	{
		hit = default;
		if (MathF.Abs(a.Height - b.Height) >= maxHeight)
			return false;
		if (Overlap(a.Previous, a.Yaw, a.Shape, b.Previous, b.Yaw, b.Shape, out _))
			return Overlap(a.Position, a.Yaw, a.Shape, b.Position, b.Yaw, b.Shape, out hit);

		int substeps = Substeps(a, b);
		Vector2 lastA = a.Previous;
		Vector2 lastB = b.Previous;
		for (int k = 1; k <= substeps; k++)
		{
			float t = (float)k / substeps;
			Vector2 pa = Vector2.Lerp(a.Previous, a.Position, t);
			Vector2 pb = Vector2.Lerp(b.Previous, b.Position, t);
			if (Overlap(pa, a.Yaw, a.Shape, pb, b.Yaw, b.Shape, out HullHit first))
			{
				Vector2 normal = SeparatingAxis(lastA, a.Yaw, a.Shape, first.PartA, lastB, b.Yaw, b.Shape, first.PartB);
				float depth = Separation(a.Position, a.Yaw, a.Shape, first.PartA, b.Position, b.Yaw, b.Shape, first.PartB, normal);
				if (depth > 0f)
				{
					hit = first with { Hit = new ContactHit(normal, depth) };
					return true;
				}
				// Esas dos ya no se tocan al final del paso, pero otras pueden que sí
				return Overlap(a.Position, a.Yaw, a.Shape, b.Position, b.Yaw, b.Shape, out hit);
			}
			lastA = pa;
			lastB = pb;
		}
		return false;
	}

	// Pasos del barrido: el movimiento relativo, en trozos de la mitad de la medida más pequeña de las piezas
	public static int Substeps(in HullBody a, in HullBody b)
	{
		Vector2 relative = (b.Position - b.Previous) - (a.Position - a.Previous);
		float step = 0.5f * MathF.Min(a.Shape.MinPartSize, b.Shape.MinPartSize);
		return step > 0f ? Math.Clamp((int)MathF.Ceiling(relative.Length() / step), 1, ShipContactDetector.MaxSubsteps) : 1;
	}

	// Si alguna pieza de una se solapa con alguna de la otra: la pareja con más solape
	public static bool Overlap(Vector2 positionA, float yawA, HullShape a, Vector2 positionB, float yawB, HullShape b, out HullHit hit)
	{
		hit = default;
		if (!ShipContactDetector.Overlap(positionA, yawA, Rectangle(a), positionB, yawB, Rectangle(b), out _))
			return false;

		Span<Vector2> bufferA = stackalloc Vector2[MaxPoints];
		Span<Vector2> bufferB = stackalloc Vector2[HullShape.MaxParts * MaxPoints];
		for (int j = 0; j < b.Parts.Length; j++)
			Place(b.Parts[j], positionB, yawB, bufferB.Slice(j * MaxPoints, MaxPoints));
		bool any = false;
		for (int i = 0; i < a.Parts.Length; i++)
		{
			ReadOnlySpan<Vector2> pa = Place(a.Parts[i], positionA, yawA, bufferA);
			for (int j = 0; j < b.Parts.Length; j++)
			{
				ReadOnlySpan<Vector2> pb = bufferB.Slice(j * MaxPoints, b.Parts[j].Length);
				if (BoxesApart(pa, pb))
					continue;
				float most = any ? hit.Hit.Depth : 0f;
				float depth = MinDepth(pa, a.PartNormals[i], yawA, pb, b.PartNormals[j], yawB, most, out Vector2 normal);
				if (depth <= most)
					continue;
				any = true;
				hit = new HullHit(new ContactHit(normal, depth), i, j);
			}
		}
		return any;
	}

	// Lo que hay que mover b por esa dirección para que ninguna de las piezas que ahora se solapan lo haga
	public static float Clearance(Vector2 positionA, float yawA, HullShape a, Vector2 positionB, float yawB, HullShape b, Vector2 direction)
	{
		Span<Vector2> bufferA = stackalloc Vector2[MaxPoints];
		Span<Vector2> bufferB = stackalloc Vector2[MaxPoints];
		float most = 0f;
		for (int i = 0; i < a.Parts.Length; i++)
		{
			ReadOnlySpan<Vector2> pa = Place(a.Parts[i], positionA, yawA, bufferA);
			for (int j = 0; j < b.Parts.Length; j++)
			{
				ReadOnlySpan<Vector2> pb = Place(b.Parts[j], positionB, yawB, bufferB);
				if (MinDepth(pa, a.PartNormals[i], yawA, pb, b.PartNormals[j], yawB, 0f, out _) > 0f)
					most = MathF.Max(most, -Lowest(pa, -direction) - Lowest(pb, direction));
			}
		}
		return most;
	}

	// Centro del solape de las dos piezas que se tocan, en planta
	public static Vector2 Point(Vector2 positionA, float yawA, HullShape a, Vector2 positionB, float yawB, HullShape b, in HullHit hit)
	{
		Span<Vector2> bufferA = stackalloc Vector2[MaxPoints];
		Span<Vector2> bufferB = stackalloc Vector2[MaxPoints];
		return ContactPoint.Between(Place(a.Parts[hit.PartA], positionA, yawA, bufferA), Place(b.Parts[hit.PartB], positionB, yawB, bufferB));
	}

	private static ShipShape Rectangle(HullShape s) => new(s.HalfWidth, s.Front, s.Back);

	private static ReadOnlySpan<Vector2> Place(Vector2[] points, Vector2 position, float yaw, Span<Vector2> buffer)
	{
		Vector2 right = ShipShape.Right(yaw);
		Vector2 forward = ShipShape.Forward(yaw);
		for (int i = 0; i < points.Length; i++)
			buffer[i] = position + right * points[i].X + forward * points[i].Y;
		return buffer.Slice(0, points.Length);
	}

	// Menor solape de dos convexos por las normales de sus aristas; normal, de a hacia b. 0 o menos: no se solapan, y es el
	// eje que más los separa (con el signo cambiado, lo que los separa). Con enough o menos ya no interesa: deja de mirar.
	private static float MinDepth(ReadOnlySpan<Vector2> a, Vector2[] normalsA, float yawA, ReadOnlySpan<Vector2> b, Vector2[] normalsB,
		float yawB, float enough, out Vector2 normal)
	{
		float best = float.MaxValue;
		normal = default;
		Vector2 right = ShipShape.Right(yawA);
		Vector2 forward = ShipShape.Forward(yawA);
		for (int i = 0; i < normalsA.Length; i++)
		{
			Vector2 n = right * normalsA[i].X + forward * normalsA[i].Y;
			float depth = Vector2.Dot(a[i], n) - Lowest(b, n);
			if (depth < best)
			{
				best = depth;
				normal = n;
				if (best <= enough)
					return best;
			}
		}
		right = ShipShape.Right(yawB);
		forward = ShipShape.Forward(yawB);
		for (int i = 0; i < normalsB.Length; i++)
		{
			Vector2 n = right * normalsB[i].X + forward * normalsB[i].Y;
			float depth = Vector2.Dot(b[i], n) - Lowest(a, n);
			if (depth < best)
			{
				best = depth;
				normal = -n;
				if (best <= enough)
					return best;
			}
		}
		return best;
	}

	// Descarte barato: sus cajas alineadas con el mundo no se tocan
	private static bool BoxesApart(ReadOnlySpan<Vector2> a, ReadOnlySpan<Vector2> b)
	{
		Vector2 lowA = a[0], highA = a[0], lowB = b[0], highB = b[0];
		for (int i = 1; i < a.Length; i++)
		{
			lowA = Vector2.Min(lowA, a[i]);
			highA = Vector2.Max(highA, a[i]);
		}
		for (int i = 1; i < b.Length; i++)
		{
			lowB = Vector2.Min(lowB, b[i]);
			highB = Vector2.Max(highB, b[i]);
		}
		return highA.X <= lowB.X || highB.X <= lowA.X || highA.Y <= lowB.Y || highB.Y <= lowA.Y;
	}

	private static float Lowest(ReadOnlySpan<Vector2> points, Vector2 axis)
	{
		float low = float.MaxValue;
		for (int i = 0; i < points.Length; i++)
			low = MathF.Min(low, Vector2.Dot(points[i], axis));
		return low;
	}

	private static Vector2 SeparatingAxis(Vector2 positionA, float yawA, HullShape a, int partA, Vector2 positionB, float yawB, HullShape b, int partB)
	{
		Span<Vector2> bufferA = stackalloc Vector2[MaxPoints];
		Span<Vector2> bufferB = stackalloc Vector2[MaxPoints];
		MinDepth(Place(a.Parts[partA], positionA, yawA, bufferA), a.PartNormals[partA], yawA,
			Place(b.Parts[partB], positionB, yawB, bufferB), b.PartNormals[partB], yawB, float.MinValue, out Vector2 normal);
		return normal;
	}

	// Cuánto hay que separar las dos piezas por esa normal para que dejen de solaparse
	private static float Separation(Vector2 positionA, float yawA, HullShape a, int partA, Vector2 positionB, float yawB, HullShape b, int partB,
		Vector2 normal)
	{
		Span<Vector2> bufferA = stackalloc Vector2[MaxPoints];
		Span<Vector2> bufferB = stackalloc Vector2[MaxPoints];
		return -Lowest(Place(a.Parts[partA], positionA, yawA, bufferA), -normal) - Lowest(Place(b.Parts[partB], positionB, yawB, bufferB), normal);
	}
}
