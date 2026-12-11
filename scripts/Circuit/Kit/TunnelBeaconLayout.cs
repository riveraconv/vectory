using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Ajustes de las balizas de aproximación del túnel (spec docs/circuito-tunel-wipeout.md, 4.3 y 10)
public struct TunnelBeaconSettings
{
	public int Count;               // por lado y túnel
	public float Spacing;           // m entre balizas
	public float MouthGap;          // m de la boca (el principio de la tapa de entrada) a la primera
	public float CheckpointMargin;  // m: más cerca de un pórtico de checkpoint no se pone
	public float HalfLength;        // m: media baliza a lo largo de s (la pieza va de z −0,6 a 0,6)

	public static TunnelBeaconSettings Default => new()
	{
		Count = TunnelBeaconLayout.DefaultCount, Spacing = TunnelBeaconLayout.DefaultSpacing,
		MouthGap = TunnelBeaconLayout.DefaultMouthGap, CheckpointMargin = TunnelBeaconLayout.DefaultCheckpointMargin,
		HalfLength = TunnelBeaconLayout.DefaultHalfLength
	};
}

// Balizas de aproximación del túnel (spec docs/circuito-tunel-wipeout.md, 4.3): por cada túnel (inicio a), Count por lado
// en s = a − tapa − MouthGap − Spacing · j, j = 0…Count − 1, sobre el labio de la barrera. No se pone (con aviso) la que
// cruza la meta, la que cae dentro de otro túnel (con sus bocas) y la que queda a menos de CheckpointMargin de un
// pórtico de checkpoint. Puro: sin Godot.
public static class TunnelBeaconLayout
{
	public const int DefaultCount = 10;
	public const float DefaultSpacing = 10f;
	public const float DefaultMouthGap = 6f;
	public const float DefaultCheckpointMargin = 2f;
	public const float DefaultHalfLength = 0.6f;

	// Las s de las balizas, en el orden de los túneles (por s) y de la boca hacia atrás; iguales en los dos lados.
	// capLength: el largo de la tapa de entrada (3,5 m en tunnel_wipeout)
	public static List<float> Spots(IReadOnlyList<TrackSpan> tunnels, float capLength, IReadOnlyList<float> checkpoints,
		float lapLength, in TunnelBeaconSettings settings, ICollection<string> warnings)
	{
		var result = new List<float>();
		if (tunnels == null || settings.Count <= 0)
			return result;
		var sorted = new List<TrackSpan>(tunnels);
		sorted.Sort((a, b) => a.Start.CompareTo(b.Start));
		float half = Math.Max(0f, settings.HalfLength);
		for (int i = 0; i < sorted.Count; i++)
		{
			float first = sorted[i].Start - capLength - settings.MouthGap;
			for (int j = 0; j < settings.Count; j++)
			{
				float s = first - settings.Spacing * j;
				string name = $"tunnel {i + 1}: approach beacon at s {s:0.#} m";
				if (s - half < 0f || s + half > lapLength)
				{
					warnings?.Add($"{name} crosses the finish line; not placed");
					continue;
				}
				if (InsideTunnel(s, half, sorted, capLength))
				{
					warnings?.Add($"{name} falls inside a tunnel; not placed");
					continue;
				}
				if (NearCheckpoint(s, checkpoints, settings.CheckpointMargin, lapLength))
				{
					warnings?.Add($"{name} is less than {settings.CheckpointMargin:0.#} m from a checkpoint gantry; not placed");
					continue;
				}
				result.Add(s);
			}
		}
		return result;
	}

	// Una colocación por lado y baliza: a la derecha en el borde derecho y a la izquierda, reflejada, en el izquierdo.
	// Alineadas a la pista (siguen el peralte, como la barrera)
	public static List<KitPlacementInput> Plan(string id, IReadOnlyList<float> spots, float halfWidth)
	{
		var result = new List<KitPlacementInput>();
		if (spots == null)
			return result;
		foreach (float s in spots)
		{
			result.Add(new KitPlacementInput { PieceId = id, Side = KitSide.Right, At = s, Lateral = halfWidth });
			result.Add(new KitPlacementInput { PieceId = id, Side = KitSide.Left, At = s, Lateral = -halfWidth });
		}
		return result;
	}

	// Dentro de un túnel o de sus bocas (de su tapa de entrada al final de la de salida)
	private static bool InsideTunnel(float s, float half, IReadOnlyList<TrackSpan> tunnels, float capLength)
	{
		foreach (TrackSpan t in tunnels)
		{
			if (s + half > t.Start - capLength && s - half < t.End + capLength)
				return true;
		}
		return false;
	}

	private static bool NearCheckpoint(float s, IReadOnlyList<float> checkpoints, float margin, float lapLength)
	{
		if (checkpoints == null)
			return false;
		foreach (float c in checkpoints)
		{
			float d = MathF.Abs(s - c);
			if (lapLength > 0f)
				d = MathF.Min(d, lapLength - d);
			if (d < margin)
				return true;
		}
		return false;
	}
}
