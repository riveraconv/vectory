using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Una superficie de una pieza del túnel (un material), en sus coordenadas (spec docs/circuito-tunel.md, 3.3): x lateral
// (+x a la derecha de la marcha), y altura sobre la pista, z a lo largo de s. UV = (u del perfil, y / 11).
public sealed class TunnelSurface
{
	public Vector3[] Positions = Array.Empty<Vector3>();
	public Vector3[] Normals = Array.Empty<Vector3>();
	public Vector2[] Uvs = Array.Empty<Vector2>();
	public int[] Indices = Array.Empty<int>();
}

// Lo doblado de un túnel para un material: lo que pasa a una ArrayMesh
public sealed class TunnelMeshData
{
	public readonly List<Vector3> Positions = new();
	public readonly List<Vector3> Normals = new();
	public readonly List<Vector2> Uvs = new();
	public readonly List<Vector2> Uvs2 = new();
	public readonly List<int> Indices = new();
}

// Dobla las piezas por el marco de la pista (spec docs/circuito-tunel.md, 4.2), sin Godot: por cada vértice (x, y, z)
// de una pieza colocada en s0, con s = s0 + z · zScale y el marco en s, mundo = P(s) + B(s) · x · xScale + N(s) · y.
// Dos módulos seguidos piden el mismo s en su junta, así que comparten borde. UV2 = (s − entrada, u).
public static class TunnelBender
{
	public static void Bend(TunnelSurface piece, float s0, float zScale, float xScale, float tunnelStart,
		Func<float, FramePoint> frame, TunnelMeshData output)
	{
		int baseIndex = output.Positions.Count;
		for (int i = 0; i < piece.Positions.Length; i++)
		{
			Vector3 p = piece.Positions[i];
			float s = s0 + p.Z * zScale;
			FramePoint f = frame(s);
			output.Positions.Add(f.Position + f.Right * (p.X * xScale) + f.Normal * p.Y);

			// La normal con la inversa traspuesta de la escala, girada con el mismo marco
			Vector3 n = i < piece.Normals.Length ? piece.Normals[i] : Vector3.UnitY;
			var scaled = new Vector3(n.X / xScale, n.Y, zScale > 0f ? n.Z / zScale : n.Z);
			Vector3 world = f.Right * scaled.X + f.Normal * scaled.Y + f.Tangent * scaled.Z;
			float length = world.Length();
			output.Normals.Add(length > 1e-6f ? world / length : f.Normal);

			Vector2 uv = i < piece.Uvs.Length ? piece.Uvs[i] : Vector2.Zero;
			output.Uvs.Add(uv);
			output.Uvs2.Add(new Vector2(s - tunnelStart, uv.X));
		}
		for (int k = 0; k < piece.Indices.Length; k++)
			output.Indices.Add(piece.Indices[k] + baseIndex);
	}

	// Un túnel entero para un material: sus n módulos y sus dos bocas (las que tengan esa superficie)
	public static void BendTunnel(TunnelLayout layout, float xScale, TunnelSurface module, TunnelSurface mouthIn,
		TunnelSurface mouthOut, Func<float, FramePoint> frame, TunnelMeshData output)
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
