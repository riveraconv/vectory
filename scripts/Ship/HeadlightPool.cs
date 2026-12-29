using System;

namespace Vectory.Ship;

// La mancha de luz de los faros en el suelo (spec docs/luces-faros.md, 2): su forma, en metros. Dos
// lóbulos, uno por faro, que nacen junto al morro (PoolAhead), se abren con la distancia y se pierden antes de los bordes. Puro.
public readonly record struct HeadlightPool
{
	public HeadlightPool() { }

	public float Width { get; init; } = 36f;         // m: ancho del rectángulo que la contiene
	public float Length { get; init; } = 75f;        // m: largo
	public float Rise { get; init; } = 7f;           // m desde el principio hasta el máximo
	public float Falloff { get; init; } = 1.7f;      // exponente de la caída con la distancia
	public float LobeWidth { get; init; } = 4.5f;    // m: semiancho de cada lóbulo al principio
	public float LobeSpread { get; init; } = 0.2f;  // m más de semiancho por metro de distancia
	public float LobeOffset { get; init; } = 1.5f;   // m del centro a cada lóbulo al principio
	public float LobeAngle { get; init; } = 0.08f;   // m más hacia fuera por metro de distancia

	// Largas: más lejos y más estrecha
	public static HeadlightPool HighBeam => new()
	{
		Width = 26f, Length = 150f, Rise = 25f, Falloff = 1.2f, LobeWidth = 3f, LobeSpread = 0.05f, LobeOffset = 1f, LobeAngle = 0.015f
	};

	// Lo que puede subir o bajar la pista por metro: tan 15°, la pendiente máxima (spec docs/pista-3d.md)
	private const float MaxSlope = 0.268f;

	// Alto de la caja en la que se pinta, centrada en la pista: caben la mayor subida y la mayor bajada en todo su largo
	public float BoxHeight => 2f * MaxSlope * Length;

	// 0–1, sin normalizar al máximo: x, m hacia un lado del centro; z, m por delante del principio de la mancha
	public float At(float x, float z)
	{
		if (z <= 0f || z >= Length || MathF.Abs(x) >= Width * 0.5f)
			return 0f;
		float along = Smooth(z / Rise) * MathF.Pow(1f - z / Length, Falloff);
		float w = LobeWidth + LobeSpread * z;
		float c = LobeOffset + LobeAngle * z;
		float left = (x + c) / w, right = (x - c) / w;
		float across = 0.5f * (MathF.Exp(-2f * left * left) + MathF.Exp(-2f * right * right));
		// los últimos metros de cada lado, a cero: el rectángulo no se ve
		float edge = Smooth((Width * 0.5f - MathF.Abs(x)) / (Width * 0.15f));
		return along * across * edge;
	}

	// La mancha en width × height píxeles, 0–255 en sRGB y con el máximo a 255. Fila 0: la más lejana
	public byte[] Pixels(int width, int height)
	{
		var values = new float[width * height];
		float max = 0f;
		for (int row = 0; row < height; row++)
		{
			for (int col = 0; col < width; col++)
			{
				float x = ((col + 0.5f) / width - 0.5f) * Width;
				float z = (1f - (row + 0.5f) / height) * Length;
				float v = At(x, z);
				values[row * width + col] = v;
				max = MathF.Max(max, v);
			}
		}
		var pixels = new byte[values.Length];
		if (max <= 0f)
			return pixels;
		for (int i = 0; i < values.Length; i++)
			pixels[i] = (byte)MathF.Round(ToSrgb(values[i] / max) * 255f);
		return pixels;
	}

	// Cuánto queda con la nave a h m por encima de su altura de vuelo
	public static float HeightFactor(float h, float fadeHeight) =>
		fadeHeight <= 0f ? 0f : Math.Clamp(1f - MathF.Max(0f, h) / fadeHeight, 0f, 1f);

	private static float ToSrgb(float v) => v <= 0.0031308f ? v * 12.92f : 1.055f * MathF.Pow(v, 1f / 2.4f) - 0.055f;

	private static float Smooth(float t)
	{
		t = Math.Clamp(t, 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}
