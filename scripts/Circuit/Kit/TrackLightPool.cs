using System.Collections.Generic;
using Godot;
using Vectory.Core;

namespace Vectory.Circuit;

// Luces reales del kit de circuito (spec docs/circuito-kit-base.md, 4.4): un grupo fijo de OmniLight3D sin sombras que
// se recolocan en los puntos L_* más cercanos al jugador, con fundido (el reparto es KitLightPool, puro). Solo iluminan
// la capa 1, la de las piezas: las naves (capas propias) no cambian. Hijo de Track; Main le pasa la s del jugador.
public partial class TrackLightPool : Node3D
{
	public const uint KitLayer = 1u;

	public int LightCount = 6;
	public int ReassignFrames = 3;
	public float FadeTime = 0.25f;

	private KitLightPool _pool;
	private OmniLight3D[] _lights;
	private int[] _shown;          // punto que tiene puesto cada luz (para no recolocarla cada frame)
	private float[] _colorEnergy;  // energía de cada punto
	private Color[] _colors;
	private float _playerS;
	private bool _hasPlayer;
	private int _frame;

	public void Setup(IReadOnlyList<KitLightPoint> points, float lapLength)
	{
		_pool = new KitLightPool(points, LightCount, lapLength);
		IReadOnlyList<KitLightPoint> sorted = _pool.Points;
		_colors = new Color[sorted.Count];
		_colorEnergy = new float[sorted.Count];
		for (int i = 0; i < sorted.Count; i++)
		{
			if (!Palette.TryGet(sorted[i].Color, out _colors[i]))
			{
				GD.PushWarning($"TrackKit: light color '{sorted[i].Color}' not in Palette; using Cyan");
				_colors[i] = Palette.Cyan;
			}
			_colorEnergy[i] = sorted[i].Energy;
		}
		_lights = new OmniLight3D[_pool.Slots];
		_shown = new int[_pool.Slots];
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

	public void SetPlayer(float s)
	{
		_playerS = s;
		_hasPlayer = true;
	}

	public override void _Process(double delta)
	{
		if (_pool == null || _lights.Length == 0 || _pool.Points.Count == 0)
			return;
		if (_hasPlayer && _frame++ % System.Math.Max(1, ReassignFrames) == 0)
			_pool.Assign(_playerS);
		_pool.Fade((float)delta, FadeTime);

		IReadOnlyList<KitLightPoint> points = _pool.Points;
		for (int i = 0; i < _lights.Length; i++)
		{
			int p = _pool.PointOf(i);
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
				System.Numerics.Vector3 pos = points[p].Position;
				light.GlobalPosition = new Vector3(pos.X, pos.Y, pos.Z);
				light.LightColor = _colors[p];
				light.OmniRange = points[p].Range;
			}
			light.LightEnergy = _colorEnergy[p] * _pool.WeightOf(i);
			if (!light.Visible)
				light.Visible = true;
		}
	}
}
