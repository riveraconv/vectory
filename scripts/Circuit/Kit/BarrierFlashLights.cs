using Godot;
using Vectory.Core;

namespace Vectory.Circuit;

// Luz real naranja del destello de la barrera del kit (spec docs/circuito-suelo-pianos-barrera.md, 8.1): una por lado, en
// el punto del impacto, a Height m de alto y Gap m delante de la cara, con energía Energy × la intensidad del destello en
// ese punto, sin sombras y fuera del grupo de luces de la barrera. Alumbra las piezas del kit, también la barrera (no
// las naves). El destello lo da BarrierFlash (puro); aquí solo se coloca. Hijo de Track; solo con la barrera del kit.
public partial class BarrierFlashLights : Node3D
{
	public Track Track;
	public float Energy = 5f;
	public float Range = 8f;
	public float Height = 0.75f;
	public float Gap = 0.3f;

	private readonly OmniLight3D[] _lights = new OmniLight3D[2];

	public override void _Ready()
	{
		for (int i = 0; i < _lights.Length; i++)
		{
			_lights[i] = new OmniLight3D
			{
				Name = i == (int)BarrierSide.Left ? "FlashLeft" : "FlashRight",
				LightColor = Palette.BarrierFlash,
				ShadowEnabled = false,
				// Las piezas y los cascos (spec docs/circuito-luz-naves.md, 2.3)
				LightCullMask = TrackKitBuilder.KitLayers | Vectory.Ship.ShipHull3D.HullLayer | Vectory.Ship.ShipHull3D.RivalLayer,
				OmniRange = Range,
				LightEnergy = 0f,
				Visible = false
			};
			AddChild(_lights[i]);
		}
	}

	// center: s del impacto; peak: intensidad del destello ahí (0: apagada)
	public void Set(BarrierSide side, float center, float peak)
	{
		OmniLight3D light = _lights[(int)side];
		if (light == null || Track == null)
			return;
		bool on = peak > 0f;
		if (light.Visible != on)
			light.Visible = on;
		if (!on)
			return;
		float sign = side == BarrierSide.Right ? 1f : -1f;
		System.Numerics.Vector3 p = Track.Frame.PointAt(center, sign * (Track.BarrierOffset - Gap), Height);
		light.GlobalPosition = new Vector3(p.X, p.Y, p.Z);
		light.LightEnergy = Energy * peak;
	}
}
