using System.Collections.Generic;
using Godot;
using Vectory.Core;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Luces reales de los postes de luz (spec docs/circuito-postes.md, 5.3), hijo de Track: 6 SpotLight3D fijas, creadas al
// montar, dos de ellas con sombra. En carrera solo cambian valores: qué punto L_* lleva cada una, su energía y la opacidad
// de su sombra, según la s de tu nave; el reparto es de LightPostLights (puro). ShadowEnabled no cambia nunca.
public partial class LightPostPool : Node3D
{
	// Alumbran todas las piezas del kit, también la barrera (la capa de pista la llevan todas), los postes y los cascos (el
	// tuyo y los de los rivales, spec docs/circuito-luz-naves.md, 2.2); nunca la ciudad
	private const uint LitLayers = Vectory.Ship.ShipWorldLights.TrackLightLayer | LightPosts.PostLayer
		| Vectory.Ship.ShipHull3D.HullLayer | Vectory.Ship.ShipHull3D.RivalLayer;
	// Dan sombra las piezas y las naves, no los postes (capas 13 y 16)
	private const uint CasterLayers = TrackKitBuilder.KitLayers | Vectory.Ship.ShipHull3D.HullLayer | Vectory.Ship.ShipHull3D.RivalLayer;
	// Caída con la distancia y hacia el borde del cono: las de la maqueta 6 (decay 1,6 y penumbra 0,55), con las fórmulas
	// de Godot
	public const float DistanceAttenuation = 1.6f;
	private const float AngleAttenuation = 1.5f;

	private LightPostLights _lights;
	private List<LightPostPoint> _points;
	private SpotLight3D[] _nodes;
	private int[] _shown;      // punto que tiene puesto cada luz, para no recolocarla cada frame
	private float _energy;
	private float _playerS;
	private bool _hasPlayer;
	private float _postLight = 1f;

	// La luz de los postes de la ambientación (TrackAmbience.PostLight, o el ajuste en vivo de RaceAmbience)
	public float PostLight
	{
		get => _postLight;
		set
		{
			_postLight = value;
			if (_hasPlayer)
				Apply();
		}
	}

	// Los puntos del manifiesto y el color del tipo, tras Setup: los mismos para los charcos y los haces (LightPosts)
	public IReadOnlyList<KitManifestLight> Lights { get; private set; }
	public Color LightColor { get; private set; }
	// Para las luces de paso de la cabina (CockpitPassLights): los puntos, su energía a peso 1 y su alcance
	public IReadOnlyList<LightPostPoint> Points => _points;
	public float FullEnergy => _energy * _postLight;
	public float Range { get; private set; }
	public int PerPost { get; private set; }   // puntos de luz de cada poste: 2 en el pórtico

	// energy: E, la del tipo, calibrada en el juego (5.4). False, con aviso, si el manifiesto no trae focos para la pieza
	public bool Setup(Track track, TrackPieceDef def, PostStyle style, IReadOnlyList<LightPostSpot> spots, float energy,
		LightPostLightSettings settings)
	{
		KitManifest manifest = KitManifest.Parse(FileAccess.GetFileAsString(def.Manifest) ?? "");
		KitManifestLight spot = manifest?.Lights.Find(l => l.Object == def.Object && l.IsSpot);
		if (spot == null)
		{
			GD.PushWarning($"TrackKit: piece '{def.Id}': no spot lights in {def.Manifest}; its posts give no light");
			return false;
		}
		if (!Palette.TryGet(spot.Color, out Color color))
		{
			GD.PushWarning($"TrackKit: light color '{spot.Color}' not in Palette; using Cyan");
			color = Palette.Cyan;
		}
		Lights = manifest.Lights;
		LightColor = color;
		Range = spot.Range;
		_points = LightPostLights.Points(manifest.Lights, def.Object, style, spots, track.Frame.At, track.TrackWidth * 0.5f);
		PerPost = spots.Count > 0 ? _points.Count / spots.Count : 0;
		_lights = new LightPostLights(_points, track.LapLength, settings);
		_energy = energy;
		_nodes = new SpotLight3D[LightPostLights.Slots];
		_shown = new int[LightPostLights.Slots];
		for (int i = 0; i < _nodes.Length; i++)
		{
			_nodes[i] = new SpotLight3D
			{
				Name = $"PostLight{i}",
				// Su capa visual, la de la lluvia y las estrellas: las sondas de reflejo no la ven, y así no se quedan con la luz de
				// los postes de la salida, que es la que hay encendida cuando se capturan
				Layers = RaceWeather.Layer,
				LightCullMask = LitLayers,
				LightColor = color,
				LightEnergy = 0f,
				SpotRange = spot.Range,
				SpotAngle = spot.SpotAngle,
				SpotAttenuation = DistanceAttenuation,
				SpotAngleAttenuation = AngleAttenuation,
				ShadowEnabled = i < LightPostLights.ShadowSlots,
				ShadowCasterMask = CasterLayers,
				ShadowOpacity = 0f,
				Visible = false
			};
			_shown[i] = -1;
			AddChild(_nodes[i]);
		}
		return true;
	}

	// La s de tu nave, cada frame (Track.SetKitShip)
	public void SetPlayer(float s)
	{
		if (_lights == null)
			return;
		_playerS = s;
		_hasPlayer = true;
		Apply();
	}

	private void Apply()
	{
		_lights.Update(_playerS);
		for (int i = 0; i < _nodes.Length; i++)
		{
			SpotLight3D light = _nodes[i];
			int p = _lights.PointOf(i);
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
				LightPostPoint point = _points[p];
				Vector3 position = G(point.Position);
				light.LookAtFromPosition(position, position + G(point.Direction), G(point.Up));
			}
			light.LightEnergy = _energy * _postLight * _lights.WeightOf(i);
			if (i < LightPostLights.ShadowSlots)
				light.ShadowOpacity = _lights.ShadowOpacityOf(i);
			if (!light.Visible)
				light.Visible = true;
		}
	}

	private static Vector3 G(NVec3 v) => new(v.X, v.Y, v.Z);
}
