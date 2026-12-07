using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Lo que se decide al montar las piezas de un circuito antes de validarlas (spec docs/circuito-suelo-pianos-barrera.md,
// 2, 4.3 y 5.2): solo el suelo sorteado, los tramos calculados de las piezas colocadas sin Spans y los chevrons de las
// barreras que los llevan. Puro: lo de cada ficha entra con funciones por Id.
public static class TrackKitPlanning
{
	// Quita los suelos que no son el sorteado. floorOf: el estilo de suelo de cada pieza (Random = no es un suelo)
	public static List<KitPlacementInput> KeepFloor(IReadOnlyList<KitPlacementInput> raw, Func<string, FloorStyle> floorOf,
		FloorStyle style)
	{
		var result = new List<KitPlacementInput>();
		foreach (KitPlacementInput p in raw)
		{
			if (p == null)
				continue;
			FloorStyle floor = floorOf(p.PieceId);
			if (floor == FloorStyle.Random || floor == style)
				result.Add(p);
		}
		return result;
	}

	// Una pieza con planificador colocada sin Spans pasa a una colocación por lado con los tramos calculados de los lados
	// que cubre; con Spans, se usan esos (a mano) y el planificador no cuenta. kerbs: los pianos calculados, solo se
	// piden si hacen falta
	public static List<KitPlacementInput> ExpandPlanned(IReadOnlyList<KitPlacementInput> raw,
		Func<string, KitSpanPlanner> plannerOf, Func<IReadOnlyList<KerbSpan>> kerbs)
	{
		var result = new List<KitPlacementInput>();
		IReadOnlyList<KerbSpan> planned = null;
		foreach (KitPlacementInput p in raw)
		{
			if (p == null)
				continue;
			if ((p.Spans?.Length ?? 0) > 0 || plannerOf(p.PieceId) != KitSpanPlanner.Kerbs)
			{
				result.Add(p);
				continue;
			}
			planned ??= kerbs() ?? Array.Empty<KerbSpan>();
			foreach (KitSide side in new[] { KitSide.Right, KitSide.Left })
			{
				if (!KitSides.Covers(p.Side, side))
					continue;
				var spans = new List<System.Numerics.Vector2>();
				foreach (KerbSpan k in planned)
				{
					if (k.Side == side)
						spans.Add(new System.Numerics.Vector2(k.Start, k.End));
				}
				if (spans.Count > 0)
					result.Add(new KitPlacementInput { PieceId = p.PieceId, Side = side, Spans = spans.ToArray() });
			}
		}
		return result;
	}

	// Chevrons de curva: por cada pieza colocada que los lleva (chevronOf: el Id de su pieza puntual de chevron, o vacío),
	// uno en cada sitio de "spots" cuyo lado cubre, a FaceOffset m por fuera del borde
	public static List<KitPlacementInput> Chevrons(IReadOnlyList<KitPlacementInput> raw, Func<string, string> chevronOf,
		IReadOnlyList<ChevronSpot> spots, float halfWidth)
	{
		var result = new List<KitPlacementInput>();
		var done = new HashSet<(string, KitSide)>();
		foreach (KitPlacementInput p in raw)
		{
			if (p == null)
				continue;
			string chevron = chevronOf(p.PieceId);
			if (string.IsNullOrEmpty(chevron))
				continue;
			foreach (ChevronSpot spot in spots)
			{
				if (!KitSides.Covers(p.Side, spot.Side) || done.Contains((chevron, spot.Side)))
					continue;
				float sign = spot.Side == KitSide.Right ? 1f : -1f;
				result.Add(new KitPlacementInput
				{
					PieceId = chevron, Side = spot.Side, At = spot.S, Lateral = sign * (halfWidth + CurveChevronLayout.FaceOffset)
				});
			}
			foreach (KitSide side in new[] { KitSide.Right, KitSide.Left })
			{
				if (KitSides.Covers(p.Side, side))
					done.Add((chevron, side));
			}
		}
		return result;
	}
}
