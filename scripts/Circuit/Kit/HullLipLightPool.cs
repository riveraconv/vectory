using Godot;
using Vectory.Core;
using Vectory.Ship;

namespace Vectory.Circuit;

// Las luces reales del labio de la barrera sobre los cascos (spec docs/circuito-luz-naves.md, 3), hijo de Track: hasta 9
// OmniLight3D sin sombra, creadas al montar, que solo tocan las naves. Dónde va cada una y cuánto, lo dice HullLipLights
// (puro); aquí solo se colocan. Solo con la barrera del kit.
public partial class HullLipLightPool : Node3D
{
	// Poco brillo: sin sombra, la luz cruza la nave y con el entero salían destellos en las toberas del lado contrario
	private const float Specular = 0.25f;
	private const float Attenuation = 1f;

	public Track Track;
	public HullLipLights Lights;
	// La del labio en la pista (BarrierLipLight × TrackLights^1,5)
	public float LipLight;

	private OmniLight3D[] _nodes;

	// La luz de ese lado de tu nave para la cabina, que está en otro mundo (spec 5): con × scale de energía
	public CockpitMirrorLight PlayerLight(int i, float scale)
	{
		System.Numerics.Vector3 p = Lights.PositionOf(i);
		return new CockpitMirrorLight
		{
			Position = new Vector3(p.X, p.Y, p.Z), Color = ColorOf(i), Energy = EnergyOf(i) * scale, Range = Lights.RangeOf(i),
			Attenuation = Attenuation, Specular = Specular
		};
	}

	private float EnergyOf(int i) => Lights.StrengthOf(i) * LipLight * Track.HullLipEnergy;
	private Color ColorOf(int i) => Palette.KitBarrierGlow.Lerp(Palette.KitCurveOrange, Lights.OrangeOf(i));

	public override void _Ready()
	{
		_nodes = new OmniLight3D[Lights.Count];
		for (int i = 0; i < _nodes.Length; i++)
		{
			_nodes[i] = new OmniLight3D
			{
				Name = $"HullLip{i}",
				Layers = RaceWeather.Layer,
				LightCullMask = i < HullLipLights.PlayerLights ? ShipHull3D.HullLayer : ShipHull3D.RivalLayer,
				LightColor = Palette.KitBarrierGlow,
				LightEnergy = 0f,
				OmniRange = Lights.RangeOf(i),
				OmniAttenuation = Attenuation,
				LightSpecular = Specular,
				ShadowEnabled = false,
				Visible = false
			};
			AddChild(_nodes[i]);
		}
	}

	// Cada frame, con las naves ya puestas; tu nave es la 0 y va primero
	public void SetShip(int ship, float s, float lateral)
	{
		Lights.SetShip(ship, s, lateral);
		Show(ship);
	}

	public void ClearShip(int ship)
	{
		Lights.ClearShip(ship);
		Show(ship);
	}

	private void Show(int ship)
	{
		if (ship == 0)
		{
			ShowLight(0);
			ShowLight(1);
		}
		else if (HullLipLights.PlayerLights + ship - 1 < Lights.Count)
			ShowLight(HullLipLights.PlayerLights + ship - 1);
	}

	private void ShowLight(int i)
	{
		OmniLight3D light = _nodes[i];
		float energy = EnergyOf(i);
		bool on = energy > 0f;
		if (light.Visible != on)
			light.Visible = on;
		if (!on)
			return;
		System.Numerics.Vector3 p = Lights.PositionOf(i);
		light.GlobalPosition = new Vector3(p.X, p.Y, p.Z);
		light.LightColor = ColorOf(i);
		light.LightEnergy = energy;
	}
}
