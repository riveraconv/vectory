using System;
using Vectory.Circuit;
using Vectory.Ship;

namespace Vectory.Autopilot;

// Protección de los saltos del perfil de velocidad (decisión del usuario: que los rivales salten las crestas como el
// jugador, pero sin irse al muro). En el aire no se frena y se gira solo AirTurn (el 30 %): en cada punto de cresta donde
// la velocidad del perfil haría despegar (v² × curvatura del perfil de altura por debajo de −g, la regla de ShipVertical),
// se simula el vuelo (parábola con la gravedad, velocidad en planta fija) hasta tocar la superficie. Si en algún punto del
// vuelo el perfil ya pide menos velocidad (habría que frenar) o la trazada gira más de lo que se aguanta con el giro del
// aire, la velocidad en esa cresta baja lo justo para que el vuelo sea seguro (o hasta no despegar), y la frenada se
// recalcula hacia atrás. Sin crestas (pista llana) no toca nada. Lógica pura.
public static class CrestGuard
{
	private const int Iterations = 4;         // pasadas: bajar una cresta puede tocar el vuelo de otra anterior
	private const int Bisection = 14;
	private const float MaxFlight = 600f;     // m: un vuelo más largo se da por inseguro
	private const float MinRadiusCurvature = 1e-4f;
	private const float BrakeTolerance = 1f;  // m/s: la del piloto (AutopilotDriver), por encima del objetivo antes de frenar


	// target: el perfil ya recorrido (se cambia aquí); braking: la frenada con la que se calculó; curveMargin: el de la curva.
	// Devuelve cuántos puntos de cresta ha limitado (0 si no ha tocado nada)
	public static int Apply(RacingLine line, TrackFrame frame, float[] target, CurveTable table, in ShipPhysicsSettings physics,
		float curveMargin, float braking)
	{
		int capped = 0;
		int count = line.Count;
		float ds = line.PointSpacing;
		float gravity = MathF.Max(0f, physics.Vertical.Gravity);
		if (gravity <= 0f || count < 3)
			return 0;

		var height = new float[count];
		var slope = new float[count];
		var bend = new float[count];
		bool crests = false;
		for (int i = 0; i < count; i++)
		{
			FramePoint f = frame.At(ds * i);
			height[i] = f.Position.Y;
			slope[i] = f.Slope;
			bend[i] = f.Curvature;
			crests |= f.Curvature < 0f && f.Curvature * target[i] * target[i] < -gravity;
		}
		if (!crests)
			return 0;

		// Lo que se aguanta en cada punto con el giro del aire: la velocidad de la tabla para el radio × AirTurn
		float airTurn = Math.Clamp(physics.AirTurn, 0.05f, 1f);
		var airLimit = new float[count];
		for (int i = 0; i < count; i++)
		{
			float radius = 1f / MathF.Max(MathF.Abs(line.Curvature[i]), MinRadiusCurvature);
			float inAir = table.SpeedFor(radius * airTurn);
			airLimit[i] = inAir >= table.SpeedFor(1f / MinRadiusCurvature) ? float.MaxValue : inAir * curveMargin;
		}

		var cap = new float[count];
		for (int pass = 0; pass < Iterations; pass++)
		{
			bool changed = false;
			Array.Fill(cap, float.MaxValue);
			for (int i = 0; i < count; i++)
			{
				float v = target[i];
				if (bend[i] >= 0f || bend[i] * v * v >= -gravity)
					continue;
				if (Safe(i, v, line, height, slope, target, airLimit, gravity, ds))
					continue;
				// Sin despegar: justo por debajo de la velocidad de despegue en este punto
				float takeoff = MathF.Sqrt(gravity / -bend[i]) * 0.999f;
				float lo = takeoff, hi = v;
				for (int b = 0; b < Bisection; b++)
				{
					float mid = 0.5f * (lo + hi);
					if (Safe(i, mid, line, height, slope, target, airLimit, gravity, ds))
						lo = mid;
					else
						hi = mid;
				}
				cap[i] = lo;
			}

			for (int i = 0; i < count; i++)
			{
				if (cap[i] < target[i])
				{
					target[i] = cap[i];
					changed = true;
				}
			}
			if (!changed)
				break;
			capped = 0;
			for (int i = 0; i < count; i++)
				if (cap[i] < float.MaxValue)
					capped++;

			// Frenada hacia atrás desde cada punto limitado (dos vueltas bastan para cerrar el círculo)
			for (int k = 2 * count - 1; k >= 0; k--)
			{
				int i = line.Wrap(k);
				int previous = line.Wrap(i - 1);
				float reach = MathF.Sqrt(target[i] * target[i] + 2f * braking * ds);
				if (reach < target[previous])
					target[previous] = reach;
			}
		}
		return capped;
	}

	// Si un vuelo desde el punto i a v m/s (en planta) acaba sin que el perfil pida frenar ni girar más de lo que da el aire
	public static bool Safe(int i, float v, RacingLine line, float[] height, float[] slope, float[] target, float[] airLimit,
		float gravity, float ds)
	{
		int count = line.Count;
		float dt = ds / v;
		float y = height[i], vy = v * slope[i];
		int steps = (int)(MaxFlight / ds);
		for (int k = 1; k <= steps; k++)
		{
			y += vy * dt - 0.5f * gravity * dt * dt;
			vy -= gravity * dt;
			int j = line.Wrap(i + k);
			if (y <= height[j])
				return true;   // aterriza aquí: desde aquí ya puede frenar
			if (target[j] + BrakeTolerance < v || airLimit[j] < v)
				return false;
		}
		return false;
	}
}
