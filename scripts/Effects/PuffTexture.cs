using System;

namespace Vectory.Effects;

// Textura de las bocanadas del daño 3 (spec docs/naves-13-destruccion.md, 3.2), puffTex de la maqueta
// designs/naves-destruccion.html: un punto redondo comido por dos ruidos fbm. Lógica pura.
public static class PuffTexture
{
	public const int Size = 256;

	// Volumen (0–1, el segundo ruido) y alfa de cada píxel, fila a fila
	public static (float Shade, float Alpha)[] Pixels()
	{
		float[] coarse = Fbm(70, 5, 91), fine = Fbm(28, 4, 17);
		var pixels = new (float, float)[Size * Size];
		for (int y = 0; y < Size; y++)
			for (int x = 0; x < Size; x++)
			{
				int i = x + y * Size;
				float dx = x - Size / 2, dy = y - Size / 2;
				float a = Math.Clamp(1f - MathF.Sqrt(dx * dx + dy * dy) / (Size / 2), 0f, 1f);
				a = a * a * (3f - 2f * a);
				a *= Math.Clamp((coarse[i] - 0.3f) * 2.6f, 0f, 1f) * 0.75f + 0.25f * Math.Clamp((fine[i] - 0.35f) * 3f, 0f, 1f);
				pixels[i] = (fine[i], a);
			}
		return pixels;
	}

	private static float[] Fbm(float cell, int octaves, int seed)
	{
		var sum = new float[Size * Size];
		float weight = 1f, total = 0f;
		for (int k = 0; k < octaves; k++)
		{
			AddNoise(sum, MathF.Max(2f, cell / (1 << k)), seed + k * 7, weight);
			total += weight;
			weight *= 0.5f;
		}
		for (int i = 0; i < sum.Length; i++)
			sum[i] /= total;
		return sum;
	}

	// Ruido de valor que se repite en los bordes, con el generador de la maqueta (Park–Miller)
	private static void AddNoise(float[] sum, float cell, int seed, float weight)
	{
		int g = Math.Max(1, (int)MathF.Floor(Size / cell + 0.5f));
		var grid = new float[g * g];
		long state = seed;
		for (int i = 0; i < grid.Length; i++)
		{
			state = state * 16807 % 2147483647;
			grid[i] = (float)(state / 2147483647.0);
		}
		for (int y = 0; y < Size; y++)
		{
			float fy = (float)y / Size * g;
			int iy = (int)fy;
			float ty = fy - iy, sy = ty * ty * (3f - 2f * ty);
			int row = iy % g * g, next = (iy + 1) % g * g;
			for (int x = 0; x < Size; x++)
			{
				float fx = (float)x / Size * g;
				int ix = (int)fx;
				float tx = fx - ix, sx = tx * tx * (3f - 2f * tx);
				int a = ix % g, b = (ix + 1) % g;
				float top = grid[row + a] + (grid[row + b] - grid[row + a]) * sx;
				float bottom = grid[next + a] + (grid[next + b] - grid[next + a]) * sx;
				sum[x + y * Size] += weight * (top + (bottom - top) * sy);
			}
		}
	}
}
