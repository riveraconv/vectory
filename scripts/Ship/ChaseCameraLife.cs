using System;
using System.Numerics;
using Vectory.Circuit;

namespace Vectory.Ship;

// Ajustes de la vida de la cámara de persecución (spec docs/naves-8-movimiento.md, 4.1). Metros y grados.
public record struct ChaseLifeSettings
{
	public float Life;           // general: 1 = entera, 0 = la cámara de antes
	public float ThrottleBack;   // m que se retrasa con todo el gas
	public float BrakeIn;        // m que se acerca con todo el freno
	public float Open;           // m hacia fuera de la curva
	public float LookIn;         // m del punto de mira hacia dentro
	public float BoostPush;      // m más de empuje con el boost
	public float BoostFov;       // grados más de FOV con el boost
	public float FlightFollow;   // parte de la altura del vuelo que sigue

	public static readonly ChaseLifeSettings Default = new()
	{
		Life = 1f,
		ThrottleBack = 1.5f,
		BrakeIn = 1.7f,
		Open = 1.5f,
		LookIn = 2.3f,
		BoostPush = 1.1f,
		BoostFov = 3f,
		FlightFollow = 0.45f
	};
}

public struct ChaseLifeInput
{
	public float Acceleration;   // RideMotion.Acceleration, m/s²
	public float Steer;          // Dynamics.Steer: positivo a la izquierda
	public float Speed;          // m/s reales
	public float Drift;          // RideMotion.Drift, de 0 a 1
	public float BoostAmount;    // BoostCameraEffect.Eased
	public float FlightHeight;   // m que la nave está por encima de su altura normal sobre la pista
}

// Lo que se suma a la cámara de persecución de siempre: se retrasa con gas, se acerca al frenar, se abre en la curva mirando
// hacia dentro, empuja más con el boost y en el salto deja subir a la nave. En derrape se apaga todo menos el salto. Lógica pura.
public sealed class ChaseCameraLife
{
	public const float MinHeight = 0.45f;       // m sobre la pista
	public const float BarrierMargin = 1.2f;    // m que quedan entre la cámara y la barrera

	private const float DistanceTime = 0.28f, OpenTime = 0.38f, LookTime = 0.30f, FlightTime = 0.20f;   // s
	private const float TurnFrom = 36f, TurnFull = 216f;   // km/h

	public float Distance { get; private set; }     // m hacia atrás
	public float Side { get; private set; }         // m a la derecha
	public float Look { get; private set; }         // m a la derecha, del punto de mira
	public float FlightDrop { get; private set; }   // m hacia abajo, cámara y punto de mira
	public float Push { get; private set; }         // m hacia atrás
	public float Fov { get; private set; }          // grados

	public void Reset() => Distance = Side = Look = FlightDrop = Push = Fov = 0f;

	public void Update(in ChaseLifeInput input, in ChaseLifeSettings s, float dt)
	{
		if (dt <= 0f)
			return;
		float life = s.Life * (1f - input.Drift);
		float a = input.Acceleration;
		float distance = a > 0f ? a / RideMotion.FullThrottle * s.ThrottleBack : a / RideMotion.FullBrake * s.BrakeIn;
		float turn = input.Steer * RideMotion.SmoothStep(TurnFrom, TurnFull, input.Speed * 3.6f);
		Distance = Follow(Distance, distance * life, DistanceTime, dt);
		Side = Follow(Side, turn * s.Open * life, OpenTime, dt);
		Look = Follow(Look, -turn * s.LookIn * life, LookTime, dt);
		FlightDrop = Follow(FlightDrop, MathF.Max(0f, input.FlightHeight) * (1f - s.FlightFollow) * MathF.Min(1f, s.Life), FlightTime, dt);
		Push = s.BoostPush * input.BoostAmount * life;
		Fov = s.BoostFov * input.BoostAmount * life;
	}

	private static float Follow(float value, float target, float time, float dt) =>
		value + (target - value) * (1f - MathF.Exp(-dt / time));

	// Corrección (en el mundo) para que lo que se suma no meta la cámara en la barrera ni la baje demasiado. Solo quita apertura,
	// retraso o bajada: donde la cámara de siempre ya estaba, ahí se queda. camera: su posición con todo; right, up y back:
	// los ejes de la cámara
	public Vector3 Trim(TrackFrame track, float barrierOffset, Vector3 camera, Vector3 right, Vector3 up, Vector3 back)
	{
		float behind = MathF.Max(0f, Distance + Push);
		if (track == null || (Side == 0f && FlightDrop == 0f && behind == 0f))
			return Vector3.Zero;
		SurfacePoint surface = track.SurfaceUnder(camera.X, camera.Z, camera.Y);
		FramePoint frame = surface.Frame;

		// Lateral a lo largo de la superficie: con peralte, surface.Lateral es el del punto en vertical bajo la cámara
		float lateral = Vector3.Dot(camera - frame.Position, frame.Right);
		float outward = MathF.Sign(lateral);
		float over = MathF.Abs(lateral) - (barrierOffset - BarrierMargin);
		Vector3 trim = Vector3.Zero;
		if (over > 0f)
		{
			Vector3 side = right * MathF.Sign(Side);
			float cut = Cut(MathF.Abs(Side), Vector3.Dot(side, frame.Right) * outward, ref over);
			trim = -side * cut - back * Cut(behind, Vector3.Dot(back, frame.Right) * outward, ref over);
		}

		float height = surface.Height * frame.Normal.Y;
		if (height < MinHeight)
			trim += up * MathF.Min(FlightDrop, MinHeight - height);
		return trim;
	}

	// Cuánto quitar de un desplazamiento que se va hacia la barrera (toward: su parte hacia ella, de −1 a 1) para no pasarse
	// en over. Con toward casi a 0 no sirve de nada y se deja de quitar poco a poco, para que no salte
	private static float Cut(float available, float toward, ref float over)
	{
		if (available <= 0f || toward <= 0f || over <= 0f)
			return 0f;
		float cut = MathF.Min(available * RideMotion.SmoothStep(0.02f, 0.15f, toward), over / toward);
		over -= cut * toward;
		return cut;
	}
}
