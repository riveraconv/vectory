using System.Numerics;

namespace Vectory.Ship;

// Contornos de choque de cada casco 3D (spec docs/naves-9-colision.md, 2.1): silueta en planta de su .glb, sin la sonda de
// BLADE, simplificada a 2 cm. Lado derecho, (x; f) con f hacia el morro. Los de una nave nueva los saca
// tools/make_hull_shapes.py; una prueba los compara con el casco.
public static class HullShapes
{
	public static readonly HullShape Vector = new(2.63f, 4f, 3.31f,
		new Vector2[] { new(0f, 4f), new(0.18f, 3.71f), new(0.32f, 3.42f), new(2.6f, -2.2f), new(2.63f, -2.33f), new(2.62f, -2.7f), new(1.09f, -3.31f) },
		new Vector2[] { new(0f, 4f), new(0.27f, 3.54f), new(0.43f, 3.07f), new(0.62f, 2.35f), new(0.89f, 0.6f) },
		new Vector2[] { new(0.89f, 0.6f), new(2.56f, -2.1f), new(2.63f, -2.33f), new(2.62f, -2.7f), new(1.09f, -3.31f) });

	public static readonly HullShape Blade = new(1.61f, 5.2f, 3.61f,
		new Vector2[] { new(0f, 5.2f), new(0.31f, 4.05f), new(1.3f, -0.93f), new(1.56f, -2.74f), new(1.6f, -3.61f) },
		new Vector2[] { new(0f, 5.2f), new(0.24f, 4.35f), new(0.46f, 3.3f), new(0.52f, 2.4f) },
		new Vector2[] { new(0.52f, 2.4f), new(0.87f, 1.13f), new(1.33f, -1.07f), new(1.56f, -2.74f), new(1.6f, -3.61f) });

	public static readonly HullShape Hammer = new(2.5f, 3.83f, 3f,
		new Vector2[] { new(0.29f, 3.83f), new(2.5f, 2.65f), new(2.5f, 1.69f), new(1.33f, -2.41f), new(0.74f, -3f) },
		new Vector2[] { new(0.29f, 3.83f), new(0.5f, 3.7f), new(0.54f, 3.13f) },
		new Vector2[] { new(0.54f, 3.13f), new(2.49f, 2.65f), new(2.49f, 1.69f), new(0.81f, 1.33f) },
		new Vector2[] { new(0.81f, 1.33f), new(0.98f, 1.03f), new(1.33f, -2f), new(1.33f, -2.41f), new(0.74f, -3f) });
}
