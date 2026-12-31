using Godot;
using Vectory.Circuit;

namespace Vectory.Ship;

// Parámetros de la cámara de tercera persona: el encuadre sale del perfil visual de la nave
// y el resto, comunes, del Inspector del nodo Player
public struct ChaseCameraSettings
{
	public float FollowRate;     // más alto = cámara más pegada, menos efecto dron
	public float Height;
	public float Distance;
	public float ExtraDistance;  // distancia extra a máxima velocidad
	public Vector3 LookTarget;   // punto al que mira, en el espacio de la cámara
	public float BaseFov;
	public float MaxFov;
	public float UpSmoothTime;   // s: suavizado del "arriba" de la cámara
}

// Cámara de tercera persona: va detrás de la nave sin retraso en posición, pero su orientación
// se retrasa un poco al girar (efecto dron) y se aleja y abre el FOV con la velocidad.
// Se mueve sola (TopLevel), no hereda la inclinación de la nave. Su "arriba" sigue, suavizado, al que
// le pasa la nave (spec docs/pista-3d.md, 5.1: el de la superficie en el suelo, el del mundo en el aire),
// así el horizonte se ladea en los peraltes y la cámara sigue la pendiente.
public partial class ChaseCamera : Camera3D
{
	private float _camYaw;
	private Vector3 _up = Vector3.Up;
	private Vector2 _shakeOffset;
	private float _shakeRoll;
	private float _fov;        // FOV por velocidad, suavizado (sin el extra del boost)
	private Vector2 _vibration;
	private float _push;
	private float _fovExtra;
	private ChaseCameraLife _life = new();
	private CrashCamera _crash = new();
	private TrackFrame _track;
	private float _barrierOffset;
	private Vector3 _basePosition, _baseLook;   // donde la pone la nave, sin topes, golpes ni sacudidas
	private readonly DestroyedCamera _destroyed = new();

	// Efectos de cámara (spec docs/camara.md): vibración (m, en el plano de la vista), empuje hacia
	// atrás (m) y FOV extra (grados) del boost. Se aplican la próxima vez que se coloque.
	public void SetEffects(Vector2 vibration, float push, float fovExtra)
	{
		_vibration = vibration;
		_push = push;
		_fovExtra = fovExtra;
	}

	// Vida en marcha (spec docs/naves-8-movimiento.md, 4.1): la actualiza el Player. La pista, para no salirse por la barrera
	public void SetLife(ChaseCameraLife life) => _life = life;

	// Trompos y golpes (spec docs/naves-12-choques.md, 9.1 y 9.2): también la actualiza el Player
	public void SetCrash(CrashCamera crash) => _crash = crash;

	public void SetTrack(TrackFrame track, float barrierOffset)
	{
		_track = track;
		_barrierOffset = barrierOffset;
	}

	// Sacudida (desplazamiento en el plano de la vista, en m, y giro sobre la vista, en rad).
	// Solo mueve la cámara; se aplica la próxima vez que se coloque.
	public void SetShake(Vector2 offset, float roll)
	{
		_shakeOffset = offset;
		_shakeRoll = roll;
	}

	public override void _Ready()
	{
		TopLevel = true;
	}

	// Coloca la cámara de golpe, sin suavizado
	public void Snap(Vector3 targetPosition, float yaw, float speedFactor, in ChaseCameraSettings s, Vector3 up)
	{
		_camYaw = yaw;
		_up = up.Normalized();
		Place(targetPosition, speedFactor, s, 0f);
		_fov = Mathf.Lerp(s.BaseFov, s.MaxFov, speedFactor);
		Fov = _fov + _fovExtra + _life.Fov;
	}

	// La nave está destruida (spec docs/naves-13-destruccion.md, 6): desde donde está pasa a tres cuartos y ya no vuelve. forward:
	// hacia dónde iba; cut: se viene de la cabina
	public void StartDestroyed(in DestroyedCameraInput input, Vector3 forward, bool cut)
	{
		_crash.HoldLimits(cut);
		_destroyed.Start(input, ToNumerics(_basePosition), ToNumerics(_baseLook), ToNumerics(_up), Fov, ToNumerics(forward));
	}

	// Un paso de esa cámara, con los mismos topes, golpes y sacudidas
	public void UpdateDestroyed(in DestroyedCameraInput input, float dt)
	{
		_destroyed.Update(input, dt);
		System.Numerics.Vector3 moved = _crash.Limit(_track, _barrierOffset, _destroyed.Position, dt);
		GlobalPosition = ToGodot(_destroyed.Position + moved);
		LookAt(ToGodot(_destroyed.Look), ToGodot(_destroyed.Up));
		RotateObjectLocal(Vector3.Right, -_destroyed.Dip);
		Shake();
		Fov = _destroyed.Fov;
	}

	// Distancia de la nave a la cámara a velocidad máxima
	public static float FullDistance(in ChaseCameraSettings s) => new Vector2(s.Height, s.Distance + s.ExtraDistance).Length();

	// Sigue al objetivo con suavizado. speedFactor va de 0 a 1.
	public void UpdateFollow(float dt, Vector3 targetPosition, float yaw, float speedFactor, in ChaseCameraSettings s, Vector3 up)
	{
		float t = 1f - Mathf.Exp(-s.FollowRate * dt);
		_camYaw = _crash.Active ? _crash.Follow(_camYaw, yaw, s.FollowRate, dt) : Mathf.LerpAngle(_camYaw, yaw, t);

		float u = s.UpSmoothTime > 0f ? 1f - Mathf.Exp(-dt / s.UpSmoothTime) : 1f;
		_up = _up.Lerp(up.Normalized(), u).Normalized();

		Place(targetPosition, speedFactor, s, dt);

		float targetFov = Mathf.Lerp(s.BaseFov, s.MaxFov, speedFactor);
		_fov = Mathf.Lerp(_fov, targetFov, t);
		Fov = _fov + _fovExtra + _life.Fov;
	}

	private static System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);
	private static Vector3 ToGodot(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

	private void Place(Vector3 targetPosition, float speedFactor, in ChaseCameraSettings s, float dt)
	{
		// Rumbo de la cámara, inclinado para que su "arriba" sea _up (en llano, sin inclinación)
		var camBasis = new Basis(Vector3.Up, _camYaw);
		if (!_up.IsEqualApprox(Vector3.Up))
			camBasis = new Basis(new Quaternion(Vector3.Up, _up)) * camBasis;
		var offset = new Vector3(_life.Side, s.Height - _life.FlightDrop,
			s.Distance + speedFactor * s.ExtraDistance + _push + _life.Push + _life.Distance);
		(offset.Y, offset.Z) = _crash.Place(offset.Y, offset.Z);
		var look = new Vector3(s.LookTarget.X + _life.Look, s.LookTarget.Y - _life.FlightDrop, s.LookTarget.Z);

		Vector3 position = targetPosition + camBasis * offset;
		System.Numerics.Vector3 trim = _life.Trim(_track, _barrierOffset, ToNumerics(position), ToNumerics(camBasis.X), ToNumerics(camBasis.Y),
			ToNumerics(camBasis.Z));
		position += new Vector3(trim.X, trim.Y, trim.Z);
		_basePosition = position;
		_baseLook = targetPosition + camBasis * look;
		System.Numerics.Vector3 moved = _crash.Limit(_track, _barrierOffset, ToNumerics(position), dt);
		GlobalPosition = position + new Vector3(moved.X, moved.Y, moved.Z);
		LookAt(_baseLook, camBasis * Vector3.Up);
		Shake();
	}

	private void Shake()
	{
		Vector2 planeOffset = _shakeOffset + _vibration;
		float roll = _shakeRoll + _crash.ShiftRoll;
		if (planeOffset != Vector2.Zero || roll != 0f)
		{
			GlobalPosition += GlobalBasis * new Vector3(planeOffset.X, planeOffset.Y, 0f);
			RotateObjectLocal(Vector3.Back, roll);
		}
	}
}
