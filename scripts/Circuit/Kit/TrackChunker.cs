using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Un trozo de malla: los triángulos de un tramo de s, con su caja
public sealed class KitChunk
{
	public int Index;
	public KitMeshData Mesh = new();
	public Vector3 Min;
	public Vector3 Max;
}

// Corta lo doblado en trozos de ChunkLength m de s (spec docs/circuito-kit-base.md, 2.4), para que Godot descarte los que
// no se ven. Cada triángulo va al trozo de la s de su centro (dentro de la vuelta). Puro.
public static class TrackChunker
{
	public const float DefaultChunkLength = 100f;

	public static int ChunkCount(float lapLength, float chunkLength) =>
		chunkLength > 0f ? Math.Max(1, (int)MathF.Ceiling(lapLength / chunkLength - 1e-4f)) : 1;

	public static int ChunkOf(float s, float lapLength, float chunkLength)
	{
		int count = ChunkCount(lapLength, chunkLength);
		float wrapped = lapLength > 0f ? s - MathF.Floor(s / lapLength) * lapLength : s;
		return Math.Clamp((int)MathF.Floor(wrapped / chunkLength), 0, count - 1);
	}

	// Los trozos que tienen algo, en orden de s
	public static List<KitChunk> Split(KitMeshData data, float lapLength, float chunkLength)
	{
		var result = new List<KitChunk>();
		int count = ChunkCount(lapLength, chunkLength);
		var byChunk = new List<int>[count];
		for (int t = 0; t + 2 < data.Indices.Count; t += 3)
		{
			float s = (data.S[data.Indices[t]] + data.S[data.Indices[t + 1]] + data.S[data.Indices[t + 2]]) / 3f;
			int c = ChunkOf(s, lapLength, chunkLength);
			(byChunk[c] ??= new List<int>()).Add(t);
		}

		var map = new int[data.Positions.Count];
		Array.Fill(map, -1);
		var touched = new List<int>();
		for (int c = 0; c < count; c++)
		{
			if (byChunk[c] == null)
				continue;
			var chunk = new KitChunk { Index = c };
			KitMeshData m = chunk.Mesh;
			foreach (int t in byChunk[c])
			{
				for (int k = 0; k < 3; k++)
				{
					int v = data.Indices[t + k];
					if (map[v] < 0)
					{
						map[v] = m.Positions.Count;
						touched.Add(v);
						m.Positions.Add(data.Positions[v]);
						m.Normals.Add(data.Normals[v]);
						m.Uvs.Add(data.Uvs[v]);
						m.Uvs2.Add(data.Uvs2[v]);
						m.Colors.Add(v < data.Colors.Count ? data.Colors[v] : Vector4.Zero);
						m.S.Add(data.S[v]);
					}
					m.Indices.Add(map[v]);
				}
			}
			foreach (int v in touched)
				map[v] = -1;
			touched.Clear();

			chunk.Min = new Vector3(float.MaxValue);
			chunk.Max = new Vector3(float.MinValue);
			foreach (Vector3 p in m.Positions)
			{
				chunk.Min = Vector3.Min(chunk.Min, p);
				chunk.Max = Vector3.Max(chunk.Max, p);
			}
			result.Add(chunk);
		}
		return result;
	}
}
