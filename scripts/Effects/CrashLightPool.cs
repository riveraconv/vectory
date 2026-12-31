using Godot;
using Vectory.Circuit;
using Vectory.Core;
using Vectory.Ship;

namespace Vectory.Effects;

// Las luces reales de los golpes (spec docs/naves-12-choques.md, 10.1), hijo de CollisionEffects: un grupo fijo de
// OmniLight3D sin sombra, creadas al montar la carrera, que alumbran las piezas de la pista, la barrera y los cascos. Las
// reglas son de CrashLights; aquí solo se colocan. Con la pausa no avanzan.
public partial class CrashLightPool : Node3D
{
	// Energía por unidad de fuerza. La maqueta da 48 cd, que con esta misma caída son 48 / π = 15,3; algo menos porque la luz
	// del destello de la barrera también es más floja en el juego que en la maqueta
	internal const float Energy = 13f;   // también la de los chispazos del daño 3
	private const float Attenuation = 2f;   // la caída de la maqueta: con el cuadrado de la distancia
	private const float Range = 34f;        // m
	// En 64 carreras simuladas (435 golpes) nunca hay más de 4 encendidas a la vez, y con 3 se quitaría alguna que aún se ve
	public const int Lights = 4;

	private readonly CrashLights _logic = new(Lights);
	private readonly OmniLight3D[] _nodes = new OmniLight3D[Lights];

	public override void _Ready()
	{
		for (int i = 0; i < _nodes.Length; i++)
		{
			_nodes[i] = new OmniLight3D
			{
				Name = $"CrashLight{i}",
				Layers = RaceWeather.Layer,   // fuera de las sondas de reflejo
				LightCullMask = TrackKitBuilder.KitLayers | ShipHull3D.HullLayer | ShipHull3D.RivalLayer,
				LightColor = Palette.CrashLight,
				LightEnergy = 0f,
				OmniRange = Range,
				OmniAttenuation = Attenuation,
				ShadowEnabled = false,
				Visible = false
			};
			AddChild(_nodes[i]);
		}
	}

	public CrashLights Logic => _logic;

	public void Hit(in CrashEvent e, float amount) => _logic.Hit(e, amount);

	public override void _Process(double delta)
	{
		_logic.Update((float)delta);
		for (int i = 0; i < _nodes.Length; i++)
		{
			OmniLight3D light = _nodes[i];
			float strength = _logic.StrengthOf(i);
			bool on = strength > 0f;
			if (light.Visible != on)
				light.Visible = on;
			if (!on)
				continue;
			System.Numerics.Vector3 p = _logic.PositionOf(i);
			light.GlobalPosition = new Vector3(p.X, p.Y, p.Z);
			light.LightEnergy = Energy * strength;
		}
	}
}
