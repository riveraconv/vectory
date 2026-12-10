using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Dónde va un campo de fuerza de la parrilla (spec docs/circuito-meta-salida.md, 5.1): s del emisor y lateral del puesto.
// Position, el puesto (1..N)
public readonly struct GridFieldSpot
{
	public readonly int Position;
	public readonly float S;
	public readonly float Lateral;

	public GridFieldSpot(int position, float s, float lateral)
	{
		Position = position;
		S = s;
		Lateral = lateral;
	}
}

// Meta, semáforo, parrilla y checkpoints del kit (spec docs/circuito-meta-salida.md, 7): se colocan solos con los datos
// del circuito, sin declararlos en Pieces. Puro: sin Godot.
public static class StartFinishLayout
{
	// Medidas de la meta en las coordenadas de la pieza (3.1 y 3.2): torre a la derecha, brazo hasta la punta
	public const float TowerInner = 27f;          // cara de la torre que da a la pista
	public const float TowerOuter = 33f;
	public const float TowerHalfDepth = 3f;
	public const float ArmTip = -23f;
	public const float ArmTipHousing = -23.9f;    // la carcasa de la punta
	public const float DesignWidth = 40f;         // ancho de pista para el que están hechas (7)
	public const float TunnelMargin = 10f;        // m de la boca de un túnel (7)

	// Cordón inferior del brazo (3.2): 11 m en la torre y 13,4 en la punta
	public static float ArmBottomChord(float x) => 11f + 2.4f * (TowerInner - x) / 50f;

	// Los campos de la parrilla: uno por puesto, "ahead" m por delante del centro de la nave colocada en él. Las naves
	// dejan el morro a noseGap m de la marca (TrackPlacement.GridStart); el centro se mide con el morro de referencia
	// (el de VECTOR, el de la maqueta), así el campo queda a la misma distancia del morro de todas
	public static List<GridFieldSpot> GridFields(int slots, float trackWidth, in GridSettings grid, float lapLength,
		float ahead, float referenceNose, float noseGap)
	{
		var spots = new List<GridFieldSpot>(Math.Max(0, slots));
		for (int position = 1; position <= slots; position++)
		{
			GridSlot slot = GridLayout.Slot(position, trackWidth, grid);
			float s = lapLength - slot.Distance - (referenceNose + noseGap) + ahead;
			spots.Add(new GridFieldSpot(position, Wrap(s, lapLength), slot.Lateral));
		}
		return spots;
	}

	// Las colocaciones de las piezas que se ponen solas, en el orden de pieces: la meta y el semáforo en s = 0, un
	// pórtico por checkpoint y un emisor por puesto. Todas verticales (2.1)
	public static List<KitPlacementInput> Plan(IReadOnlyList<(string Id, KitAutoPlace Auto)> pieces,
		IReadOnlyList<float> checkpoints, IReadOnlyList<GridFieldSpot> grid)
	{
		var result = new List<KitPlacementInput>();
		if (pieces == null)
			return result;
		foreach ((string id, KitAutoPlace auto) in pieces)
		{
			switch (auto)
			{
				case KitAutoPlace.Finish:
					result.Add(Point(id, 0f, 0f));
					break;
				case KitAutoPlace.Checkpoints:
					if (checkpoints != null)
					{
						foreach (float s in checkpoints)
							result.Add(Point(id, s, 0f));
					}
					break;
				case KitAutoPlace.GridSlots:
					if (grid != null)
					{
						foreach (GridFieldSpot spot in grid)
							result.Add(Point(id, spot.S, spot.Lateral));
					}
					break;
			}
		}
		return result;
	}

	// Avisos de la colocación (7), sin quitar nada: meta o checkpoint dentro de un túnel o a menos de TunnelMargin de su
	// boca, la torre sobre otra pieza puntual y un ancho de pista distinto del de diseño. finish: si hay meta del kit;
	// others: las demás puntuales (s, lateral)
	public static void Check(bool finish, IReadOnlyList<float> checkpoints, IReadOnlyList<TrackSpan> tunnels,
		IReadOnlyList<(string Id, float S, float Lateral)> others, float lapLength, float trackWidth,
		ICollection<string> warnings)
	{
		if (warnings == null)
			return;
		if (finish && NearTunnel(0f, tunnels, lapLength))
			warnings.Add($"the finish is inside a tunnel or less than {TunnelMargin:0} m from its mouth");
		if (checkpoints != null)
		{
			for (int i = 0; i < checkpoints.Count; i++)
			{
				if (NearTunnel(checkpoints[i], tunnels, lapLength))
					warnings.Add($"checkpoint {i + 1} (s {checkpoints[i]:0.#} m) is inside a tunnel or less than {TunnelMargin:0} m from its mouth");
			}
		}
		if (finish && others != null)
		{
			foreach ((string id, float s, float lateral) in others)
			{
				if (UnderFinish(s, lateral, lapLength))
					warnings.Add($"the finish tower stands over the point piece '{id}' (s {s:0.#} m)");
			}
		}
		if ((finish || (checkpoints?.Count ?? 0) > 0) && MathF.Abs(trackWidth - DesignWidth) > 0.01f)
			warnings.Add($"the start/finish and checkpoint pieces are made for a {DesignWidth:0} m track; this one is {trackWidth:0.#} m (not scaled)");
	}

	// Dentro de la planta de la torre o bajo el brazo, en s y en lateral
	public static bool UnderFinish(float s, float lateral, float lapLength)
	{
		float ds = MathF.Abs(Wrap(s + lapLength * 0.5f, lapLength) - lapLength * 0.5f);
		return ds <= TowerHalfDepth && lateral >= ArmTipHousing && lateral <= TowerOuter;
	}

	public static bool NearTunnel(float s, IReadOnlyList<TrackSpan> tunnels, float lapLength)
	{
		if (tunnels == null)
			return false;
		foreach (TrackSpan t in tunnels)
		{
			// La s y sus copias a ± una vuelta, por si el túnel o el margen cruzan la meta
			for (int k = -1; k <= 1; k++)
			{
				float v = s + k * lapLength;
				if (v >= t.Start - TunnelMargin && v <= t.End + TunnelMargin)
					return true;
			}
		}
		return false;
	}

	private static KitPlacementInput Point(string id, float s, float lateral) =>
		new() { PieceId = id, Side = KitSide.Both, At = s, Lateral = lateral, Height = 0f, Vertical = true };

	private static float Wrap(float s, float lap)
	{
		if (lap <= 0f)
			return s;
		s %= lap;
		return s < 0f ? s + lap : s;
	}
}
