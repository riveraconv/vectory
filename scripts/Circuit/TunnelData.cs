using System;

namespace Vectory.Circuit;

// Reparto de un túnel de paneles en módulos y bocas (spec docs/circuito-tunel.md, 4.1), sin Godot. La validación de
// los tramos (sección 2) es la de siempre: TrackElementValidation, que ya usa Track.
public readonly struct TunnelLayout
{
	public readonly float Start;          // a: m de la entrada sobre el eje
	public readonly float End;            // b
	public readonly int ModuleCount;      // n = max(1, round(Lt / 8))
	public readonly float ModuleLength;   // Lm = Lt / n

	public TunnelLayout(float start, float end, int moduleCount, float moduleLength)
	{
		Start = start;
		End = end;
		ModuleCount = moduleCount;
		ModuleLength = moduleLength;
	}

	public float Length => End - Start;

	// s0 del módulo k (0…n−1)
	public float ModuleStart(int k) => Start + k * ModuleLength;

	// La z del módulo (0…8 en la pieza) se escala por Lm / 8
	public float ModuleScale => ModuleLength / TunnelData.ModuleLength;

	// La boca de entrada va justo antes (su cara frontal en a − 1,6) y la de salida empieza en b
	public float MouthInStart => Start - TunnelData.MouthLength;
	public float MouthOutStart => End;
}

public static class TunnelData
{
	public const float ModuleLength = 8f;        // m: el de la pieza de Blender
	public const float MouthLength = 1.6f;
	public const float ProfileHalfWidth = 14f;   // W de la pieza: medio ancho de la pista de la maqueta (12) + 2
	public const float WallMargin = 2f;          // m entre el borde de la pista y la pared

	public static TunnelLayout Layout(TrackSpan span)
	{
		float length = span.Length;
		// Math.round de la maqueta: los medios van hacia arriba
		int n = Math.Max(1, (int)MathF.Round(length / ModuleLength, MidpointRounding.AwayFromZero));
		return new TunnelLayout(span.Start, span.End, n, length / n);
	}

	// Escala de la x de las piezas para una pista de otro ancho: (medio ancho + 2) / 14
	public static float LateralScale(float halfTrackWidth) => (halfTrackWidth + WallMargin) / ProfileHalfWidth;
}
