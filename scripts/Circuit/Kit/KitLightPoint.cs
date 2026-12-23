using System.Numerics;

namespace Vectory.Circuit;

// Un punto de luz (L_*) de una pieza colocada, ya en el mundo
public readonly struct KitLightPoint
{
	public readonly Vector3 Position;
	public readonly float S;          // s del punto, dentro de la vuelta
	public readonly float Energy;
	public readonly float Range;
	public readonly string Color;     // nombre de Palette
	public readonly int Side;         // +1 derecha, −1 izquierda

	public KitLightPoint(Vector3 position, float s, float energy, float range, string color, int side = 1)
	{
		Position = position;
		S = s;
		Energy = energy;
		Range = range;
		Color = color;
		Side = side >= 0 ? 1 : -1;
	}
}
