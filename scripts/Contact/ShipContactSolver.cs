using System;
using System.Collections.Generic;
using System.Numerics;
using Vectory.Circuit;
using Vectory.Ship;

namespace Vectory.Contact;

// Una nave que choca con las demás: el jugador y cada rival. Quien la implementa mueve su posición y vuelve a pasar la
// barrera (ShipPhysics.AfterContactMove) en MoveBy.
public interface IContactShip
{
	int Id { get; }                     // orden fijo de las parejas: 0 el jugador, 1–7 los rivales
	ShipShape Shape { get; }            // su rectángulo: para la IA y para chocar si no hay casco
	HullShape ContactHull => null;             // el casco con el que choca; null = el rectángulo
	ShipPhysics Physics { get; }
	Vector3 Position { get; }
	Vector3 PreviousPosition { get; }   // al empezar el paso de física
	PassableState Passable { get; }
	bool CanCollide { get; }            // conduce (en la previa nadie choca)
	Slipstream Slipstream { get; }      // su rebufo (spec docs/rivales-4-personalidades.md, 4.1): lo calcula quien lleva la carrera
	void MoveBy(Vector2 delta);
}

// Un contacto entre dos naves en un paso (A tiene el id menor). Graze: en un roce, de lado o por detrás; GrazeLossA / B: m/s que le ha quitado el roce a cada una.
// Para los efectos (spec docs/efectos-1-choques.md, 3): Point, el centro del solape en planta (x, z) al detectarlo; Normal,
// de A hacia B; Facing, de lado o por detrás con la misma regla del roce, también en los golpes. WreckA / B: el golpe ha empezado
// un siniestro en esa nave. Height: la altura de mundo del contacto (la media de las dos naves), para saber en qué pista es.
public readonly record struct ShipContactEvent(int A, int B, ImpactLevel Level, bool IsNewImpact, ContactRole RoleA, ContactRole RoleB,
	float ClosingSpeed, GrazeKind Graze = GrazeKind.None, float GrazeLossA = 0f, float GrazeLossB = 0f,
	Vector2 Point = default, Vector2 Normal = default, GrazeKind Facing = GrazeKind.None, bool WreckA = false, bool WreckB = false,
	float Height = 0f)
{
	// Sin el siniestro de la nave id
	public ShipContactEvent Without(int id) => this with { WreckA = WreckA && A != id, WreckB = WreckB && B != id };
}

// Paso de contactos entre naves (spec docs/rivales-3-contacto.md, 3.2): después de mover todas (barrera incluida), recorre
// las parejas por orden de id, descarta las lejanas, detecta, separa, aplica el golpe y vuelve a pasar la barrera de las
// que ha movido. Lleva la espera de cada pareja y si estaba en contacto (el roce es continuo). Las atravesables no chocan.
// Con el casco de las dos (spec docs/naves-9-colision.md, 6): chocan sus piezas, se separan hasta que ninguna se solape, el
// contacto aguanta ContactTolerance sin tocarse y, si una queda trabada en la otra, resbalan hacia fuera (ContactUnhook). Si
// alguna no lo tiene (o con HULL apagado en F9), los dos rectángulos, como siempre.
// El daño, la sacudida y la consola los pone quien lo usa, con Events.
// Lógica pura: no depende de Godot.
public sealed class ShipContactSolver
{
	private struct PairState
	{
		public double CooldownUntil;   // tiempo del solver hasta el que no cuenta otro golpe medio o fuerte
		public bool InContact;
		public double TouchedAt;       // con el casco: la última vez que se tocaron de verdad
		public Vector2 Normal;         // y con qué normal
		public float Hooked;           // s que llevan trabadas
	}

	private const int MaxSeparations = 6;          // vueltas para separar dos cascos
	private const int FreeSeparations = 3;         // las primeras, cada una por su eje; las demás, todas por el mismo
	private const float SeparationMargin = 0.0005f;   // m de más al separarlos

	private const float MaxLapGap = 100f;             // m sobre la vuelta: con más, van por tramos distintos del circuito

	private readonly Dictionary<long, PairState> _pairs = new();
	private readonly List<ShipContactEvent> _events = new();
	private readonly HashSet<int> _touching = new();
	private IContactShip[] _order = Array.Empty<IContactShip>();
	private static readonly Comparison<IContactShip> ById = (x, y) => x.Id.CompareTo(y.Id);
	private double _time;

	public ShipContactSettings Settings { get; set; } = ShipContactSettings.Default;

	// Largo de la vuelta (m). Donde la pista pasa por encima de sí misma, una nave en cada tramo tienen la misma altura sobre
	// su pista y no deben chocar (spec docs/circuito-amber-1-trazado.md, 2.2). Con 0 no se mira.
	public float LapLength { get; set; }

	// Con false (panel de pruebas) las naves se vuelven a atravesar
	public bool Enabled { get; set; } = true;

	// Contactos del último paso
	public IReadOnlyList<ShipContactEvent> Events => _events;

	// La nave id ha quedado destruida en este paso: su golpe ya no empieza un siniestro (se ve y se oye como uno fuerte)
	public void ClearWreck(int id)
	{
		for (int i = 0; i < _events.Count; i++)
			_events[i] = _events[i].Without(id);
	}

	// Si la nave tocó a otra en el último paso, o sigue en la tolerancia del contacto (para el atasco)
	public bool Touched(int id) => _touching.Contains(id);

	public void Solve(IReadOnlyList<IContactShip> ships, float dt)
	{
		_events.Clear();
		_touching.Clear();

		_time += dt;

		if (_order.Length != ships.Count)
			_order = new IContactShip[ships.Count];
		for (int i = 0; i < ships.Count; i++)
			_order[i] = ships[i];
		Array.Sort(_order, ById);

		if (Enabled)
		{
			for (int i = 0; i < _order.Length; i++)
			{
				for (int j = i + 1; j < _order.Length; j++)
					SolvePair(_order[i], _order[j], dt);
			}
		}
	}

	private void SolvePair(IContactShip a, IContactShip b, float dt)
	{
		long key = ((long)a.Id << 32) | (uint)b.Id;
		_pairs.TryGetValue(key, out PairState state);

		HullShape hullA = a.ContactHull;
		HullShape hullB = b.ContactHull;
		if (hullA != null && hullB != null)
		{
			SolveHulls(a, hullA, b, hullB, ref state, dt);
			_pairs[key] = state;
			return;
		}

		ContactHit hit = default;
		bool hasHit = a.CanCollide && b.CanCollide && Detect(a, b, out hit);
		if (!hasHit)
		{
			state.InContact = false;
			_pairs[key] = state;
			return;
		}

		if (a.Passable.Finished || b.Passable.Finished)
		{
			state.InContact = false;
			_pairs[key] = state;
			return;
		}

		// Dónde se tocan, antes de separarlas: para los efectos y para el giro del golpe
		Vector2 point = ContactPoint.Between(Plan(a), a.Physics.Dynamics.Yaw, a.Shape, Plan(b), b.Physics.Dynamics.Yaw, b.Shape);
		Respond(a, b, hit, point, ref state, dt);
		_pairs[key] = state;
	}

	// Dos naves con su casco
	private void SolveHulls(IContactShip a, HullShape hullA, IContactShip b, HullShape hullB, ref PairState state, float dt)
	{
		ShipContactSettings s = Settings;
		// Una por encima de la otra (un salto) tampoco: ni la tolerancia ni el desenganche siguen
		if (!a.CanCollide || !b.CanCollide || a.Passable.Finished || b.Passable.Finished || Far(a, b)
			|| MathF.Abs(Height(a) - Height(b)) >= s.MaxHeightDifference)
		{
			state.InContact = false;
			state.Hooked = 0f;
			return;
		}

		bool touching = HullContact.Detect(Body(a, hullA), Body(b, hullB), s.MaxHeightDifference, out HullHit hit);
		if (touching)
		{
			Vector2 point = HullContact.Point(Plan(a), a.Physics.Dynamics.Yaw, hullA, Plan(b), b.Physics.Dynamics.Yaw, hullB, hit);
			Respond(a, b, hit.Hit with { Depth = hit.Hit.Depth + SeparationMargin }, point, ref state, dt);
			state.TouchedAt = _time;
			state.Normal = hit.Hit.Normal;
		}
		else if (state.InContact && _time - state.TouchedAt > s.ContactTolerance + 1e-6)
		{
			state.InContact = false;
		}
		else if (state.InContact)
		{
			// En la tolerancia siguen en contacto, también para el atasco
			_touching.Add(a.Id);
			_touching.Add(b.Id);
		}

		if (!state.InContact && state.Hooked <= 0f)
			return;
		ShipDynamics da = a.Physics.Dynamics;
		ShipDynamics db = b.Physics.Dynamics;
		Vector2 slide = ContactUnhook.Step(ref state.Hooked, state.InContact, state.Normal, Plan(a), Plan(b), da.Forward, db.Forward,
			da.Velocity, db.Velocity, s.Unhook, dt);
		if (slide != Vector2.Zero)
			Separate(a, b, slide * 2f);
		if (!touching && slide == Vector2.Zero)
			return;

		// Con varias piezas, separar por una puede dejar otra solapada; y la barrera puede devolver a una contra la otra
		Vector2 axis = state.Normal;
		for (int i = 0; i < MaxSeparations; i++)
		{
			if (!HullContact.Overlap(Plan(a), da.Yaw, hullA, Plan(b), db.Yaw, hullB, out HullHit left))
				break;
			// Encajadas, una pieza empuja hacia un lado y otra hacia el contrario, y no acabaría nunca: por un solo eje sí
			if (i < FreeSeparations)
				axis = left.Hit.Normal;
			float depth = i < FreeSeparations ? left.Hit.Depth : HullContact.Clearance(Plan(a), da.Yaw, hullA, Plan(b), db.Yaw, hullB, axis);
			Separate(a, b, axis * (depth + SeparationMargin));
		}
	}

	// Separa dos naves apart metros (de a hacia b), a medias; entera la otra si una no puede moverse por la barrera
	private static void Separate(IContactShip a, IContactShip b, Vector2 apart)
	{
		bool aBlocked = Blocked(a, -apart);
		bool bBlocked = Blocked(b, apart);
		float shareA = aBlocked == bBlocked ? 0.5f : aBlocked ? 0f : 1f;
		if (shareA > 0f)
			a.MoveBy(-apart * shareA);
		if (shareA < 1f)
			b.MoveBy(apart * (1f - shareA));
	}

	// El golpe: separación, empujón, pérdidas y el evento
	private void Respond(IContactShip a, IContactShip b, in ContactHit hit, Vector2 point, ref PairState state, float dt)
	{
		ShipContactSettings s = Settings;
		ShipDynamics da = a.Physics.Dynamics;
		ShipDynamics db = b.Physics.Dynamics;
		GrazeKind facing = ContactResponse.Kind(hit.Normal, da.Forward, db.Forward, s.SideGrazeAngle);
		ContactResult r = ContactResponse.Resolve(da.Velocity, db.Velocity, hit,
			Blocked(a, -hit.Normal), Blocked(b, hit.Normal), state.InContact, _time < state.CooldownUntil - 1e-6, s, dt,
			da.Forward, db.Forward);
		float lossA = r.Graze == GrazeKind.None ? 0f : GrazeLoss(da.RealSpeed, r.A);
		float lossB = r.Graze == GrazeKind.None ? 0f : GrazeLoss(db.RealSpeed, r.B);

		state.InContact = true;
		if (r.IsNewImpact)
			state.CooldownUntil = _time + s.PairCooldown;

		// El giro de cada una, con las posiciones y las velocidades de antes del golpe
		bool wreckA = false, wreckB = false;
		if (r.IsNewImpact)
		{
			CrashImpulse hitA = ContactResponse.Impulse(da, Plan(a), db.Velocity, point, hit.Normal, r.A.VelocityChange, r.ClosingSpeed,
				r.Level, a.Physics.Crash);
			CrashImpulse hitB = ContactResponse.Impulse(db, Plan(b), da.Velocity, point, hit.Normal, r.B.VelocityChange, r.ClosingSpeed,
				r.Level, b.Physics.Crash);
			wreckA = a.Physics.Hit(hitA);
			wreckB = b.Physics.Hit(hitB);
		}

		Apply(a, r.A, s);
		Apply(b, r.B, s);
		_touching.Add(a.Id);
		_touching.Add(b.Id);
		_events.Add(new ShipContactEvent(a.Id, b.Id, r.Level, r.IsNewImpact, r.A.Role, r.B.Role, r.ClosingSpeed, r.Graze, lossA, lossB,
			point, hit.Normal, facing, wreckA, wreckB, (a.Position.Y + b.Position.Y) * 0.5f));
	}

	private static Vector2 Plan(IContactShip ship) => new(ship.Position.X, ship.Position.Z);

	// Lo que el roce le quita a una nave (m/s): la fracción de entrada y la fricción, sin el empujón
	private static float GrazeLoss(float speed, in ContactShipEffect e) => speed * (1f - e.SpeedScale) + e.SpeedLoss;

	private bool Detect(IContactShip a, IContactShip b, out ContactHit hit)
	{
		hit = default;
		if (Far(a, b))
			return false;
		return ShipContactDetector.Detect(Body(a), Body(b), Settings.MaxHeightDifference, out hit);
	}

	private bool Far(IContactShip a, IContactShip b)
	{
		float cull = Settings.CullDistance;
		return Vector2.DistanceSquared(Plan(a), Plan(b)) > cull * cull || OnOtherStretch(a, b);
	}

	// Por tramos distintos del circuito: más de MaxLapGap m entre las dos sobre la vuelta, por el camino corto
	private bool OnOtherStretch(IContactShip a, IContactShip b)
	{
		if (LapLength <= 0f || !a.Physics.HasSurface || !b.Physics.HasSurface)
			return false;
		float gap = MathF.Abs(a.Physics.Surface.Distance - b.Physics.Surface.Distance);
		return MathF.Min(gap, LapLength - gap) > MaxLapGap;
	}

	private static ContactBody Body(IContactShip ship) =>
		new(Plan(ship), PreviousPlan(ship), ship.Physics.Dynamics.Yaw, Height(ship), ship.Shape);

	private static HullBody Body(IContactShip ship, HullShape hull) =>
		new(Plan(ship), PreviousPlan(ship), ship.Physics.Dynamics.Yaw, Height(ship), hull);

	private static Vector2 PreviousPlan(IContactShip ship) => new(ship.PreviousPosition.X, ship.PreviousPosition.Z);

	// Altura sobre la superficie
	private static float Height(IContactShip ship) =>
		ship.Physics.HasSurface ? ship.Position.Y - ship.Physics.Surface.SurfaceY : ship.Position.Y;

	// La nave toca la barrera hacia donde la separación la movería
	private static bool Blocked(IContactShip ship, Vector2 move)
	{
		ShipPhysics physics = ship.Physics;
		BarrierTouch touch = physics.LastBarrierTouch;
		if (!touch.Contact || !physics.HasSurface)
			return false;
		Vector3 right = physics.Surface.Frame.PlanRight;
		float sign = touch.Side == BarrierSide.Right ? 1f : -1f;
		return Vector2.Dot(move, new Vector2(right.X, right.Z) * sign) > 0f;
	}

	private static void Apply(IContactShip ship, in ContactShipEffect e, in ShipContactSettings s)
	{
		ship.Physics.ApplyShipContact(e.VelocityChange, e.SpeedScale, e.SpeedLoss, e.EndDrift, e.StartRecovery,
			s.RecoveryDuration, s.RecoveryControl);
		if (e.Move != Vector2.Zero)
			ship.MoveBy(e.Move);
	}
}
