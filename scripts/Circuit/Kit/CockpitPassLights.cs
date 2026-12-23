using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Ajustes de las luces de paso de la cabina (spec docs/circuito-luz-naves.md, 5): m de vuelta hasta el poste
public sealed record CockpitPassSettings
{
	public float None { get; init; } = 28f;   // desde aquí, apagada
	public float Full { get; init; } = 10f;   // y hasta aquí, entera
}

// Qué copia cada una de las dos luces de paso de la cabina (spec docs/circuito-luz-naves.md, 5): el mundo de la cabina va
// aparte y no le llega ninguna luz de la pista. Junto a un poste, su punto de luz; dentro del túnel, una por lado, en la
// media de las suyas. Los postes se funden a 0 en los m en los que el grupo del túnel aún está apagado
// (TunnelLightLayout.GroupWeight), así que una luz solo cambia de dueño a 0. Puro; búferes fijos.
public sealed class CockpitPassLights
{
	public const int Slots = 2;

	private readonly LightPostPoint[] _points;
	private readonly TunnelLightLayout _tunnel;
	private readonly float _lap;
	private readonly CockpitPassSettings _settings;
	private readonly int[] _point = { -1, -1 };
	private readonly float[] _strength = new float[Slots];
	private readonly Vector3[] _position = new Vector3[Slots];

	// points y tunnel: los de la carrera, o null sin ellos
	public CockpitPassLights(IReadOnlyList<LightPostPoint> points, TunnelLightLayout tunnel, float lapLength, CockpitPassSettings settings = null)
	{
		_points = new LightPostPoint[points?.Count ?? 0];
		for (int i = 0; i < _points.Length; i++)
			_points[i] = points[i];
		_tunnel = tunnel;
		_lap = lapLength;
		_settings = settings ?? new CockpitPassSettings();
	}

	// Con true, las luces son las del túnel y StrengthOf es su energía (la suma de las de su lado); si no, las de los postes
	// y StrengthOf es su peso, de 0 a 1
	public bool InTunnel { get; private set; }
	public int PointOf(int slot) => _point[slot];   // el poste que copia, −1 sin ninguno
	public float StrengthOf(int slot) => _strength[slot];   // 0: apagada
	public Vector3 PositionOf(int slot) => _position[slot];
	// Puntos con peso sin luz en el último Update: 0 con las separaciones de los postes
	public int Unserved { get; private set; }

	// s: la de tu nave. El reparto del túnel (TunnelLightLayout.Update) lo lleva TrackLightPool
	public void Update(float s)
	{
		Unserved = 0;
		InTunnel = _tunnel != null && _tunnel.UsesTunnel(s);
		if (InTunnel)
		{
			for (int k = 0; k < Slots; k++)
				TakeTunnelSide(k);
			return;
		}

		float open = _tunnel == null ? 1f : 1f - _tunnel.GroupWeight(s);
		for (int i = 0; i < Slots; i++)
		{
			_strength[i] = _point[i] < 0 ? 0f : open * Weight(LightPostLights.Distance(_points[_point[i]].S, s, _lap), _settings);
			if (_strength[i] <= 0f)
				_point[i] = -1;
		}
		for (int p = 0; p < _points.Length; p++)
		{
			float w = open * Weight(LightPostLights.Distance(_points[p].S, s, _lap), _settings);
			if (w <= 0f || _point[0] == p || _point[1] == p)
				continue;
			int slot = _point[0] < 0 ? 0 : _point[1] < 0 ? 1 : -1;
			if (slot < 0)
			{
				Unserved++;
				continue;
			}
			_point[slot] = p;
			_strength[slot] = w;
			_position[slot] = _points[p].Position;
		}
	}

	private void TakeTunnelSide(int side)
	{
		_point[side] = -1;
		float sum = 0f;
		Vector3 at = Vector3.Zero;
		for (int m = 0; m < TunnelLightLayout.PerSide; m++)
		{
			int slot = side * TunnelLightLayout.PerSide + m;
			int p = _tunnel.PointOf(slot);
			float e = _tunnel.EnergyOf(slot);
			if (p < 0 || e <= 0f)
				continue;
			sum += e;
			at += _tunnel.PositionOf(p) * e;
		}
		_strength[side] = sum;
		if (sum > 0f)
			_position[side] = at / sum;
	}

	// 0 a None m, por delante o por detrás; 1 a Full m
	public static float Weight(float d, CockpitPassSettings settings)
	{
		float t = Math.Clamp((settings.None - MathF.Abs(d)) / MathF.Max(settings.None - settings.Full, 1e-3f), 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}
