using System.Collections.Generic;

namespace Vectory.Circuit;

// Un panel de holograma de curva: la s de su chevron, su lado, lateral con signo (+ derecha), altura del centro e id
public readonly struct HologramPanel
{
	public readonly float S;
	public readonly KitSide Side;
	public readonly float Lateral;
	public readonly float Height;
	public readonly int Id;

	public HologramPanel(float s, KitSide side, float lateral, float height, int id)
	{
		S = s;
		Side = side;
		Lateral = lateral;
		Height = height;
		Id = id;
	}
}

// Paneles de los chevrons holográficos (spec docs/circuito-suelo-pianos-barrera.md, 15.1.2, propuesta B): por cada
// chevron de CurveChevronLayout, uno frente al nivel de abajo y otro frente al de arriba, a Gap m de la cara de la
// barrera hacia la pista. Ids 1, 2, 3… en el orden de buildHolo de la maqueta (por tramo, primero la fila baja). Puro.
public static class HologramLayout
{
	public const float Width = 2.4f;         // m a lo largo (2 × 1,2)
	public const float Height = 1.08f;       // m de alto (0,9 × 1,2)
	public const float LowCenter = 1.0f;
	public const float HighCenter = 2.25f;
	public const float Gap = 1.5f;           // m de la cara interior de la barrera
	public const float FaceOffset = 0.5f;    // la cara, a medio ancho + 0,5 m del eje

	// spots: los de CurveChevronLayout, en orden de tramo
	public static List<HologramPanel> Layout(IReadOnlyList<ChevronSpot> spots, float halfWidth)
	{
		var panels = new List<HologramPanel>();
		if (spots == null || spots.Count == 0)
			return panels;
		float lateral = halfWidth + FaceOffset - Gap;
		int id = 0;
		int i = 0;
		while (i < spots.Count)
		{
			int end = i;
			while (end < spots.Count && spots[end].Span == spots[i].Span)
				end++;
			foreach (float h in new[] { LowCenter, HighCenter })
			{
				for (int k = i; k < end; k++)
				{
					ChevronSpot c = spots[k];
					float sign = c.Side == KitSide.Right ? 1f : -1f;
					panels.Add(new HologramPanel(c.S, c.Side, sign * lateral, h, ++id));
				}
			}
			i = end;
		}
		return panels;
	}
}
