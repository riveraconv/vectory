using Godot;

namespace Vectory.Ship;

// Una luz de la pista copiada en el mundo de la cabina (spec docs/circuito-luz-naves.md, 5), en el mundo de la carrera y
// ya con su energía de cabina. La rellena Track y la pone Cockpit3DView, que le aplica el factor de su nave.
public struct CockpitMirrorLight
{
	public const int Count = 4;   // 2 de paso y 2 del labio

	public Vector3 Position;
	public Color Color;
	public float Energy;        // 0: apagada
	public float Range;
	public float Attenuation;
	public float Specular;
}
