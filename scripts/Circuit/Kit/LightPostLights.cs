using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Ventana de las luces reales de los postes (spec docs/circuito-postes.md, 5.3), en m de s del poste respecto a tu nave
// (positivo, por delante)
public sealed class LightPostLightSettings
{
	public float Behind = 30f;         // aquí detrás, ya apagada…
	public float FullBehind = 15f;     // …y desde aquí, entera
	public float FullAhead = 95f;      // entera hasta aquí por delante…
	public float Ahead = 135f;         // …y aquí se enciende
	public float ShadowDistance = 30f; // más cerca que esto, el poste va a una luz con sombra…
	public float ShadowFull = 15f;     // …y aquí la sombra ya es entera

	// La ventana de w para los shaders (uniforme window de post_pool), en este orden
	public Vector4 Window => new(Behind, FullBehind, FullAhead, Ahead);
}

// Un punto de luz L_* de un poste ya colocado, en el mundo
public readonly struct LightPostPoint
{
	public readonly float S;
	public readonly Vector3 Position;
	public readonly Vector3 Direction;   // unitaria
	public readonly Vector3 Up;          // la marcha en planta: para orientar el foco

	public LightPostPoint(float s, Vector3 position, Vector3 direction, Vector3 up)
	{
		S = s;
		Position = position;
		Direction = direction;
		Up = up;
	}
}

// Reparto de las 6 luces reales de los postes (spec docs/circuito-postes.md, 5.3): las ShadowSlots primeras son las que
// dan sombra. Un punto tiene su luz mientras su peso pasa de 0; solo la cambia al entrar en la zona de sombra o salir de
// ella (|d| = ShadowDistance), donde la opacidad de la sombra es 0, así que el cambio no se ve. Búferes fijos: Update no
// asigna nada. Puro: sin Godot.
public sealed class LightPostLights
{
	public const int Slots = 6;
	public const int ShadowSlots = 2;

	private readonly float[] _s;
	private readonly float[] _distance;   // la de cada punto a tu nave en el último Update
	private readonly int[] _slotOf;       // luz de cada punto, −1 sin ella
	private readonly int[] _pointOf = new int[Slots];
	private readonly float[] _weight = new float[Slots];
	private readonly float[] _shadow = new float[Slots];
	private readonly float _lapLength;
	private readonly LightPostLightSettings _settings;

	public LightPostLights(IReadOnlyList<LightPostPoint> points, float lapLength, LightPostLightSettings settings)
	{
		_s = new float[points.Count];
		_distance = new float[points.Count];
		_slotOf = new int[points.Count];
		for (int j = 0; j < _s.Length; j++)
			_s[j] = points[j].S;
		Array.Fill(_slotOf, -1);
		Array.Fill(_pointOf, -1);
		_lapLength = lapLength;
		_settings = settings;
	}

	// Punto de cada luz (−1, libre), su peso y la opacidad de su sombra (0 en las que no la dan)
	public int PointOf(int slot) => _pointOf[slot];
	public float WeightOf(int slot) => _weight[slot];
	public float ShadowOpacityOf(int slot) => _shadow[slot];

	// Puntos con peso que se han quedado sin luz en el último Update: 0 con la ventana y las separaciones de la spec
	public int Unserved { get; private set; }

	public void Update(float playerS)
	{
		for (int j = 0; j < _s.Length; j++)
		{
			float d = Distance(_s[j], playerS, _lapLength);
			_distance[j] = d;
			int slot = _slotOf[j];
			if (slot >= 0 && (Weight(d, _settings) <= 0f || slot < ShadowSlots != InShadowZone(d)))
			{
				_slotOf[j] = -1;
				_pointOf[slot] = -1;
			}
		}

		Unserved = 0;
		for (int j = 0; j < _s.Length; j++)
		{
			if (_slotOf[j] >= 0 || Weight(_distance[j], _settings) <= 0f)
				continue;
			int slot = FreeSlot(InShadowZone(_distance[j]));
			if (slot < 0)
			{
				Unserved++;
				continue;
			}
			_slotOf[j] = slot;
			_pointOf[slot] = j;
		}

		for (int i = 0; i < Slots; i++)
		{
			int p = _pointOf[i];
			_weight[i] = p < 0 ? 0f : Weight(_distance[p], _settings);
			_shadow[i] = p < 0 || i >= ShadowSlots ? 0f : ShadowOpacity(_distance[p], _settings);
		}
	}

	private bool InShadowZone(float d) => MathF.Abs(d) < _settings.ShadowDistance;

	private int FreeSlot(bool shadow)
	{
		int end = shadow ? ShadowSlots : Slots;
		for (int i = shadow ? 0 : ShadowSlots; i < end; i++)
		{
			if (_pointOf[i] < 0)
				return i;
		}
		return -1;
	}

	// w(d): entra por delante, sale por detrás. La luz pintada lleva 1 − w con esta misma fórmula en post_weight
	// (shaders/track_kit/post_pool.gdshader): si cambia una, cambia la otra
	public static float Weight(float d, LightPostLightSettings settings) =>
		SmoothStep(-settings.Behind, -settings.FullBehind, d) * (1f - SmoothStep(settings.FullAhead, settings.Ahead, d));

	public static float ShadowOpacity(float d, LightPostLightSettings settings) =>
		1f - SmoothStep(settings.ShadowFull, settings.ShadowDistance, MathF.Abs(d));

	// s − playerS envuelta a ± media vuelta
	public static float Distance(float s, float playerS, float lapLength)
	{
		float d = s - playerS;
		return lapLength > 0f ? d - MathF.Floor(d / lapLength + 0.5f) * lapLength : d;
	}

	private static float SmoothStep(float from, float to, float x)
	{
		if (to <= from)
			return x < from ? 0f : 1f;
		float t = Math.Clamp((x - from) / (to - from), 0f, 1f);
		return t * t * (3f - 2f * t);
	}

	// ---------- Puntos ----------

	// Los focos L_* de un objeto del manifiesto en cada poste, con la transformación con la que se coloca (LightPosts), en
	// los dos lados. Los puntos sin datos de foco no cuentan
	public static List<LightPostPoint> Points(IReadOnlyList<KitManifestLight> lights, string obj, PostStyle style,
		IReadOnlyList<LightPostSpot> spots, Func<float, FramePoint> frame, float halfWidth)
	{
		var points = new List<LightPostPoint>();
		foreach (LightPostSpot spot in spots)
		{
			LightPostFrame post = LightPostLayout.PostFrame(frame(spot.S), style, spot.Side, halfWidth);
			foreach (KitManifestLight l in lights)
			{
				if (l.Object != obj || l.Position.Length < 3 || !l.IsSpot)
					continue;
				Vector3 position = post.PointAt(new Vector3(l.Position[0], l.Position[1], l.Position[2]), spot.Side);
				Vector3 direction = post.PointAt(new Vector3(l.Direction[0], l.Direction[1], l.Direction[2]), spot.Side) - post.Origin;
				points.Add(new LightPostPoint(spot.S, position, Vector3.Normalize(direction), post.Z));
			}
		}
		return points;
	}
}
