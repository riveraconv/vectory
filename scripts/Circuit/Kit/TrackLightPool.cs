using System.Collections.Generic;
using Godot;
using Vectory.Core;

namespace Vectory.Circuit;

// Luces reales de la barrera del kit (spec docs/circuito-suelo-pianos-barrera.md, 4.5): un grupo fijo de OmniLight3D
// sin sombras, cuatro por lado, en los puntos L_* de alrededor de tu nave, con su parpadeo y, en los tramos de curva de
// la barrera exterior, su naranja (15.1.4, CurveOrangeSpans); el reparto y la energía son
// de BarrierLightLayout (puro). Solo iluminan la capa TrackKitBuilder.RealLitLayer, la de las piezas menos la barrera:
// las naves (capas propias) no cambian. Hijo de
// Track; Track le pasa la s del jugador y el reloj sale de sus elementos (se congela en pausa).
// Túnel del kit (spec docs/circuito-tunel-wipeout.md, 5.3): con TunnelLightLayout, en el tramo de un túnel la fila de la
// barrera se apaga con su GroupWeight (como con el difuminado por velocidad) y, ya del todo dentro, las mismas 8 luces
// pasan a los puntos del túnel, con su color, su alcance, su caída y su capa (también la barrera y las naves): solo
// cambian valores, sin crear nodos. El cambio de grupo se hace con todas a energía 0, así no salta.
public partial class TrackLightPool : Node3D
{
	public const uint KitLayer = TrackKitBuilder.RealLitLayer;
	// Las del túnel alumbran además la barrera (capa de pista) y las naves (tu casco y los rivales)
	public const uint TunnelLayers = KitLayer | Vectory.Ship.ShipWorldLights.TrackLightLayer
		| Vectory.Ship.ShipHull3D.HullLayer | Vectory.Ship.ShipHull3D.RivalLayer;
	public const float BarrierAttenuation = 1f;   // la de siempre (la de OmniLight3D por defecto)
	public const int Slots = 8;

	public Track Track;
	public KitBlinkSettings Blink = new();
	// Las de la barrera × esto: TrackLights^1,5 de la ambientación (spec circuito-luz-ambiente, 4.5); las del túnel no
	public float BarrierEnergyScale = 1f;

	private BarrierLightLayout _layout;
	private TunnelLightLayout _tunnel;
	private Color _tunnelColor;
	private float _tunnelRange = TunnelLightLayout.DefaultRange;
	private float _tunnelAttenuation = TunnelLightLayout.DefaultAttenuation;
	private OmniLight3D[] _lights;
	private int[] _shown;          // punto que tiene puesto cada luz (para no recolocarla cada frame)
	private Color[] _colors;
	private float _playerS;
	private float _blur;
	private bool _hasPlayer;
	private bool _tunnelMode;

	// orange: los tramos de curva, donde la luz pasa a naranja (15.1.4; null, ninguno). Sin puntos (un circuito con túnel
	// y sin luces en la barrera), solo las del túnel
	public void Setup(IReadOnlyList<KitLightPoint> points, float lapLength, float spacing, CurveOrangeSpans orange = null)
	{
		_layout = new BarrierLightLayout(points, lapLength, spacing);
		IReadOnlyList<KitLightPoint> sorted = _layout.Points;
		_colors = new Color[sorted.Count];
		for (int i = 0; i < sorted.Count; i++)
		{
			if (!Palette.TryGet(sorted[i].Color, out _colors[i]))
			{
				GD.PushWarning($"TrackKit: light color '{sorted[i].Color}' not in Palette; using Cyan");
				_colors[i] = Palette.Cyan;
			}
			float o = orange?.Factor(sorted[i].S, sorted[i].Side > 0 ? KitSide.Right : KitSide.Left) ?? 0f;
			if (o > 0f)
				_colors[i] = _colors[i].Lerp(Palette.KitCurveOrange, o);
		}
		_lights = new OmniLight3D[Slots];
		_shown = new int[Slots];
		for (int i = 0; i < _lights.Length; i++)
		{
			_lights[i] = new OmniLight3D
			{
				Name = $"KitLight{i}",
				ShadowEnabled = false,
				LightCullMask = KitLayer,
				LightEnergy = 0f,
				Visible = false
			};
			_shown[i] = -1;
			AddChild(_lights[i]);
		}
	}

	// Las luces del túnel (después de Setup): su reparto, su color (Palette.TunnelLight), su alcance y su caída
	public void SetupTunnel(TunnelLightLayout tunnel, Color color, float range, float attenuation)
	{
		_tunnel = tunnel != null && tunnel.Count > 0 ? tunnel : null;
		_tunnelColor = color;
		_tunnelRange = range;
		_tunnelAttenuation = attenuation;
	}

	// blur: difuminado por velocidad (0–1); con 1 estas luces quedan apagadas y las pintan los shaders
	public void SetPlayer(float s, float blur)
	{
		_playerS = s;
		_blur = blur;
		_hasPlayer = true;
	}

	// El difuminado de la fila de la barrera con el del túnel: las reales bajan a w · (1 − blur) · (1 − g)
	public static float CombinedBlur(float blur, float group) =>
		group > 0f ? 1f - (1f - blur) * (1f - group) : blur;

	public override void _Process(double delta)
	{
		if (_lights == null || !_hasPlayer)
			return;
		float time = Track?.Elements?.Time ?? 0f;
		bool tunnel = _tunnel != null && _tunnel.UsesTunnel(_playerS);
		if (tunnel != _tunnelMode)
			SwitchGroup(tunnel);
		if (tunnel)
			ProcessTunnel(time);
		else
			ProcessBarrier(time);
	}

	// De un grupo al otro (con todas a 0): capa, caída y, al recolocarse, color y alcance
	private void SwitchGroup(bool tunnel)
	{
		_tunnelMode = tunnel;
		for (int i = 0; i < _lights.Length; i++)
		{
			OmniLight3D light = _lights[i];
			light.LightCullMask = tunnel ? TunnelLayers : KitLayer;
			light.OmniAttenuation = tunnel ? _tunnelAttenuation : BarrierAttenuation;
			light.LightEnergy = 0f;
			_shown[i] = -1;
		}
	}

	private void ProcessBarrier(float time)
	{
		if (_layout.Points.Count == 0)
		{
			HideAll();
			return;
		}
		float group = _tunnel?.GroupWeight(_playerS) ?? 0f;
		_layout.Update(_playerS, time, Blink, CombinedBlur(_blur, group));

		IReadOnlyList<KitLightPoint> points = _layout.Points;
		for (int i = 0; i < _lights.Length; i++)
		{
			int p = i < _layout.Slots ? _layout.PointOf(i) : -1;
			OmniLight3D light = _lights[i];
			// Apagada por el parpadeo se queda visible con energía 0: así no se enciende y apaga el nodo cada ciclo
			if (p < 0)
			{
				if (light.Visible)
					light.Visible = false;
				_shown[i] = -1;
				continue;
			}
			float energy = _layout.EnergyOf(i) * BarrierEnergyScale;
			if (_shown[i] != p)
			{
				_shown[i] = p;
				System.Numerics.Vector3 pos = points[p].Position;
				light.GlobalPosition = new Vector3(pos.X, pos.Y, pos.Z);
				light.LightColor = _colors[p];
				light.OmniRange = points[p].Range;
			}
			light.LightEnergy = energy;
			if (!light.Visible)
				light.Visible = true;
		}
	}

	private void ProcessTunnel(float time)
	{
		_tunnel.Update(_playerS, time);
		for (int i = 0; i < _lights.Length; i++)
		{
			int p = i < TunnelLightLayout.Slots ? _tunnel.PointOf(i) : -1;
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
				light.LightColor = _tunnelColor;
				light.OmniRange = _tunnelRange;
			}
			light.LightEnergy = _tunnel.EnergyOf(i);
			if (!light.Visible)
				light.Visible = true;
		}
	}

	private void HideAll()
	{
		for (int i = 0; i < _lights.Length; i++)
		{
			if (_lights[i].Visible)
				_lights[i].Visible = false;
			_shown[i] = -1;
		}
	}
}
