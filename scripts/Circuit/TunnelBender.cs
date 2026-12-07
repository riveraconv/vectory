using System;

namespace Vectory.Circuit;

// Una superficie de una pieza del túnel (un material), en sus coordenadas (spec docs/circuito-tunel.md, 3.3): x lateral
// (+x a la derecha de la marcha), y altura sobre la pista, z a lo largo de s. UV = (u del perfil, y / 11).
public sealed class TunnelSurface : KitSurface
{
}

// Lo doblado de un túnel para un material: lo que pasa a una ArrayMesh
public sealed class TunnelMeshData : KitMeshData
{
}

// Dobla las piezas por el marco de la pista (spec docs/circuito-tunel.md, 4.2) con TrackBender, el doblado común del
// kit (spec docs/circuito-kit-base.md, 2.3): por cada vértice (x, y, z) de una pieza colocada en s0, con
// s = s0 + z · zScale y el marco en s, mundo = P(s) + B(s) · x · xScale + N(s) · y. Dos módulos seguidos piden el mismo
// s en su junta, así que comparten borde. UV2 = (s − entrada, u). Los triángulos van tal cual (cull_disabled).
public static class TunnelBender
{
	public static void Bend(KitSurface piece, float s0, float zScale, float xScale, float tunnelStart,
		Func<float, FramePoint> frame, KitMeshData output)
	{
		TrackBender.Bend(piece, KitBend.Tunnel(s0, zScale, xScale, tunnelStart), frame, output);
	}

	// Un túnel entero para un material: sus n módulos y sus dos bocas (las que tengan esa superficie)
	public static void BendTunnel(TunnelLayout layout, float xScale, KitSurface module, KitSurface mouthIn,
		KitSurface mouthOut, Func<float, FramePoint> frame, KitMeshData output)
	{
		if (module != null)
		{
			for (int k = 0; k < layout.ModuleCount; k++)
				Bend(module, layout.ModuleStart(k), layout.ModuleScale, xScale, layout.Start, frame, output);
		}
		if (mouthIn != null)
			Bend(mouthIn, layout.MouthInStart, 1f, xScale, layout.Start, frame, output);
		if (mouthOut != null)
			Bend(mouthOut, layout.MouthOutStart, 1f, xScale, layout.Start, frame, output);
	}
}
