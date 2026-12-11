using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Ajustes de las luces reales del túnel (spec docs/circuito-tunel-wipeout.md, 5.3 y 10); los pone Track desde el Inspector
public sealed class TunnelLightSettings
{
	public float Energy = TunnelLightLayout.DefaultEnergy;
	public float Before = TunnelLightLayout.DefaultBefore;       // m antes de la boca de entrada en los que empieza el tramo
	public float After = TunnelLightLayout.DefaultAfter;         // m después de la de salida en los que acaba
	public float GroupFade = TunnelLightLayout.DefaultGroupFade; // m de fundido de la fila de la barrera al entrar y salir del tramo
	public float BeatBoost = TunnelLightLayout.DefaultBeatBoost;
	public float BeatSpeed = TunnelBeat.DefaultSpeed;
	public float BeatFrequency = TunnelBeat.DefaultFrequency;
}

// Luces reales dentro del túnel (spec docs/circuito-tunel-wipeout.md, 5.3), sin Godot. Con tu nave de a − 40 a b + 25 de
// un túnel (inicio a, fin b), el grupo de 8 luces pasa de la fila de la barrera a los puntos L_TunnelLight_*: 4 a lo
// largo × 2 lados. Con d = s − a y los puntos de un lado cada p m (8 con módulos de 24; en ls = (j + ½) · p), j0 =
// floor(d / p) − 1 y los puntos j0…j0 + 3 que existan. Energía E · w · (1 + 0,3 · beat(s del punto)), con w = max(0, 1 −
// ((ls − d − 8) / 19,2)²) y el latido de TunnelBeat (el mismo de la línea del techo).
// Sin saltos (decisiones de la etapa 3): el punto que entra en el grupo lo hace a 2,5 p por delante, donde w aún vale
// 0,61; sube de 0 a w entre 2,5 p y 2 p (de 20 a 16 m con p = 8). El que sale lo hace a 1,5 p por detrás, ya con w = 0
// con p = 8; con túneles cortos (p menor) baja también a 0 entre −p y −1,5 p. En d = 100 o d = −10 (spec, prueba 13) no
// cambia nada. El fundido de 0,25 s de la spec ya no existe: la fila de la barrera se apaga con GroupWeight, de 0 a 1
// en los primeros GroupFade m del tramo y de 1 a 0 en los últimos, donde las del túnel todavía están a 0; el grupo pasa
// a ellas con GroupWeight = 1. Sin basura por frame: búferes fijos.
public sealed class TunnelLightLayout
{
	public const int PerSide = 4;
	public const int Slots = 2 * PerSide;
	public const float WindowLead = 8f;     // m: el pico de la ventana va por delante de tu nave
	public const float WindowWidth = 19.2f;
	public const float DefaultEnergy = 6f;
	public const float DefaultRange = 30f;
	public const float DefaultAttenuation = 2f;   // caída cuadrática
	public const float DefaultBefore = 40f;
	public const float DefaultAfter = 25f;
	public const float DefaultGroupFade = 10f;
	public const float DefaultBeatBoost = 0.3f;
	public const float DefaultPitch = 8f;

	private readonly struct Run
	{
		public readonly float Start;   // a: s de la boca de entrada
		public readonly float Length;  // Lt
		public readonly int First;     // primer punto de este lado en los búferes
		public readonly int Count;
		public readonly float Origin;  // ls del borde de la primera celda (el del primer punto − p / 2)
		public readonly float Pitch;   // p

		public Run(float start, float length, int first, int count, float origin, float pitch)
		{
			Start = start;
			Length = length;
			First = first;
			Count = count;
			Origin = origin;
			Pitch = pitch;
		}
	}

	private readonly Run[] _runs;            // por túnel, dos: derecha (2t) e izquierda (2t + 1)
	private readonly float[] _starts;        // a de cada túnel
	private readonly float[] _lengths;       // Lt de cada túnel
	private readonly Vector3[] _positions;
	private readonly float[] _s;             // s del punto en la vuelta
	private readonly float[] _local;         // ls: s del punto desde la boca de entrada
	private readonly float _lap;
	private readonly TunnelLightSettings _settings;
	private readonly int[] _slotPoint = new int[Slots];
	private readonly float[] _slotWeight = new float[Slots];
	private readonly float[] _slotEnergy = new float[Slots];

	public int Count => _positions.Length;
	public int TunnelCount => _starts.Length;
	public TunnelLightSettings Settings => _settings;

	// tunnels: los tramos del túnel del kit; points: los L_TunnelLight_* ya en el mundo (TrackKitBuilder), con su s y su lado
	public TunnelLightLayout(IReadOnlyList<TrackSpan> tunnels, IReadOnlyList<KitLightPoint> points, float lapLength,
		TunnelLightSettings settings = null)
	{
		_lap = lapLength;
		_settings = settings ?? new TunnelLightSettings();
		int n = tunnels?.Count ?? 0;
		_starts = new float[n];
		_lengths = new float[n];
		_runs = new Run[2 * n];
		var positions = new List<Vector3>();
		var sList = new List<float>();
		var local = new List<float>();
		var side = new List<(float Ls, int Index)>();
		for (int t = 0; t < n; t++)
		{
			float a = tunnels[t].Start;
			float length = tunnels[t].Length;
			_starts[t] = a;
			_lengths[t] = length;
			for (int k = 0; k < 2; k++)
			{
				int wanted = k == 0 ? 1 : -1;
				side.Clear();
				if (points != null)
				{
					for (int i = 0; i < points.Count; i++)
					{
						KitLightPoint q = points[i];
						if (q.Side != wanted)
							continue;
						float ls = Wrap(q.S - a);
						if (ls <= length + 0.5f)
							side.Add((ls, i));
					}
				}
				side.Sort((x, y) => x.Ls.CompareTo(y.Ls));
				int first = positions.Count;
				foreach ((float ls, int index) in side)
				{
					positions.Add(points[index].Position);
					sList.Add(Wrap(points[index].S));
					local.Add(ls);
				}
				int count = side.Count;
				float pitch = count >= 2 ? (local[first + count - 1] - local[first]) / (count - 1) : DefaultPitch;
				pitch = MathF.Max(pitch, 0.1f);
				float origin = count > 0 ? local[first] - pitch * 0.5f : 0f;
				_runs[2 * t + k] = new Run(a, length, first, count, origin, pitch);
			}
		}
		_positions = positions.ToArray();
		_s = sList.ToArray();
		_local = local.ToArray();
		Array.Fill(_slotPoint, -1);
	}

	// Punto de la luz i (−1 apagada), su peso (w con la subida y la bajada) y su energía
	public int PointOf(int slot) => _slotPoint[slot];
	public float WeightOf(int slot) => _slotWeight[slot];
	public float EnergyOf(int slot) => _slotEnergy[slot];
	public Vector3 PositionOf(int point) => _positions[point];
	public float LocalSOf(int point) => _local[point];
	public float SOf(int point) => _s[point];

	// w = max(0, 1 − ((ls − d − 8) / 19,2)²)
	public static float Window(float ls, float d)
	{
		float x = (ls - d - WindowLead) / WindowWidth;
		return MathF.Max(0f, 1f - x * x);
	}

	// Subida del punto que entra (de 2,5 p a 2 p por delante) y bajada del que sale (de −p a −1,5 p): x = ls − d
	public static float Ramp(float x, float pitch) =>
		SmoothStep(2.5f * pitch, 2f * pitch, x) * SmoothStep(-1.5f * pitch, -pitch, x);

	// El túnel en cuyo tramo (de a − Before a b + After) está s, o −1; d = s − a
	public int TunnelAt(float s, out float d)
	{
		for (int t = 0; t < _starts.Length; t++)
		{
			float dt = Delta(s, _starts[t]);
			if (dt >= -_settings.Before && dt <= _lengths[t] + _settings.After)
			{
				d = dt;
				return t;
			}
		}
		d = 0f;
		return -1;
	}

	// Cuánto ha pasado el grupo al túnel (0 fuera del tramo, 1 dentro): la fila de la barrera se apaga con esto (las
	// reales bajan a w · (1 − g) y los shaders pintan el resto). Con 1, TrackLightPool usa las del túnel
	public float GroupWeight(float s)
	{
		int t = TunnelAt(s, out float d);
		if (t < 0)
			return 0f;
		float fade = MathF.Max(_settings.GroupFade, 1e-3f);
		float start = -_settings.Before;
		float end = _lengths[t] + _settings.After;
		return SmoothStep(start, start + fade, d) * (1f - SmoothStep(end - fade, end, d));
	}

	public bool UsesTunnel(float s) => GroupWeight(s) >= 1f;

	// El grupo con tu nave en s (fuera del tramo, todo apagado)
	public void Update(float s, float time)
	{
		for (int i = 0; i < Slots; i++)
		{
			_slotPoint[i] = -1;
			_slotWeight[i] = 0f;
			_slotEnergy[i] = 0f;
		}
		int t = TunnelAt(s, out float d);
		if (t < 0)
			return;
		for (int k = 0; k < 2; k++)
		{
			Run run = _runs[2 * t + k];
			if (run.Count == 0)
				continue;
			int j0 = (int)MathF.Floor((d - run.Origin) / run.Pitch) - 1;
			for (int m = 0; m < PerSide; m++)
			{
				int j = j0 + m;
				if (j < 0 || j >= run.Count)
					continue;
				int point = run.First + j;
				float ls = _local[point];
				if (ls < -0.5f || ls > run.Length + 0.5f)
					continue;
				float w = Window(ls, d) * Ramp(ls - d, run.Pitch);
				// Cada posición, siempre en la misma luz mientras sigue en el grupo: j mod 4 (las cuatro son seguidas)
				int slot = k * PerSide + j % PerSide;
				_slotPoint[slot] = point;
				_slotWeight[slot] = w;
				float beat = TunnelBeat.Beat(TunnelBeat.Phase(time, _s[point], MathF.Max(_settings.BeatSpeed, 1e-3f),
					_settings.BeatFrequency));
				_slotEnergy[slot] = _settings.Energy * w * (1f + _settings.BeatBoost * beat);
			}
		}
	}

	private float Delta(float s, float a)
	{
		float ds = s - a;
		if (_lap > 0f)
			ds -= MathF.Floor(ds / _lap + 0.5f) * _lap;
		return ds;
	}

	private float Wrap(float s) => _lap > 0f ? s - MathF.Floor(s / _lap) * _lap : s;

	private static float SmoothStep(float a, float b, float x)
	{
		float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
		return t * t * (3f - 2f * t);
	}
}
