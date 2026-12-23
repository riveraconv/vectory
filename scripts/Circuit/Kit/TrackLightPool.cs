using Godot;

namespace Vectory.Circuit;

// Luces reales del túnel del kit (spec docs/circuito-tunel-wipeout.md, 5.3): un grupo fijo de 8 OmniLight3D sin sombras
// en los puntos L_* de alrededor de tu nave, con su color, su alcance y su caída. Alumbran las piezas, la barrera y las
// naves; el reparto y la energía son de TunnelLightLayout (puro). Fuera del tramo del túnel están ocultas: entran y salen
// con energía 0, así no salta. Solo se crea en los circuitos con túnel. Hijo de Track; Track le pasa la s del jugador y
// el reloj sale de sus elementos (se congela en pausa).
public partial class TrackLightPool : Node3D
{
	public const uint KitLayer = TrackKitBuilder.RealLitLayer;
	// Además de las piezas, la barrera (capa de pista) y las naves (tu casco y los rivales)
	public const uint TunnelLayers = KitLayer | Vectory.Ship.ShipWorldLights.TrackLightLayer
		| Vectory.Ship.ShipHull3D.HullLayer | Vectory.Ship.ShipHull3D.RivalLayer;

	public Track Track;

	private TunnelLightLayout _tunnel;
	private OmniLight3D[] _lights;
	private int[] _shown;          // punto que tiene puesto cada luz (para no recolocarla cada frame)
	private float _playerS;
	private bool _hasPlayer;

	public void Setup(TunnelLightLayout tunnel, Color color, float range, float attenuation)
	{
		_tunnel = tunnel;
		_lights = new OmniLight3D[TunnelLightLayout.Slots];
		_shown = new int[TunnelLightLayout.Slots];
		for (int i = 0; i < _lights.Length; i++)
		{
			_lights[i] = new OmniLight3D
			{
				Name = $"KitLight{i}",
				ShadowEnabled = false,
				LightCullMask = TunnelLayers,
				LightColor = color,
				OmniRange = range,
				OmniAttenuation = attenuation,
				LightEnergy = 0f,
				Visible = false
			};
			_shown[i] = -1;
			AddChild(_lights[i]);
		}
	}

	public void SetPlayer(float s)
	{
		_playerS = s;
		_hasPlayer = true;
	}

	public override void _Process(double delta)
	{
		if (_lights == null || !_hasPlayer)
			return;
		bool inside = _tunnel.UsesTunnel(_playerS);
		if (inside)
			_tunnel.Update(_playerS, Track?.Elements?.Time ?? 0f);
		for (int i = 0; i < _lights.Length; i++)
		{
			int p = inside ? _tunnel.PointOf(i) : -1;
			OmniLight3D light = _lights[i];
			if (p < 0)
			{
				if (light.Visible)
					light.Visible = false;
				_shown[i] = -1;
				continue;
			}
			if (_shown[i] != p)
			{
				_shown[i] = p;
				System.Numerics.Vector3 pos = _tunnel.PositionOf(p);
				light.GlobalPosition = new Vector3(pos.X, pos.Y, pos.Z);
			}
			light.LightEnergy = _tunnel.EnergyOf(i);
			if (!light.Visible)
				light.Visible = true;
		}
	}
}
