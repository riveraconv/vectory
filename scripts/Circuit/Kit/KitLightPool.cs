using System;
using System.Collections.Generic;
using System.Numerics;

namespace Vectory.Circuit;

// Un punto de luz (L_*) de una pieza colocada, ya en el mundo
public readonly struct KitLightPoint
{
	public readonly Vector3 Position;
	public readonly float S;          // s del punto, dentro de la vuelta
	public readonly float Energy;
	public readonly float Range;
	public readonly string Color;     // nombre de Palette

	public KitLightPoint(Vector3 position, float s, float energy, float range, string color)
	{
		Position = position;
		S = s;
		Energy = energy;
		Range = range;
		Color = color;
	}
}

// Reparto del grupo fijo de luces entre los puntos L_* (spec docs/circuito-kit-base.md, 4.4), sin Godot: en cada
// reasignación se quieren los puntos más cercanos al jugador en s (por delante y por detrás, con la vuelta cerrada), tantos
// como luces; cada luz se funde al entrar y al salir. Una luz que se apaga sigue ocupada hasta llegar a 0, así ninguna
// salta. Sin basura: todo en búferes fijos.
public sealed class KitLightPool
{
	private readonly KitLightPoint[] _points;   // ordenados por s
	private readonly float _lap;
	private readonly int[] _slotPoint;          // punto de cada luz, −1 libre
	private readonly float[] _slotWeight;       // 0–1
	private readonly int[] _heldBy;             // luz de cada punto, −1 ninguna
	private readonly bool[] _wanted;
	private readonly int[] _wantedList;
	private int _wantedCount;

	public int Slots => _slotPoint.Length;
	public IReadOnlyList<KitLightPoint> Points => _points;

	public KitLightPool(IReadOnlyList<KitLightPoint> points, int slots, float lapLength)
	{
		_lap = lapLength;
		// Las s dentro de la vuelta (el último módulo puede acabar justo en L)
		_points = new KitLightPoint[points?.Count ?? 0];
		for (int i = 0; i < _points.Length; i++)
		{
			KitLightPoint q = points[i];
			_points[i] = new KitLightPoint(q.Position, Wrap(q.S), q.Energy, q.Range, q.Color);
		}
		Array.Sort(_points, (a, b) => a.S.CompareTo(b.S));
		slots = Math.Max(0, slots);
		_slotPoint = new int[slots];
		_slotWeight = new float[slots];
		Array.Fill(_slotPoint, -1);
		_heldBy = new int[_points.Length];
		Array.Fill(_heldBy, -1);
		_wanted = new bool[_points.Length];
		_wantedList = new int[Math.Min(slots, _points.Length)];
	}

	// Punto de la luz i (−1 si está libre) y su peso de fundido
	public int PointOf(int slot) => _slotPoint[slot];
	public float WeightOf(int slot) => _slotWeight[slot];

	// Los puntos que se quieren con el jugador en s; las luces libres toman los que no tienen luz
	public void Assign(float s)
	{
		for (int k = 0; k < _wantedCount; k++)
			_wanted[_wantedList[k]] = false;
		_wantedCount = 0;
		int n = _points.Length;
		if (n == 0 || _wantedList.Length == 0)
			return;

		s = Wrap(s);
		int hi = LowerBound(s) % n;   // el primero con S ≥ s (o el 0, dando la vuelta)
		int lo = (hi - 1 + n) % n;
		int taken = 0;
		while (_wantedCount < _wantedList.Length && taken < n)
		{
			float dHi = Distance(_points[hi].S, s);
			float dLo = Distance(_points[lo].S, s);
			int pick;
			if (dHi <= dLo)
			{
				pick = hi;
				hi = (hi + 1) % n;
			}
			else
			{
				pick = lo;
				lo = (lo - 1 + n) % n;
			}
			taken++;
			if (_wanted[pick])
				continue;   // con pocos puntos los dos lados se encuentran
			_wanted[pick] = true;
			_wantedList[_wantedCount++] = pick;
		}

		for (int k = 0; k < _wantedCount; k++)
		{
			int p = _wantedList[k];
			if (_heldBy[p] >= 0)
				continue;
			int free = FreeSlot();
			if (free < 0)
				break;
			_slotPoint[free] = p;
			_slotWeight[free] = 0f;
			_heldBy[p] = free;
		}
	}

	// Fundido: las luces de puntos que se quieren suben, las demás bajan y al llegar a 0 quedan libres
	public void Fade(float dt, float fadeTime)
	{
		float step = fadeTime > 0f ? dt / fadeTime : 1f;
		for (int i = 0; i < _slotPoint.Length; i++)
		{
			int p = _slotPoint[i];
			if (p < 0)
				continue;
			if (_wanted[p])
			{
				_slotWeight[i] = MathF.Min(1f, _slotWeight[i] + step);
				continue;
			}
			_slotWeight[i] -= step;
			if (_slotWeight[i] <= 0f)
			{
				_slotWeight[i] = 0f;
				_slotPoint[i] = -1;
				_heldBy[p] = -1;
			}
		}
	}

	private int FreeSlot()
	{
		for (int i = 0; i < _slotPoint.Length; i++)
		{
			if (_slotPoint[i] < 0)
				return i;
		}
		return -1;
	}

	private int LowerBound(float s)
	{
		int a = 0, b = _points.Length;
		while (a < b)
		{
			int m = (a + b) >> 1;
			if (_points[m].S < s)
				a = m + 1;
			else
				b = m;
		}
		return a;
	}

	private float Wrap(float s) => _lap > 0f ? s - MathF.Floor(s / _lap) * _lap : s;

	private float Distance(float a, float b)
	{
		float d = MathF.Abs(a - b);
		return _lap > 0f ? MathF.Min(d, _lap - d) : d;
	}
}
