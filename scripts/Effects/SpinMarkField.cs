using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Effects;

// Un trozo de marca: de dónde a dónde, la normal del suelo y cuándo nació
public readonly record struct SpinMark(Vector3 From, Vector3 To, Vector3 Up, float Time);

// Las marcas que deja en el suelo una nave en trompo o muy cruzada tras un golpe (spec docs/naves-12-choques.md, 10.1): dos
// por nave, detrás del centro, en trozos sueltos. Todas las naves comparten un número fijo de trozos: el más viejo se
// reutiliza. Lógica pura: quien dibuja es SpinMarks.
public sealed class SpinMarkField
{
	public const float Life = 6f;              // s
	public const float Width = 0.15f;          // m
	private const float TipFraction = 0.72f;   // del semiancho de la nave
	private const float TipBack = 2f;          // m detrás del centro
	private const float Lift = 0.04f;          // m sobre la superficie
	private const float MaxGrip = 0.75f;       // cruzada: con menos agarre que esto…
	private const float MinSideSpeed = 9f;     // …y más m/s de lado
	private const float Spacing = 0.3f;        // m que avanza la punta entre trozos
	private const float MaxLength = 6f;        // m: más de un paso a otro es un salto de posición
	private const float EdgeMargin = 0.1f;     // m por dentro de la barrera
	private const float Cooling = 2.2f;        // por segundo: al medio segundo queda un tercio del rojo vivo
	private const float FadePower = 1.5f;
	private const float ColdShare = 0.45f;     // brillo de la marca fría; el resto es del calor

	private readonly SpinMark[] _marks;
	private readonly Dictionary<int, Vector3> _tips = new();   // la última punta de cada trazo abierto: nave × 2 + lado

	public SpinMarkField(int capacity)
	{
		_marks = new SpinMark[Math.Max(1, capacity)];
	}

	public int Capacity => _marks.Length;

	// Trozos desde que existe: el n va en el hueco n % Capacity
	public int Added { get; private set; }
	public SpinMark this[int slot] => _marks[slot];

	public static bool Leaves(bool spinning, float grip, float sideSpeed, bool airborne) =>
		!airborne && (spinning || (grip < MaxGrip && MathF.Abs(sideSpeed) > MinSideSpeed));

	// Un paso de física de una nave. leaves: si deja marcas; si no, se corta el trazo. forward: su morro, en planta
	public void Step(int ship, bool leaves, TrackFrame track, TrackVisualSurface visual, float barrierOffset, Vector3 position,
		Vector2 forward, float halfWidth, float time)
	{
		for (int side = 0; side < 2; side++)
		{
			int key = ship * 2 + side;
			if (!leaves)
			{
				_tips.Remove(key);
				continue;
			}
			float x = (side == 0 ? -1f : 1f) * halfWidth * TipFraction;
			GroundSpot spot = DriftContact.Ground(track, position, forward, x, TipBack, visual);
			if (track != null)
			{
				FramePoint f = track.At(spot.Distance);
				if (MathF.Abs(Vector3.Dot(spot.Point - f.Position, f.Right)) > barrierOffset - EdgeMargin)
				{
					_tips.Remove(key);
					continue;
				}
			}
			Vector3 tip = spot.Point + spot.Up * Lift;
			if (_tips.TryGetValue(key, out Vector3 last))
			{
				float length = Vector3.Distance(tip, last);
				if (length < Spacing)
					continue;
				if (length <= MaxLength)
				{
					_marks[Added % _marks.Length] = new SpinMark(last, tip, spot.Up, time);
					Added++;
				}
			}
			_tips[key] = tip;
		}
	}

	// Lo que se ve a cierta edad. Heat: de 1 (rojo vivo) a 0 (fría); Brightness: de 1 a 0 al acabar su vida
	public static (float Heat, float Brightness) Glow(float age)
	{
		if (age < 0f || age >= Life)
			return (0f, 0f);
		float heat = MathF.Exp(-age * Cooling);
		return (heat, MathF.Pow(1f - age / Life, FadePower) * ColdShare + heat * (1f - ColdShare));
	}
}
