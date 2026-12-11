using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Reparto de módulos de una pieza continua o por tramos (spec docs/circuito-kit-base.md, 2.1)
public readonly struct KitRun
{
	public readonly float Start;          // s de la z = 0 del primer módulo
	public readonly int Count;            // n = max(1, round(Lt / M))
	public readonly float ModuleLength;   // Lm = Lt / n
	public readonly float Nominal;        // M, el largo del módulo en Blender

	public KitRun(float start, int count, float moduleLength, float nominal)
	{
		Start = start;
		Count = count;
		ModuleLength = moduleLength;
		Nominal = nominal;
	}

	public float End => Start + Count * ModuleLength;

	// s0 del módulo k (0…n−1)
	public float ModuleStart(int k) => Start + k * ModuleLength;

	// La z del módulo (0…M en la pieza) se escala por Lm / M
	public float Scale => Nominal > 0f ? ModuleLength / Nominal : 1f;
}

// Una colocación tal como viene del TrackDefinition (5.2), sin validar
public sealed class KitPlacementInput
{
	public string PieceId = "";
	public KitSide Side = KitSide.Both;
	public Vector2[] Spans = Array.Empty<Vector2>();   // (inicio, fin) en m de s
	public float At;                                   // puntual: s
	public float Lateral;                              // puntual: m desde el eje (+ a la derecha)
	public float Height;                               // puntual: m sobre la pista
	public bool Vertical;                              // puntual: solo gira en planta
}

// Una colocación ya validada
public sealed class KitPlacement
{
	public string PieceId = "";
	public KitPieceKind Kind;
	public KitSide Side;
	public List<TrackSpan> Spans = new();
	public float At;
	public float Lateral;
	public float Height;
	public bool Vertical;
}

// Reparto de módulos, tramos y tapas, y validación de las colocaciones (spec docs/circuito-kit-base.md, 2.1 y 5.2).
// Puro. Lo que no vale se ignora con un aviso en "warnings"; nunca lanza.
public static class TrackKitLayout
{
	// n = max(1, round(Lt / M)), con los medios hacia arriba (como el túnel)
	public static KitRun Run(float start, float length, float nominal)
	{
		if (nominal <= 0f || length <= 0f)
			return new KitRun(start, 1, Math.Max(length, 0f), nominal);
		int n = Math.Max(1, (int)MathF.Round(length / nominal, MidpointRounding.AwayFromZero));
		return new KitRun(start, n, length / n, nominal);
	}

	// Continua: de s = 0 a L; el último módulo acaba en L ≡ 0 y la vuelta cierra sin hueco
	public static KitRun Continuous(float lapLength, float nominal) => Run(0f, lapLength, nominal);

	// Por tramos: los módulos cubren el tramo; la tapa de entrada acaba en su inicio y la de salida empieza en su fin
	public static KitRun Span(TrackSpan span, float nominal) => Run(span.Start, span.Length, nominal);

	public static float CapInStart(TrackSpan span, float capLength) => span.Start - capLength;

	public static float CapOutStart(TrackSpan span) => span.End;

	// Validación (5.2): pieza desconocida, tipo de colocación que no casa con el de la pieza, tramos mal (inicio ≥ fin,
	// fuera de la vuelta o cruzando la meta, solapados entre sí o con otra colocación de la misma pieza en el mismo
	// lado) y puntuales con la s fuera de la vuelta. kindOf: el tipo de cada pieza conocida, null si no existe.
	public static List<KitPlacement> Validate(IReadOnlyList<KitPlacementInput> raw, Func<string, KitPieceKind?> kindOf,
		float lapLength, ICollection<string> warnings)
	{
		var accepted = new List<KitPlacement>();
		if (raw == null)
			return accepted;

		for (int i = 0; i < raw.Count; i++)
		{
			KitPlacementInput p = raw[i];
			if (p == null)
				continue;
			string name = $"Pieces[{i}] ({p.PieceId})";
			KitPieceKind? kind = kindOf(p.PieceId);
			if (kind == null)
			{
				warnings?.Add($"{name}: unknown piece; ignored");
				continue;
			}
			int spanCount = p.Spans?.Length ?? 0;
			var placement = new KitPlacement
			{
				PieceId = p.PieceId, Kind = kind.Value, Side = p.Side, At = p.At, Lateral = p.Lateral,
				Height = p.Height, Vertical = p.Vertical
			};

			switch (kind.Value)
			{
				case KitPieceKind.Continuous:
					if (spanCount > 0)
					{
						warnings?.Add($"{name}: a continuous piece takes no Spans; ignored");
						continue;
					}
					if (accepted.Exists(o => o.PieceId == p.PieceId && KitSides.Overlap(o.Side, p.Side)))
					{
						warnings?.Add($"{name}: already placed on that side; ignored");
						continue;
					}
					break;

				case KitPieceKind.Spans:
					if (spanCount == 0)
					{
						warnings?.Add($"{name}: a piece by spans needs Spans; ignored");
						continue;
					}
					List<TrackSpan> spans = TrackElementValidation.ValidateSpans(p.Spans, lapLength, $"{name}.Spans", 0f, warnings);
					foreach (TrackSpan span in spans)
					{
						bool clash = accepted.Exists(o => o.PieceId == p.PieceId && KitSides.Overlap(o.Side, p.Side)
							&& o.Spans.Exists(s => span.Start < s.End && s.Start < span.End));
						if (clash)
							warnings?.Add($"{name}: span {span.Start:0.#}–{span.End:0.#} m overlaps another placement of the same piece; ignored");
						else
							placement.Spans.Add(span);
					}
					if (placement.Spans.Count == 0)
						continue;
					break;

				case KitPieceKind.Point:
					if (spanCount > 0)
					{
						warnings?.Add($"{name}: a point piece takes At, not Spans; ignored");
						continue;
					}
					if (!float.IsFinite(p.At) || p.At < 0f || p.At >= lapLength)
					{
						warnings?.Add($"{name}: At {p.At:0.#} m is outside the lap (0–{lapLength:0.#} m); ignored");
						continue;
					}
					break;
			}
			accepted.Add(placement);
		}
		return accepted;
	}
}

// Visuales viejos de líneas que una pieza puede sustituir (spec docs/circuito-kit-base.md, 5.4). Los de la barrera van
// por lado: una colocación solo quita los de los lados que cubre.
public static class KitVisuals
{
	public const string TrackLines = "track_lines";              // bordes, eje, carriles y transversales
	public const string BarrierLinesLeft = "barrier_lines_left";
	public const string BarrierLinesRight = "barrier_lines_right";
	// Chevrons de líneas de los avisos de curva, por la barrera en la que van (spec circuito-suelo-pianos-barrera, 4.3)
	public const string CurveChevronsLeft = "curve_chevrons_left";
	public const string CurveChevronsRight = "curve_chevrons_right";

	// Meta, checkpoints, semáforo y marcas de parrilla de líneas (spec circuito-meta-salida, 7)
	public const string FinishGate = "finish_gate";
	public const string CheckpointGates = "checkpoint_gates";
	public const string StartLights = "start_lights";
	public const string GridMarks = "grid_marks";

	// Balizas de cresta de líneas, en las dos barreras (spec circuito-cresta, 7)
	public const string CrestBeaconsLines = "crest_beacons_lines";

	// El túnel de paneles de circuito-tunel (TunnelBuilder), que sustituye tunnel_wipeout (spec circuito-tunel-wipeout, 4.1)
	public const string TunnelPanels = "tunnel_panels";

	public static readonly string[] Known =
	{
		TrackLines, BarrierLinesLeft, BarrierLinesRight, CurveChevronsLeft, CurveChevronsRight, FinishGate, CheckpointGates,
		StartLights, GridMarks, CrestBeaconsLines, TunnelPanels
	};

	// Los visuales que no hay que construir. items: los Replaces de la ficha de cada colocación con su lado
	public static HashSet<string> Collect(IReadOnlyList<(IReadOnlyList<string> Replaces, KitSide Side)> items,
		ICollection<string> warnings)
	{
		var removed = new HashSet<string>();
		if (items == null)
			return removed;
		foreach ((IReadOnlyList<string> replaces, KitSide side) in items)
		{
			if (replaces == null)
				continue;
			foreach (string id in replaces)
			{
				if (Array.IndexOf(Known, id) < 0)
				{
					warnings?.Add($"Replaces '{id}' is not a known visual; ignored");
					continue;
				}
				if ((id == BarrierLinesLeft || id == CurveChevronsLeft) && !KitSides.Covers(side, KitSide.Left))
					continue;
				if ((id == BarrierLinesRight || id == CurveChevronsRight) && !KitSides.Covers(side, KitSide.Right))
					continue;
				removed.Add(id);
			}
		}
		return removed;
	}
}

// Sorteo del suelo (spec docs/circuito-kit-base.md, 5.3): una vez al montar la carrera y se queda hasta el final.
// Solo visual. La semilla se inyecta para las pruebas.
public sealed class FloorStyleResolver
{
	public FloorStyle Style { get; }

	public FloorStyleResolver(FloorStyle requested, Random random)
	{
		Style = requested != FloorStyle.Random
			? requested
			: (random ?? new Random()).Next(2) == 0 ? FloorStyle.WetComposite : FloorStyle.WipeoutHD;
	}
}
