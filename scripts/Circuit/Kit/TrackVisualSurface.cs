using System;
using System.Collections.Generic;

namespace Vectory.Circuit;

// Altura visual extra del suelo por los pianos (spec docs/circuito-suelo-pianos-barrera.md, 8.4): 0 fuera de ellos y el
// perfil de 5.1 dentro, con las tapas de 0,5 m antes y después de cada tramo que lo bajan a 0 en línea recta. Solo
// para lo que va pegado al suelo (marcas y brillo del derrape, aterrizaje, rebote de las chispas): la física y la
// altura de vuelo no la usan. También dice si un punto está en un tramo de piano (para KerbContact). Lógica pura.
public sealed class TrackVisualSurface
{
	// Perfil del piano (5.1), en (m desde el borde de la pista, altura): sube hacia fuera hasta 13 cm y cae en bisel
	private static readonly float[] ProfileX = { -2.8f, -2.68f, -0.38f, -0.1f };
	private static readonly float[] ProfileY = { 0f, 0.07f, 0.13f, 0f };

	public const float DefaultCapLength = 0.5f;
	public const float MaxHeight = 0.13f;

	private readonly float[] _start;
	private readonly float[] _end;
	private readonly bool[] _right;
	private readonly float _halfWidth;
	private readonly float _lapLength;
	private readonly float _cap;

	public static readonly TrackVisualSurface Empty = new(Array.Empty<KerbSpan>(), 20f, 0f);

	public TrackVisualSurface(IReadOnlyList<KerbSpan> kerbs, float halfWidth, float lapLength, float capLength = DefaultCapLength)
	{
		var spans = new List<KerbSpan>();
		if (kerbs != null)
		{
			for (int i = 0; i < kerbs.Count; i++)
			{
				KerbSpan k = kerbs[i];
				if (k.End <= k.Start)
					continue;
				// Both: uno por lado
				if (k.Side != KitSide.Left)
					spans.Add(new KerbSpan(k.Start, k.End, KitSide.Right));
				if (k.Side != KitSide.Right)
					spans.Add(new KerbSpan(k.Start, k.End, KitSide.Left));
			}
		}
		_start = new float[spans.Count];
		_end = new float[spans.Count];
		_right = new bool[spans.Count];
		for (int i = 0; i < spans.Count; i++)
		{
			_start[i] = spans[i].Start;
			_end[i] = spans[i].End;
			_right[i] = spans[i].Side == KitSide.Right;
		}
		_halfWidth = halfWidth;
		_lapLength = MathF.Max(0f, lapLength);
		_cap = MathF.Max(0f, capLength);
	}

	public int Count => _start.Length;
	public float HalfWidth => _halfWidth;

	// Altura del perfil a una distancia del eje (con signo o sin él), sin mirar los tramos
	public float Profile(float lateral)
	{
		float x = MathF.Abs(lateral) - _halfWidth;
		if (x <= ProfileX[0] || x >= ProfileX[ProfileX.Length - 1])
			return 0f;
		for (int i = 1; i < ProfileX.Length; i++)
		{
			if (x <= ProfileX[i])
			{
				float t = (x - ProfileX[i - 1]) / (ProfileX[i] - ProfileX[i - 1]);
				return ProfileY[i - 1] + (ProfileY[i] - ProfileY[i - 1]) * t;
			}
		}
		return 0f;
	}

	// Altura visual extra en (s, lateral): + a la derecha
	public float Extra(float s, float lateral)
	{
		if (_start.Length == 0)
			return 0f;
		float profile = Profile(lateral);
		if (profile <= 0f)
			return 0f;
		bool right = lateral >= 0f;
		float best = 0f;
		for (int i = 0; i < _start.Length; i++)
		{
			if (_right[i] != right)
				continue;
			float w = Weight(i, s);
			if (w > best)
				best = w;
			if (best >= 1f)
				break;
		}
		return profile * best;
	}

	// La mayor altura extra en un rectángulo: s ± halfS m y entre dos laterales (from ≤ to). Exacta: el perfil sube hasta su
	// cresta y baja, así que su mayor valor está en la cresta o en el lateral del rectángulo más cercano a ella
	public float MaxExtra(float s, float halfS, float from, float to)
	{
		float best = 0f;
		for (int i = 0; i < _start.Length; i++)
		{
			float sign = _right[i] ? 1f : -1f;
			float crest = sign * (_halfWidth + ProfileX[2]);
			float lateral = Math.Clamp(crest, from, to);
			if (lateral * sign < 0f)
				continue;
			float profile = Profile(lateral);
			if (profile <= best)
				continue;
			float length = _end[i] - _start[i];
			float middle = -Ahead(s, _start[i] + length * 0.5f);   // m de s al centro del tramo
			float outside = MathF.Abs(middle) - length * 0.5f - halfS;   // m que faltan para tocarlo
			float weight = outside <= 0f ? 1f : _cap <= 0f ? 0f : MathF.Max(0f, 1f - outside / _cap);
			best = MathF.Max(best, profile * weight);
		}
		return best;
	}

	// Si (s, lateral) está dentro de un tramo (sin las tapas) del lado de ese lateral, con su lado
	public bool InSpan(float s, float lateral, out KitSide side)
	{
		bool right = lateral >= 0f;
		side = right ? KitSide.Right : KitSide.Left;
		for (int i = 0; i < _start.Length; i++)
		{
			if (_right[i] != right)
				continue;
			float q = Ahead(s, _start[i]);
			if (q >= 0f && q <= _end[i] - _start[i])
				return true;
		}
		return false;
	}

	// Los quiebros de los pianos que caen a ± halfLength m de s y entre dos laterales, para que una malla que siga esta
	// superficie no los corte: en ahead, los bordes de sus tapas (m desde s); en laterals, los de su perfil
	public void AddBreaks(float s, float halfLength, float from, float to, List<float> ahead, List<float> laterals)
	{
		for (int i = 0; i < _start.Length; i++)
		{
			float sign = _right[i] ? 1f : -1f;
			float inner = _halfWidth + ProfileX[0];
			if (_right[i] ? to <= inner : from >= -inner)
				continue;
			float start = -Ahead(s, _start[i]);
			float end = start + _end[i] - _start[i];
			if (end + _cap <= -halfLength || start - _cap >= halfLength)
				continue;
			AddInside(start - _cap, -halfLength, halfLength, ahead);
			AddInside(start, -halfLength, halfLength, ahead);
			AddInside(end, -halfLength, halfLength, ahead);
			AddInside(end + _cap, -halfLength, halfLength, ahead);
			for (int k = 0; k < ProfileX.Length; k++)
				AddInside(sign * (_halfWidth + ProfileX[k]), from, to, laterals);
		}
	}

	private static void AddInside(float value, float from, float to, List<float> values)
	{
		if (value > from && value < to)
			values.Add(value);
	}

	// 1 dentro del tramo; en las tapas, de 0 a 1 (entrada) y de 1 a 0 (salida); 0 fuera
	private float Weight(int i, float s)
	{
		float length = _end[i] - _start[i];
		float q = Ahead(s, _start[i]);
		if (q >= 0f && q <= length)
			return 1f;
		if (_cap <= 0f)
			return 0f;
		if (q > length && q < length + _cap)
			return 1f - (q - length) / _cap;
		if (q < 0f && q > -_cap)
			return 1f + q / _cap;
		return 0f;
	}

	// s − start, envuelta a ± media vuelta
	private float Ahead(float s, float start)
	{
		float d = s - start;
		if (_lapLength > 0f)
			d -= MathF.Floor(d / _lapLength + 0.5f) * _lapLength;
		return d;
	}
}
