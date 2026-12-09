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
public partial class TrackLightPool : Node3D
{
	public const uint KitLayer = TrackKitBuilder.RealLitLayer;

	public Track Track;
	public KitBlinkSettings Blink = new();

	private BarrierLightLayout _layout;
	private OmniLight3D[] _lights;
	private int[] _shown;          // punto que tiene puesto cada luz (para no recolocarla cada frame)
	private Color[] _colors;
	private float _playerS;
	private float _blur;
	private bool _hasPlayer;

	// orange: los tramos de curva, donde la luz pasa a naranja (15.1.4; null, ninguno)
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
		_lights = new OmniLight3D[_layout.Slots];
		_shown = new int[_layout.Slots];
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

	// blur: difuminado por velocidad (0–1); con 1 estas luces quedan apagadas y las pintan los shaders
	public void SetPlayer(float s, float blur)
	{
		_playerS = s;
		_blur = blur;
		_hasPlayer = true;
	}

	public override void _Process(double delta)
	{
		if (_layout == null || !_hasPlayer || _layout.Points.Count == 0)
			return;
		_layout.Update(_playerS, Track?.Elements?.Time ?? 0f, Blink, _blur);

		IReadOnlyList<KitLightPoint> points = _layout.Points;
		for (int i = 0; i < _lights.Length; i++)
		{
			int p = _layout.PointOf(i);
			OmniLight3D light = _lights[i];
			// Apagada por el parpadeo se queda visible con energía 0: así no se enciende y apaga el nodo cada ciclo
			if (p < 0)
			{
				if (light.Visible)
					light.Visible = false;
				_shown[i] = -1;
				continue;
			}
			float energy = _layout.EnergyOf(i);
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
}
