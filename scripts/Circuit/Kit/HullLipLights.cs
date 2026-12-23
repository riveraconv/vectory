using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Ajustes de la luz del labio en los cascos (spec docs/circuito-luz-naves.md, 3)
public sealed record HullLipLightSettings
{
	public float Height { get; init; } = 1.34f;          // m sobre la pista: la franja del labio
	public float Gap { get; init; } = 0.4f;              // m por dentro de la cara de la barrera
	public float PlayerRange { get; init; } = 16f;
	public float RivalRange { get; init; } = 12f;
	public float RivalStrength { get; init; } = 0.5f;
	public float RivalFull { get; init; } = 90f;         // m de vuelta hasta tu nave: hasta aquí, entera
	public float RivalNone { get; init; } = 120f;        // y desde aquí, apagada
}

// La luz del labio de la barrera en los cascos (spec docs/circuito-luz-naves.md, 3): la de la pista está pintada y no
// llega a las naves, así que se imita con luces pequeñas puestas en la franja, a la altura de cada nave en la vuelta. La
// nave 0, la tuya, lleva dos, una por barrera; cada rival, una, en su barrera más cercana. La cercanía no se calcula: sale
// de que la luz está en la barrera. El color, el azul del labio o su naranja en curvas y crestas. Puro; búferes fijos.
public sealed class HullLipLights
{
	public const int PlayerLights = 2;

	private readonly TrackFrame _frame;
	private readonly CurveOrangeSpans _curves;
	private readonly CurveOrangeSpans _crests;
	private readonly float _lateral;
	private readonly HullLipLightSettings _settings;
	private readonly Vector3[] _positions;
	private readonly float[] _strengths;
	private readonly float[] _oranges;
	private float _playerS;
	private bool _hasPlayer;

	public int Count => _strengths.Length;

	// barrierOffset: m del eje a la cara de la barrera. ships: tu nave y los rivales
	public HullLipLights(TrackFrame frame, float barrierOffset, CurveOrangeSpans curves, IReadOnlyList<TrackSpan> crests,
		float crestFade, int ships, HullLipLightSettings settings = null)
	{
		_frame = frame;
		_settings = settings ?? new HullLipLightSettings();
		_lateral = barrierOffset - _settings.Gap;
		_curves = curves ?? CurveOrangeSpans.Empty;
		_crests = BothSides(crests, frame.LapLength, crestFade);
		int count = PlayerLights + Math.Max(0, ships - 1);
		_positions = new Vector3[count];
		_strengths = new float[count];
		_oranges = new float[count];
	}

	// Los tramos de cresta, naranjas en las dos barreras, con la misma cuenta que los de curva
	private static CurveOrangeSpans BothSides(IReadOnlyList<TrackSpan> crests, float lap, float fade)
	{
		var spans = new List<OrangeSpan>();
		if (crests != null)
		{
			foreach (TrackSpan c in crests)
			{
				spans.Add(new OrangeSpan(c.Start, c.End - c.Start, KitSide.Left));
				spans.Add(new OrangeSpan(c.Start, c.End - c.Start, KitSide.Right));
			}
		}
		return new CurveOrangeSpans(spans, lap, fade);
	}

	public Vector3 PositionOf(int light) => _positions[light];
	public float StrengthOf(int light) => _strengths[light];   // 0: apagada
	public float OrangeOf(int light) => _oranges[light];       // 0 azul, 1 naranja

	public float RangeOf(int light) => light < PlayerLights ? _settings.PlayerRange : _settings.RivalRange;

	// ship 0: tu nave; va antes que los rivales, que se apagan según lo lejos que estén de ella
	public void SetShip(int ship, float s, float lateral)
	{
		if (ship == 0)
		{
			_playerS = s;
			_hasPlayer = true;
			Place(0, s, KitSide.Left, lateral, 1f);
			Place(1, s, KitSide.Right, lateral, 1f);
			return;
		}
		int light = PlayerLights + ship - 1;
		if (ship < 0 || light >= Count)
			return;
		Place(light, s, lateral < 0f ? KitSide.Left : KitSide.Right, lateral, _settings.RivalStrength * RivalFade(s));
	}

	public void ClearShip(int ship)
	{
		if (ship == 0)
			_strengths[0] = _strengths[1] = 0f;
		else if (ship > 0 && PlayerLights + ship - 1 < Count)
			_strengths[PlayerLights + ship - 1] = 0f;
	}

	private float RivalFade(float s)
	{
		if (!_hasPlayer)
			return 0f;
		float d = MathF.Abs(s - _playerS);
		if (_frame.LapLength > 0f)
		{
			d %= _frame.LapLength;
			d = MathF.Min(d, _frame.LapLength - d);
		}
		return Math.Clamp((_settings.RivalNone - d) / (_settings.RivalNone - _settings.RivalFull), 0f, 1f);
	}

	private void Place(int light, float s, KitSide side, float lateral, float strength)
	{
		float at = side == KitSide.Right ? _lateral : -_lateral;
		// Si ni en horizontal llega a la nave, no hace falta encenderla. Medio casco de margen
		if (strength <= 0f || MathF.Abs(at - lateral) > RangeOf(light) + HalfHull)
		{
			_strengths[light] = 0f;
			return;
		}
		_positions[light] = _frame.PointAt(s, at, _settings.Height);
		_strengths[light] = strength;
		_oranges[light] = MathF.Max(_curves.Factor(s, side), _crests.Factor(s, side));
	}

	private const float HalfHull = 6f;
}
