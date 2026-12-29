using System.Numerics;

namespace Vectory.Ship;

// Puntos extremos de cada casco 3D, en los ejes de la nave (spec docs/naves-8-movimiento.md, 3.9): los que pueden quedar
// más bajos al inclinarse. Lo escribe tools/make_hull_extremes.py a partir de los .glb: no se toca a mano.
public static class HullExtremes
{
	public static readonly Vector3[] Vector =
	{
		new(2.634f, -0.07f, 2.33f),
		new(2.6329f, -0.0721f, 2.3334f),
		new(2.6217f, -0.0842f, 2.7042f),
		new(2.6217f, -0.0842f, 2.3124f),
		new(2.6f, -0.0845f, 2.2477f),
		new(0.46f, -0.218f, -2.85f),
		new(2.6175f, -0.086f, 2.3093f),
		new(2.6f, -0.0947f, 2.3727f),
		new(2.6175f, -0.086f, 2.706f),
		new(0f, -0.218f, -3.9f),
		new(2.6f, -0.0946f, 2.325f),
		new(-0.366f, -0.31f, 1.845f),
		new(-0.366f, -0.31f, 2.595f),
		new(-2.6f, -0.0947f, 2.3727f),
		new(-2.6175f, -0.086f, 2.706f),
		new(-0.46f, -0.218f, -2.85f),
		new(-2.6f, -0.0946f, 2.325f),
		new(-2.6175f, -0.086f, 2.3093f),
		new(-2.6f, -0.0845f, 2.2477f),
		new(-2.6217f, -0.0842f, 2.3124f),
		new(-2.6217f, -0.0842f, 2.7042f),
		new(-2.6329f, -0.0721f, 2.3334f),
		new(-2.634f, -0.07f, 2.33f),
	};

	public static readonly Vector3[] Blade =
	{
		new(0.0055f, 0.0177f, -5.72f),
		new(1.554f, 0.0143f, 2.7458f),
		new(1.6017f, 0.0143f, 3.6057f),
		new(0.0042f, 0.0158f, -5.72f),
		new(1.6f, 0.012f, 3.6f),
		new(0.0023f, 0.0145f, -5.72f),
		new(0.0314f, -0.2278f, -3.1084f),
		new(0f, 0.014f, -5.72f),
		new(0.016f, -0.2327f, -3.1043f),
		new(0.0144f, -0.2327f, -3.1083f),
		new(0.0166f, -0.2327f, -3.1f),
		new(0f, -0.2343f, -3.1f),
		new(0f, -0.14f, 2.8f),
		new(-0.0144f, -0.2327f, -3.1083f),
		new(-0.0166f, -0.2327f, -3.1f),
		new(-1.6f, 0.012f, 3.6f),
		new(-0.016f, -0.2327f, -3.1043f),
		new(-0.0023f, 0.0145f, -5.72f),
		new(-0.0314f, -0.2278f, -3.1084f),
		new(-1.554f, 0.0143f, 2.7458f),
		new(-0.0042f, 0.0158f, -5.72f),
		new(-1.6017f, 0.0143f, 3.6057f),
		new(-0.0055f, 0.0177f, -5.72f),
	};

	public static readonly Vector3[] Hammer =
	{
		new(2.4992f, -0.5156f, -2.342f),
		new(2.4992f, -0.5156f, -2.058f),
		new(2.4977f, -0.5177f, -2.342f),
		new(2.4977f, -0.5177f, -2.058f),
		new(2.4956f, -0.5192f, -2.342f),
		new(2.4956f, -0.5192f, -2.058f),
		new(2.492f, -0.52f, -2.342f),
		new(2.492f, -0.52f, -2.058f),
		new(0.811f, -0.3695f, 1.6288f),
		new(0.5235f, -0.2642f, 2.506f),
		new(-2.492f, -0.52f, -2.342f),
		new(-0.3777f, -0.3695f, 1.8119f),
		new(-0.45f, -0.27f, 2.506f),
		new(-2.492f, -0.52f, -2.058f),
		new(-0.5235f, -0.2642f, 2.506f),
		new(-0.8061f, -0.3695f, 1.6348f),
		new(-2.4956f, -0.5192f, -2.342f),
		new(-2.4956f, -0.5192f, -2.058f),
		new(-2.4977f, -0.5177f, -2.342f),
		new(-2.4977f, -0.5177f, -2.058f),
		new(-2.4992f, -0.5156f, -2.342f),
		new(-2.4992f, -0.5156f, -2.058f),
	};
}
