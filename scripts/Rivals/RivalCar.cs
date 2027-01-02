using System.Collections.Generic;
using System.Numerics;
using Vectory.Autopilot;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Ship;

namespace Vectory.Rivals;

// Lo que comparten todos los rivales de una carrera: el circuito y las reglas, con los mismos valores que el jugador
public sealed class RivalRaceContext
{
	public TrackFrame Frame { get; init; }
	public float TrackWidth { get; init; }
	public float BarrierOffset { get; init; }
	public float LapLength { get; init; }
	public IReadOnlyList<int> CheckpointIndices { get; init; }
	public IReadOnlyList<int> CrestBandIndices { get; init; } = System.Array.Empty<int>();   // labios de las franjas de cresta
	public int Laps { get; init; } = 3;
	public GridSettings Grid { get; init; } = GridSettings.Default;
	public float Hover { get; init; } = 2f;
	public ShipPhysicsSettings Physics { get; init; } = ShipPhysicsSettings.Default;
	public DamageSettings Damage { get; init; } = DamageSettings.Default;
	public BarrierFlashSettings Flash { get; init; } = BarrierFlashSettings.Default;
	public float StepTime { get; init; } = 1f / 60f;
	public Difficulty Difficulty { get; init; } = DifficultyRules.Default;   // leída al montar la carrera
	public DestructionSettings Destruction { get; init; } = DestructionSettings.Default;   // los de tu nave
}

// La carrera de un rival, sin nodos (spec docs/rivales-1-parrilla.md, 4): su nave en su marca, su conductor, la física
// de siempre (ShipPhysics), su propio RaceTracker y las mismas reglas que el jugador para barreras, destello,
// atasco y daño. Arranca con el GO de la carrera; al completar la última vuelta cancela el impulso del boost y
// sigue en su vuelta de enfriamiento. Si la nave queda destruida (spec docs/naves-13-destruccion.md, 17) su carrera acaba ahí:
// deja de conducir, la mueve la caída y la atraviesan todas. Lógica pura: el nodo RivalShip solo la pinta.
public sealed class RivalCar : IContactShip
{
	private readonly RivalRaceContext _context;
	private readonly ShipTuning _tuning;
	private readonly float _halfWidth;
	private readonly LineCrossingDetector _detector;
	private readonly ShipPhysics _physics = new();
	private Vector3 _position;
	private Vector3 _previousPosition;
	private bool _canDrive;
	private DestructionRule _destruction;   // null: esta nave no se destruye

	// Sus errores salen de otra semilla que sus decisiones al defender, así no cambian cuando defiende
	private const int ErrorSeedMask = 0x2545F491;

	public RivalEntry Entry { get; }
	public ShipDefinition Ship { get; }
	public RivalDriver Driver { get; }
	public RaceTracker Tracker { get; }
	public DamageModel Damage { get; }
	public BarrierFlash Flash { get; }

	// Cruces de cada checkpoint (por la geometría, cuente o no para la carrera; spec circuito-meta-salida, 6.3: destellos
	// de los pórticos). La meta reacciona al completar vuelta (Tracker.LapCompleted)
	public event System.Action<RivalCar, int> CheckpointCrossed;
	// Cruza el labio de una franja de cresta (spec circuito-cresta, 4.4): índice de la franja
	public event System.Action<RivalCar, int> CrestCrossed;

	public int Contacts { get; private set; }   // veces que ha empezado a tocar la barrera
	public StuckDetector Stuck { get; } = new();   // lo que lleva atascada, solo para medir

	// Lo que pidió su piloto en el último paso (para la llama de sus toberas; sin control, nada)
	public ShipInput LastInput { get; private set; }

	// Golpes medios y fuertes con otras naves (spec docs/rivales-3-contacto.md, 9): embestidas, recibidos y mutuos
	public int Rams { get; private set; }
	public int Received { get; private set; }
	public int Mutual { get; private set; }

	// Destruida: su caída, y la vuelta en la que ha pasado. Sin PrepareDestruction no se destruye nunca
	public bool Destroyed => Wreckage?.Active ?? false;
	public DestroyedBody Wreckage { get; private set; }
	public event System.Action<RivalCar> HasBeenDestroyed;

	// Cómo está dibujada ahora mismo (lo pone su nodo); sin él, quieta sobre la pista
	public System.Func<DrawnPose> Drawn { get; set; }

	// Choque entre naves (IContactShip)
	public int Id => Entry.Number;
	public ShipShape Shape { get; }
	public HullShape ContactHull => _physics.UseHull ? Ship.Visual.CollisionShape : null;
	public Vector3 PreviousPosition => _previousPosition;
	public PassableState Passable { get; } = new();
	public bool CanCollide => _canDrive;
	public Slipstream Slipstream { get; } = new();

	public Vector3 Position => _position;
	public TrackFrame Frame => _context.Frame;
	public ShipPhysics Physics => _physics;
	public ShipDynamics Dynamics => _physics.Dynamics;
	public ShipBoost Boost => _physics.Boost;
	public BarrierTouch LastTouch => _physics.LastBarrierTouch;

	// Distancia sobre el eje desde la meta (0..largo de la vuelta), para la clasificación
	public float TrackDistance => _physics.HasSurface ? _physics.Surface.Frame.Distance : 0f;

	public RivalPhase Phase => Tracker.State switch
	{
		RaceState.Running => RivalPhase.Running,
		RaceState.Finished => RivalPhase.Finished,
		RaceState.Destroyed => RivalPhase.Destroyed,
		_ => RivalPhase.PreStart
	};

	// paceOffset: el ajuste global de depuración sobre los márgenes de su piloto (fracción)
	public RivalCar(RivalEntry entry, ShipDefinition ship, PilotCache pilots, RivalRaceContext context, float paceOffset = 0f)
	{
		Entry = entry;
		Ship = ship;
		_context = context;
		_tuning = ship.Technical;
		_halfWidth = ship.Visual.CollisionHalfWidth;
		Shape = ShipShape.From(ship.Visual);

		// Los rasgos de su piloto con la dificultad de la carrera; la reacción, con lo de esta salida
		PilotTraits traits = DifficultyRules.Apply(entry.Pilot.Traits, context.Difficulty);
		Driver = new RivalDriver(pilots.Get(ship), context.Frame, _tuning, context.Physics, context.StepTime,
			traits, paceOffset, context.BarrierOffset, new System.Random(entry.Seed), new System.Random(entry.Seed ^ ErrorSeedMask))
		{
			ReactionTime = System.MathF.Max(0f, traits.Reaction + entry.ReactionJitter)
		};
		Tracker = new RaceTracker(context.CheckpointIndices.Count, context.Laps);
		Damage = new DamageModel(context.Damage);
		Flash = new BarrierFlash(context.LapLength, context.Flash);

		_physics.SetTrack(context.Frame, context.BarrierOffset);
		TrackPlacement.GridStart(context.Frame, entry.GridPosition, ship.Visual.NoseDistance, context.TrackWidth, context.Grid,
			context.Hover, out _position, out float yaw);
		_physics.Place(_position, yaw, 0f, context.Physics.Boost);
		_previousPosition = _position;

		_detector = new LineCrossingDetector(context.Frame.Count);
		_detector.Update(context.Frame.NearestIndex(_position.X, _position.Z, _position.Y));
	}

	// Al montar la carrera: la nave se puede destruir. points: los extremos de su casco roto
	public void PrepareDestruction(DestroyedTrack track, IReadOnlyList<Vector3> points)
	{
		_destruction = new DestructionRule(_context.Destruction);
		Wreckage = new DestroyedBody(track, points);
	}

	// Un paso de física entero, sin otras naves. raceStarted: la carrera ya ha dado el GO (el rival arranca su
	// cronómetro en ese paso).
	public void Step(bool raceStarted)
	{
		Move(raceStarted);
		AfterContacts(false);
	}

	// Él mismo visto desde la pista, para la trazada clara de los demás (y la suya)
	public TrafficShip Traffic => TrafficOf(this);

	// Una nave vista desde la pista: distancia y lateral sobre ella, velocidad a lo largo del eje y su forma. Las que no
	// chocan (atravesables o sin conducir) no tapan a nadie.
	public static TrafficShip TrafficOf(IContactShip ship)
	{
		ShipPhysics physics = ship.Physics;
		if (!physics.HasSurface)
			return new TrafficShip(ship.Id, 0f, 0f, 0f, ship.Shape.HalfWidth, ship.Shape.Front, ship.Shape.Back, true);
		FramePoint f = physics.Surface.Frame;
		Vector2 velocity = physics.Dynamics.Velocity;
		float speed = Vector2.Dot(velocity, new Vector2(f.PlanTangent.X, f.PlanTangent.Z));
		float lateralSpeed = Vector2.Dot(velocity, new Vector2(f.PlanRight.X, f.PlanRight.Z));
		return new TrafficShip(ship.Id, f.Distance, physics.Surface.Lateral, speed, ship.Shape.HalfWidth, ship.Shape.Front,
			ship.Shape.Back, ship.Passable.Finished || !ship.CanCollide, lateralSpeed, physics.Spin.Stray, physics.Spin.Spinning);
	}

	// Primera parte del paso: conducir, mover (barrera incluida) y la carrera. Después van los contactos entre naves.
	// traffic: todas las naves de la carrera al empezar el paso (null = conduce sin mirar)
	public void Move(bool raceStarted, IReadOnlyList<TrafficShip> traffic = null)
	{
		float dt = _context.StepTime;
		if (Destroyed)
		{
			Fall(dt);
			return;
		}
		// Con el nivel con el que llega a los golpes de este paso
		_destruction?.Step(Damage.Level, Tracker.State == RaceState.Running, dt);
		if (raceStarted && Tracker.State == RaceState.PreStart)
			Tracker.Start();

		RivalPhase phase = Phase;
		bool canDrive = phase != RivalPhase.PreStart;
		_canDrive = canDrive;
		_previousPosition = _position;

		ShipTuning tuning = _tuning;
		tuning.MaxSpeed *= Damage.TopSpeedFactor * Slipstream.TopFactor;
		tuning.Drag *= Slipstream.DragFactor;
		tuning.TurnRate *= Damage.TurnFactor;
		_physics.Boost.ActivationAllowed = Damage.BoostAllowed;

		_physics.TakeHits();
		var state = new PilotState(new Vector2(_position.X, _position.Z), Dynamics.Velocity, Dynamics.Yaw, Dynamics.Steer,
			Dynamics.Speed, _physics.Surface.Distance, _physics.Surface.Frame.Bank, _physics.Spin.Spinning);
		var status = new RivalStatus(Boost.Charges, _context.Physics.Boost.MaxCharges, Boost.IsImpulseActive,
			Tracker.HasLapLimit && Tracker.CurrentLap >= Tracker.TotalLaps);
		Driver.CrashAware = _physics.UseCrash;
		RivalCommand command = Driver.Decide(phase, state, Boost.CanActivate, Traffic, traffic ?? System.Array.Empty<TrafficShip>(), status);
		_physics.Move(ref _position, command.Input, command.Boost, canDrive, tuning, _halfWidth, _context.Physics, dt, Ship.Visual.CollisionShape);
		LastInput = canDrive ? command.Input : default;

		_detector.Update(_context.Frame.NearestIndex(_position.X, _position.Z, _position.Y));
		if (CheckpointCrossed != null)
			for (int i = 0; i < _context.CheckpointIndices.Count; i++)
				if (_detector.Crossed(_context.CheckpointIndices[i]))
					CheckpointCrossed(this, i);
		if (CrestCrossed != null)
			for (int i = 0; i < _context.CrestBandIndices.Count; i++)
				if (_detector.Crossed(_context.CrestBandIndices[i]))
					CrestCrossed(this, i);
		if (Tracker.State == RaceState.Running)
		{
			Tracker.Advance(_detector, _context.CheckpointIndices, Track.FinishIndex, dt);
			// Al terminar, el impulso en curso se corta como en la llegada del jugador
			if (Tracker.State == RaceState.Finished)
			{
				Boost.CancelImpulse();
				Passable.Finished = true;
			}
		}
	}

	// Segunda parte, con los contactos ya resueltos: barrera (destello, daño) y atasco. touchedShip: ha tocado
	// a otra nave en este paso (cuenta para el atasco).
	public void AfterContacts(bool touchedShip)
	{
		UpdateBarrier(_context.StepTime, _canDrive, touchedShip);
	}

	// Separación de otra nave: la barrera otra vez, sin que pase tiempo
	public void MoveBy(Vector2 delta)
	{
		_position.X += delta.X;
		_position.Z += delta.Y;
		_physics.AfterContactMove(ref _position);
	}

	// Golpe con otra nave que cuenta: estadística y daño (solo en carrera), o la destrucción, que no suma puntos
	public void OnShipImpact(ContactRole role, ImpactLevel level, int points)
	{
		switch (role)
		{
			case ContactRole.Rammer: Rams++; break;
			case ContactRole.Receiver: Received++; break;
			default: Mutual++; break;
		}
		if (Tracker.State == RaceState.Running && !DestroyedBy(level))
			Damage.AddPoints(points);
	}

	// ---------------------------------------------------------------
	// Destruida (spec docs/naves-13-destruccion.md, 17)
	// ---------------------------------------------------------------

	private bool DestroyedBy(ImpactLevel level)
	{
		if (_destruction == null || !_destruction.Hit(level, true, Tracker.State == RaceState.Running))
			return false;
		Destroy(false);
		return true;
	}

	// Depuración (Ctrl + F2): en nivel 3 y destruida por un golpe contra el muro más cercano. False si no está en carrera
	public bool ForceDestruction()
	{
		if (_destruction == null || !_destruction.Force(Tracker.State == RaceState.Running))
			return false;
		Damage.AddPoints(_context.Damage.Level3Points - Damage.Points);   // la chatarra arde
		Destroy(true);
		return true;
	}

	// Como Player.Destroy: desde donde está dibujada y con la velocidad que le ha dejado el golpe
	private void Destroy(bool simulated)
	{
		CrashImpulse hit = !simulated && _physics.LastStrongHit is CrashImpulse real ? real
			: DestroyedLaunch.Simulated(_physics, _halfWidth, Ship.Visual.CollisionFront, simulated);
		DrawnPose drawn = Drawn != null ? Drawn() : OnTrackPose();
		Wreckage.Start(DestroyedLaunch.From(_physics, drawn, hit, CrashSpin.IsWreck(hit, _physics.Crash)), _context.Destruction);
		_physics.Destroy();
		Damage.Stop();
		Tracker.Destroy();
		_canDrive = false;
		LastInput = default;
		HasBeenDestroyed?.Invoke(this);
	}

	private DrawnPose OnTrackPose()
	{
		ShipAttitude.SurfaceAngles(_physics.Surface.Frame.Normal, Dynamics.Yaw, out float pitch, out float roll);
		return new DrawnPose(_position, Quaternion.CreateFromYawPitchRoll(Dynamics.Yaw, pitch, roll));
	}

	// Un paso de la caída: ni piloto, ni motor, ni barreras, ni vueltas
	private void Fall(float dt)
	{
		_previousPosition = _position;
		Wreckage.Step(dt);
		_position = Wreckage.Position;
		_physics.FollowDestroyed(_position, Wreckage.Velocity);
	}

	// Destello, daño (solo en carrera) y atasco, contra la barrera o contra otra nave (siempre que conduce)
	private void UpdateBarrier(float dt, bool canDrive, bool touchedShip)
	{
		BarrierTouch touch = _physics.LastBarrierTouch;
		Flash.Update(dt);
		if (touch.Contact)
		{
			if (touch.IsStart)
				Contacts++;
			if (touch.IsNewImpact)
			{
				Flash.Impact(touch.Side, touch.AxisDistance, touch.Level);
				if (Tracker.State == RaceState.Running && !DestroyedBy(touch.Level))
					Damage.AddImpact(touch.Level, touch.IsWreck);
			}
			else
			{
				Flash.Graze(touch.Side, touch.AxisDistance);
			}
		}

		if (canDrive && !Destroyed)
			Stuck.Update(dt, touch.Contact || touchedShip, Dynamics.RealSpeed, _physics.Vertical.Airborne);
	}
}
