using System;
using System.Numerics;

namespace Vectory.Ship;

// Altura mínima del casco sobre la pista (spec docs/naves-8-movimiento.md, 3.9): si al inclinarse una punta bajara de
// MinHeight, la nave sube. Lógica pura.
public sealed class HullClearance
{
	public const float MinHeight = 0.45f;       // m sobre la pista
	private const float RiseTime = 0.035f;      // s: al subir y al volver
	private const float ReturnTime = 0.16f;
	private const float MaxLag = 0.08f;         // m que puede ir por detrás al subir: con un golpe fuerte, el suavizado no llega

	private const float RolledCos = 0.5f;       // coseno de la inclinación por debajo del que cuentan los puntos de costado y boca abajo

	private Vector3[] _points, _rolled;

	// rolled: los que faltan en points con el casco de costado o boca abajo (vuelta de campana); null: ninguno
	public HullClearance(Vector3[] points, Vector3[] rolled = null) => SetPoints(points, rolled);

	// Lo que sube la nave, en m
	public float Lift { get; private set; }

	public void SetPoints(Vector3[] points, Vector3[] rolled = null)
	{
		_points = points;
		_rolled = rolled;
	}

	public void Reset() => Lift = 0f;

	// Los puntos de una nave sin lista: las esquinas de su caja a la altura de la panza
	public static Vector3[] Box(float halfWidth, float front, float back, float bellyY) => new Vector3[]
	{
		new(-halfWidth, bellyY, -front), new(halfWidth, bellyY, -front),
		new(-halfWidth, bellyY, back), new(halfWidth, bellyY, back)
	};

	// La y de la punta más baja en los ejes de la pista, con el casco inclinado y cabeceado (orden YXZ: la guiñada no cuenta)
	public static float LowestPoint(Vector3[] points, float roll, float pitch)
	{
		float cr = MathF.Cos(roll), sr = MathF.Sin(roll);
		float cp = MathF.Cos(pitch), sp = MathF.Sin(pitch);
		float lowest = float.MaxValue;
		for (int i = 0; i < points.Length; i++)
		{
			float y = (points[i].X * sr + points[i].Y * cr) * cp - points[i].Z * sp;
			if (y < lowest)
				lowest = y;
		}
		return lowest;
	}

	// La de este casco, en cualquier postura
	public float Lowest(float roll, float pitch)
	{
		float lowest = LowestPoint(_points, roll, pitch);
		return _rolled != null && MathF.Cos(roll) < RolledCos ? MathF.Min(lowest, LowestPoint(_rolled, roll, pitch)) : lowest;
	}

	// height: la del origen del casco sobre la pista, sin Lift
	public void Update(float height, float roll, float pitch, float dt)
	{
		float need = MathF.Max(0f, MinHeight - (height + Lowest(roll, pitch)));
		Lift += (need - Lift) * (1f - MathF.Exp(-dt / (need > Lift ? RiseTime : ReturnTime)));
		Lift = MathF.Max(Lift, need - MaxLag);
	}
}
