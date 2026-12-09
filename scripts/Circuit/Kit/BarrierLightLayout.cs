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
	public readonly int Side;         // +1 derecha, −1 izquierda

	public KitLightPoint(Vector3 position, float s, float energy, float range, string color, int side = 1)
	{
		Position = position;
		S = s;
		Energy = energy;
		Range = range;
		Color = color;
		Side = side >= 0 ? 1 : -1;
	}
}

// La fila de luces de una pieza continua (los L_* con every = n): una cada Spacing m de s desde Offset, Count en la
// vuelta. Los shaders la usan para pintar el brillo de todas (vectory_barrier_lights)
public readonly struct KitLightRow
{
	public readonly float Spacing;
	public readonly float Offset;
	public readonly int Count;

	public KitLightRow(float spacing, float offset, int count)
	{
		Spacing = spacing;
		Offset = offset;
		Count = count;
	}

	public bool IsValid => Spacing > 0f && Count > 0;
}

// Luces reales de la barrera (spec docs/circuito-suelo-pianos-barrera.md, 4.5), sin Godot. Por lado, cuatro: la del
// tramo de la fila en el que está tu nave, la anterior y las dos siguientes. Energía E · w · (1 + 0,6 · exp(−((ls − s −
// 10) / 26)²)) · parpadeo, con w = max(0, 1 − dd²) y dd = |ls − s| / (2 · separación): así una luz entra y sale del grupo
// con w = 0 y no salta (con 2,6 de la spec entraba a 0,44). El resto de la fila lo pintan los shaders con 1 − w, para que
// lejos de la nave estén igual de encendidas. Con velocidad (blur, de KitLightPatterns.SpeedBlur) las reales bajan a
// w · (1 − blur) y los shaders pintan el resto, estirado. Sin basura: búferes fijos.
public sealed class BarrierLightLayout
{
	public const int PerSide = 4;
	public const float BoostAmount = 0.6f;

	private readonly KitLightPoint[] _points;     // primero los de la derecha, luego los de la izquierda, por s
	private readonly int[] _start = new int[2];   // primer punto de cada lado
	private readonly int[] _count = new int[2];
	private readonly float _lap;
	private readonly float _spacing;
	private readonly int[] _slotPoint = new int[2 * PerSide];
	private readonly float[] _slotEnergy = new float[2 * PerSide];
	private readonly int[] _want = new int[PerSide];
	private readonly bool[] _placed = new bool[PerSide];

	public int Slots => _slotPoint.Length;
	public IReadOnlyList<KitLightPoint> Points => _points;

	public BarrierLightLayout(IReadOnlyList<KitLightPoint> points, float lapLength, float spacing)
	{
		_lap = lapLength;
		_spacing = MathF.Max(0.1f, spacing);
		var right = new List<KitLightPoint>();
		var left = new List<KitLightPoint>();
		if (points != null)
		{
			foreach (KitLightPoint q in points)
			{
				var p = new KitLightPoint(q.Position, Wrap(q.S), q.Energy, q.Range, q.Color, q.Side);
				(p.Side > 0 ? right : left).Add(p);
			}
		}
		right.Sort((a, b) => a.S.CompareTo(b.S));
		left.Sort((a, b) => a.S.CompareTo(b.S));
		_points = new KitLightPoint[right.Count + left.Count];
		right.CopyTo(_points, 0);
		left.CopyTo(_points, right.Count);
		_start[0] = 0;
		_count[0] = right.Count;
		_start[1] = right.Count;
		_count[1] = left.Count;
		Array.Fill(_slotPoint, -1);
	}

	// Punto de la luz i (−1 si está libre) y su energía
	public int PointOf(int slot) => _slotPoint[slot];
	public float EnergyOf(int slot) => _slotEnergy[slot];

	// Número de la luz en su lado (el que lleva su desfase de parpadeo)
	public int IndexInSide(int point) => point < _start[1] ? point - _start[0] : point - _start[1];

	// Peso de la luz real de un punto en s con tu nave en ship (el que pierde el brillo pintado)
	public float Weight(float pointS, float ship)
	{
		float dd = MathF.Abs(KitLightPatterns.WrapDelta(pointS, ship, _lap)) / (2f * _spacing);
		return MathF.Max(0f, 1f - dd * dd);
	}

	public static float Boost(float pointS, float ship, float lapLength)
	{
		float ds = KitLightPatterns.WrapDelta(pointS, ship, lapLength);
		float x = (ds - KitLightPatterns.WaveLead) / KitLightPatterns.WaveWidth;
		return 1f + BoostAmount * MathF.Exp(-x * x);
	}

	public void Update(float ship, float time, KitBlinkSettings blink, float blur = 0f)
	{
		ship = Wrap(ship);
		float real = 1f - Math.Clamp(blur, 0f, 1f);
		for (int side = 0; side < 2; side++)
			UpdateSide(side, ship, time, blink, real);
	}

	private void UpdateSide(int side, float ship, float time, KitBlinkSettings blink, float real)
	{
		int baseSlot = side * PerSide;
		int n = _count[side];
		int first = _start[side];
		if (n == 0)
		{
			for (int k = 0; k < PerSide; k++)
			{
				_slotPoint[baseSlot + k] = -1;
				_slotEnergy[baseSlot + k] = 0f;
			}
			return;
		}

		// La del tramo: la última con S ≤ s (dando la vuelta)
		int idx = LowerBound(first, n, ship) - 1;
		if (idx < 0)
			idx = n - 1;
		int want = Math.Min(PerSide, n);
		for (int k = 0; k < want; k++)
		{
			_want[k] = first + (((idx - 1 + k) % n) + n) % n;
			_placed[k] = false;
		}

		// Las luces que ya tienen uno de los puntos se quedan; las demás quedan libres
		for (int k = 0; k < PerSide; k++)
		{
			int slot = baseSlot + k;
			int p = _slotPoint[slot];
			int found = -1;
			for (int w = 0; w < want && p >= 0; w++)
			{
				if (!_placed[w] && _want[w] == p)
				{
					found = w;
					break;
				}
			}
			if (found >= 0)
				_placed[found] = true;
			else
				_slotPoint[slot] = -1;
		}
		for (int w = 0; w < want; w++)
		{
			if (_placed[w])
				continue;
			for (int k = 0; k < PerSide; k++)
			{
				if (_slotPoint[baseSlot + k] >= 0)
					continue;
				_slotPoint[baseSlot + k] = _want[w];
				_placed[w] = true;
				break;
			}
		}

		for (int k = 0; k < PerSide; k++)
		{
			int slot = baseSlot + k;
			int p = _slotPoint[slot];
			if (p < 0)
			{
				_slotEnergy[slot] = 0f;
				continue;
			}
			KitLightPoint q = _points[p];
			float phase = KitLightPatterns.BlinkPhase(p - first, side == 1);
			_slotEnergy[slot] = q.Energy * Weight(q.S, ship) * real * Boost(q.S, ship, _lap)
				* KitLightPatterns.Blink(time, phase, blink);
		}
	}

	private int LowerBound(int first, int n, float s)
	{
		int a = 0, b = n;
		while (a < b)
		{
			int m = (a + b) >> 1;
			if (_points[first + m].S < s)
				a = m + 1;
			else
				b = m;
		}
		return a;
	}

	private float Wrap(float s) => _lap > 0f ? s - MathF.Floor(s / _lap) * _lap : s;
}
