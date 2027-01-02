using System.Collections.Generic;
using System.Linq;
using Godot;
using Vectory.Autopilot;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Radar;
using Vectory.Ship;

namespace Vectory.Rivals;

// Los rivales de una carrera de RACE (spec docs/rivales-1-parrilla.md, 3 y 4): monta la caché de trazadas (solo las naves
// de la parrilla), crea la carrera pura de cada rival (RivalCar) y su nave (RivalShip), y los apunta en la lista de naves
// en carrera, que leen el radar y el minimapa. Los cascos van en su propia capa con un solo juego de luces, colgado del
// cuerpo del jugador (gira con su nave, así en la cámara exterior los rivales se ven iluminados como ella) y que no se
// apaga en la cabina, como sí lo hacen las luces del casco propio. Sin reglas: la alineación es de RivalLineup y la
// conducción, de RivalCar.
public partial class RivalField : Node3D
{
	private readonly List<RivalShip> _ships = new();
	private readonly List<IContactShip> _contactShips = new();
	private readonly List<TrafficShip> _traffic = new();
	private readonly List<bool> _airborne = new();
	private NearestShips _nearest;
	private float[] _cameraDistances;
	private float _lapLength;
	private HullLightRig _lights;   // el juego de luces que comparten sus cascos
	private RaceShipList _raceShips;
	private IContactShip _player;
	private ContactDamageSettings _contactDamage = ContactDamageSettings.Default;

	// Choques entre naves (spec docs/rivales-3-contacto.md): el jugador y los rivales
	public ShipContactSolver Contacts { get; } = new();

	// Golpes medios y fuertes entre dos rivales en esta carrera (para ver si se comen por detrás)
	public int RivalHits { get; private set; }

	// Tu nave: tipo de roce de este paso y lo perdido por roce en los últimos 5 s (panel de pruebas)
	public GrazeLossMeter PlayerGraze { get; } = new();

	public IReadOnlyList<RivalShip> Ships => _ships;

	// Ajuste global de depuración sobre los márgenes de todos los pilotos (fracción; 0 = los de cada piloto)
	public float PaceOffset { get; private set; }

	// Las luces de los cascos con la ambientación (ajuste en vivo) y su sol dentro del túnel, con el factor de tu nave: es
	// un solo juego de luces para todos (spec docs/circuito-luz-naves.md, 2.1)
	public void SetHullLights(Hull3DSettings settings) => _lights?.Apply(settings);
	public void SetHullSunFactor(float factor) => _lights?.SetSunFactor(factor);

	// Después de añadirlo al árbol: con el circuito ya generado, el jugador ya creado y la carrera ya montada
	public void Setup(IReadOnlyList<RivalEntry> lineup, Track track, Player player, RaceSession race, RaceShipList raceShips,
		RivalRaceContext context, float paceOffset, float cooldownPace, ContactDamageSettings contactDamage)
	{
		_raceShips = raceShips;
		_player = player;
		_contactDamage = contactDamage;
		_lapLength = context.LapLength;
		Contacts.Settings = player.BuildShipContactSettings();
		Contacts.LapLength = _lapLength;
		PaceOffset = paceOffset;
		Hull3DSettings hullSettings = player.BuildHull3DSettings();
		var look = new RivalLook(hullSettings, player.BuildBankSettings(), player.BuildAttitudeSettings(),
			player.BuildFlickerSettings(), player.BuildIndustrialLampSettings(), player.BuildThrusterSettings(), player.BuildTrailSettings(),
			player.BuildLightSettings());

		_lights = new HullLightRig { Name = "RivalHullLights", Layer = ShipHull3D.RivalLayer };
		_lights.Apply(hullSettings);
		player.AddChild(_lights);

		ulong start = Time.GetTicksUsec();
		var pilots = new PilotCache(context.Frame, context.TrackWidth, context.Physics, AutopilotSettings.Default);
		ShipDefinition[] definitions = lineup.Select(e => ShipDefinitions.Resolve(e.ShipDesignId, message => GD.PushWarning(message))).ToArray();
		pilots.Prepare(definitions);
		for (int i = 0; i < lineup.Count; i++)
		{
			RivalEntry entry = lineup[i];
			ShipDefinition definition = definitions[i];
			var car = new RivalCar(entry, definition, pilots, context, paceOffset);
			car.Driver.CooldownPace = cooldownPace;
			var ship = new RivalShip { SoundIndex = i, OnDestroyed = OnShipDestroyed };
			ship.Setup(car, race, raceShips, look, player.FlickerOpacity);
			ship.Listener = player;
			AddChild(ship);
			_ships.Add(ship);
			GD.Print($"[Race] {entry.Id} {entry.Pilot.Nickname} ({PilotProfiles.ScreenName(entry.Pilot.Profile)}): grid {entry.GridPosition}, "
				+ $"{ShipCatalog.Find(entry.ShipDesignId)?.Name ?? entry.ShipDesignId}, "
				+ $"{HullPaints.DisplayName(HullPaints.StyleOf(entry.ShipDesignId) ?? HullStyle.Racing, entry.PaintIndex)}");
		}
		GD.Print($"[Race] Rival pilots ready: {pilots.ComputedShips.Count} ships in {(Time.GetTicksUsec() - start) / 1000.0:0} ms, "
			+ $"difficulty {DifficultyRules.ScreenName(context.Difficulty)}");
		var destroyedTrack = new DestroyedTrack(track.Frame, track.BarrierOffset, track.VisualSurface);
		foreach (RivalShip ship in _ships)
			ship.PrepareDestruction(destroyedTrack);
		Difficulty = context.Difficulty;

		_nearest = new NearestShips(_ships.Count);
		_cameraDistances = new float[_ships.Count];

		_contactShips.Add(player);
		foreach (RivalShip ship in _ships)
			_contactShips.Add(ship.Car);
		SlipstreamSettings slipstream = player.BuildSlipstreamSettings();
		foreach (IContactShip ship in _contactShips)
			ship.Slipstream.Settings = slipstream;
		WarnGridOverlaps();

	}

	// Los rivales más cercanos a la cámara llevan luz y calor bajo la panza (spec docs/naves-7-idle.md, 5.3)
	public override void _Process(double delta)
	{
		if (_nearest == null)
			return;
		for (int i = 0; i < _ships.Count; i++)
			_cameraDistances[i] = _ships[i].CameraDistance;
		_nearest.Update(_cameraDistances);
		for (int i = 0; i < _ships.Count; i++)
			_ships[i].NearCamera = _nearest[i];
	}

	// Un paso de física de la carrera, después del del jugador: mueve los rivales, resuelve los contactos entre todas las
	// naves (con la barrera otra vez) y termina el paso de cada rival (destello, daño y atasco). El daño y la
	// sacudida del jugador los pone Main con Contacts. Con la pausa no se llama.
	public void StepPhysics(bool raceStarted, float dt)
	{
		// Todas las naves al empezar el paso, para la trazada clara: así no importa en qué orden se mueven
		_traffic.Clear();
		_airborne.Clear();
		foreach (IContactShip ship in _contactShips)
		{
			_traffic.Add(RivalCar.TrafficOf(ship));
			_airborne.Add(ship.Physics.Vertical.Airborne);
		}
		UpdateSlipstreams(dt);
		foreach (RivalShip ship in _ships)
			ship.Car.Move(raceStarted, _traffic);

		Contacts.Solve(_contactShips, dt);
		UpdatePlayerGraze(dt);
		YieldOnSideGrazes();
		foreach (ShipContactEvent e in Contacts.Events)
		{
			if (!e.IsNewImpact)
				continue;
			OnImpact(e.A, e.RoleA, e.Level, e.WreckA);
			OnImpact(e.B, e.RoleB, e.Level, e.WreckB);
			if (e.A != _player.Id && e.B != _player.Id)
				RivalHits++;
			GD.Print($"[Race] Contact {e.Level.ToString().ToLowerInvariant()}: {Describe(e)} ({e.ClosingSpeed * 3.6f:0} km/h)");
		}

		foreach (RivalShip ship in _ships)
			ship.Car.AfterContacts(Contacts.Touched(ship.Car.Id));

		// Los que han caído en este paso: su golpe ya no es un siniestro. Fuera del bucle de contactos, que no se pueden tocar en él
		for (int i = 0; i < _fallen.Count; i++)
			Contacts.ClearWreck(_fallen[i]);
		_fallen.Clear();
		for (int i = 0; i < _ships.Count; i++)
			if (_ships[i].Car.Destroyed)
				_ships[i].StepDestroyed();
	}

	// ---------------------------------------------------------------
	// Destruidos (spec docs/naves-13-destruccion.md, 17)
	// ---------------------------------------------------------------

	private readonly List<int> _fallen = new(8);   // en este paso

	// Un rival acaba de quedar destruido: ya está en su primer instante de caída
	public event System.Action<RivalShip> ShipDestroyed;

	// Depuración (Ctrl + F2): destruye al rival en carrera más cercano a un punto. False si no hay ninguno
	public bool ForceDestruction(Vector3 near)
	{
		RivalShip nearest = null;
		foreach (RivalShip ship in _ships)
			if (ship.Car.Phase == RivalPhase.Running && (nearest == null
				|| ship.GlobalPosition.DistanceSquaredTo(near) < nearest.GlobalPosition.DistanceSquaredTo(near)))
				nearest = ship;
		return nearest != null && nearest.Car.ForceDestruction();
	}

	private void OnShipDestroyed(RivalShip ship)
	{
		_fallen.Add(ship.Car.Id);
		ShipDestroyed?.Invoke(ship);
	}

	// El rebufo de cada nave con las demás al empezar el paso (spec docs/rivales-4-personalidades.md, 4.1). Los rivales lo
	// usan en este paso; el jugador, que ya se ha movido, en el siguiente.
	private void UpdateSlipstreams(float dt)
	{
		for (int i = 0; i < _contactShips.Count; i++)
		{
			IContactShip ship = _contactShips[i];
			float target = Slipstream.Target(_traffic[i], _airborne[i], _traffic, _airborne, ship.Slipstream.Settings, _lapLength, out int source);
			ship.Slipstream.Update(target, source, ship.Physics.Boost.IsImpulseActive, dt);
		}
	}

	// Roce de lado: cada rival con poco contacto se aparta de la otra (spec docs/rivales-4-personalidades.md, 4.5)
	private void YieldOnSideGrazes()
	{
		foreach (ShipContactEvent e in Contacts.Events)
		{
			if (e.Graze != GrazeKind.Side)
				continue;
			int a = IndexOfShip(e.A);
			int b = IndexOfShip(e.B);
			if (a < 0 || b < 0)
				continue;
			int away = System.Math.Sign(_traffic[a].Lateral - _traffic[b].Lateral);
			CarOf(e.A)?.Driver.OnSideGraze(away);
			CarOf(e.B)?.Driver.OnSideGraze(-away);
		}
	}

	private int IndexOfShip(int id)
	{
		for (int i = 0; i < _contactShips.Count; i++)
		{
			if (_contactShips[i].Id == id)
				return i;
		}
		return -1;
	}

	private void UpdatePlayerGraze(float dt)
	{
		float loss = 0f;
		GrazeKind kind = GrazeKind.None;
		foreach (ShipContactEvent e in Contacts.Events)
		{
			if (e.Graze == GrazeKind.None || (e.A != _player.Id && e.B != _player.Id))
				continue;
			loss += e.A == _player.Id ? e.GrazeLossA : e.GrazeLossB;
			if (kind != GrazeKind.Side)
				kind = e.Graze;
		}
		PlayerGraze.Add(dt, loss, kind);
	}

	// Puntos de un golpe para una nave, según su papel y si ha empezado un siniestro en ella (los del jugador los suma Main)
	public int ContactPoints(ContactRole role, ImpactLevel level, bool wreck) => ContactDamage.Points(level, role, _contactDamage, wreck);

	private void OnImpact(int id, ContactRole role, ImpactLevel level, bool wreck)
	{
		RivalCar car = CarOf(id);
		car?.OnShipImpact(role, level, ContactPoints(role, level, wreck));
	}

	private RivalCar CarOf(int id)
	{
		foreach (RivalShip ship in _ships)
		{
			if (ship.Car.Id == id)
				return ship.Car;
		}
		return null;
	}

	private string NameOf(int id) => CarOf(id)?.Entry.Pilot.Nickname ?? PilotCatalog.PlayerName;

	private string Describe(ShipContactEvent e)
	{
		if (e.RoleA == ContactRole.Mutual)
			return $"{NameOf(e.A)} and {NameOf(e.B)}, mutual";
		return e.RoleA == ContactRole.Rammer ? $"{NameOf(e.A)} rams {NameOf(e.B)}" : $"{NameOf(e.B)} rams {NameOf(e.A)}";
	}

	// En la previa no se comprueba nada; si con los anchos dos marcas de la parrilla se solapan, se avisa
	private void WarnGridOverlaps()
	{
		for (int i = 0; i < _contactShips.Count; i++)
		{
			for (int j = i + 1; j < _contactShips.Count; j++)
			{
				IContactShip a = _contactShips[i];
				IContactShip b = _contactShips[j];
				if (ShipContactDetector.Overlap(Plan(a.Position), a.Physics.Dynamics.Yaw, a.Shape, Plan(b.Position), b.Physics.Dynamics.Yaw,
					b.Shape, out _))
					GD.PushWarning($"[Race] Grid slots of {NameOf(a.Id)} and {NameOf(b.Id)} overlap");
			}
		}
	}

	private static System.Numerics.Vector2 Plan(System.Numerics.Vector3 p) => new(p.X, p.Z);

	// Dificultad con la que se montó esta carrera
	public Difficulty Difficulty { get; private set; } = DifficultyRules.Default;

	// Errores de los rivales encendidos o no (ERRORS del panel de pruebas)
	public bool ErrorsEnabled { get; private set; } = true;

	public void SetErrorsEnabled(bool enabled)
	{
		ErrorsEnabled = enabled;
		foreach (RivalShip ship in _ships)
			ship.Car.Driver.Errors.Enabled = enabled;
	}

	// Con qué chocan los rivales: el contorno del casco o el ancho fijo de antes (HULL del panel de pruebas)
	public void SetHullEnabled(bool enabled)
	{
		foreach (RivalShip ship in _ships)
			ship.Car.Physics.UseHull = enabled;
	}

	// Los golpes giran la nave o son los de antes (CRASH del panel de pruebas)
	public void SetCrashEnabled(bool enabled)
	{
		foreach (RivalShip ship in _ships)
			ship.Car.Physics.UseCrash = enabled;
	}

	// Cambia el ajuste global de ritmo de todos los rivales al momento (panel de pruebas)
	public void SetPace(float paceOffset)
	{
		PaceOffset = paceOffset;
		foreach (RivalShip ship in _ships)
			ship.Car.Driver.SetPace(paceOffset);
	}

	// Al salir de la escena, fuera de la lista
	public override void _ExitTree()
	{
		if (_raceShips == null)
			return;
		foreach (RivalShip ship in _ships)
			_raceShips.Remove(ship.Car.Entry.Number);
	}
}
