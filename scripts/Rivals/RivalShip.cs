using Godot;
using Vectory.Audio;
using Vectory.Autopilot;
using Vectory.Core;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Effects;
using Vectory.Radar;
using Vectory.Ship;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Rivals;

// Lo que la nave de un rival toma de la del jugador, para verse igual: casco 3D, inclinación, orientación, parpadeo del
// daño y balizas de HAMMER (con los valores del Inspector del Player)
public sealed record RivalLook(Hull3DSettings Hull, BankSettings Bank, AttitudeSettings Attitude, EdgeFlickerSettings Flicker,
	IndustrialLampSettings Lamps, ThrusterFxSettings Thrusters, WingTrailSettings Trails, ShipLightSettings Lights);

// Nave de un rival (spec docs/rivales-1-parrilla.md, 3.3 y 4): pinta la carrera de su RivalCar, que lleva toda la lógica.
// Su casco 3D con su pintura, en la capa de los rivales (ShipHull3D.RivalLayer, iluminada por un juego de luces común),
// con la inclinación al girar y la orientación con la pista del jugador, el daño visible (quemaduras, humo y luces que
// titilan), el brillo de levitación, la anticolisión de BLADE y las balizas de HAMMER. Nada de lo que es solo del jugador:
// ni cámaras, ni cabina, ni HUD, ni sacudida. Se apunta en la lista de naves en carrera en cada paso. Destruida (spec
// docs/naves-13-destruccion.md, 17), enseña su casco roto donde diga la caída y sale de esa lista.
public partial class RivalShip : Node3D
{
	private const float KmhPerMs = 3.6f;

	private readonly ShipBank _bank = new();
	private readonly ShipAttitude _attitude = new();
	private readonly System.Random _flickerRandom = new();
	private Spaceship _ship;
	// Idle (spec docs/naves-7-idle.md): se calcula en cada frame y mueve el casco dentro de la nave, que coloca la física
	private IdleMotion _idle;
	private LiftState _lift;
	private IdlePose _shownIdle;

	// Metros a la cámara, y si está entre los más cercanos, que llevan luz y calor bajo la panza (los elige RivalField)
	public float CameraDistance { get; private set; } = float.PositiveInfinity;
	public bool NearCamera { get; set; }
	// El casco toca el suelo en una explosión de chispas
	public void TouchGround(in Effects.BurstTouch touch) => _ride.Touch(touch.Height, touch.Pitch, touch.Roll);

	private RideMotion _ride;   // movimiento en marcha (spec docs/naves-8-movimiento.md, 5.1), con los ajustes de tu nave
	private RivalCar _car;
	private RaceSession _race;
	private RaceShipList _raceShips;
	private RivalLook _look;
	private EdgeFlicker _flicker;
	private float _flickerOpacity;
	private float _time;
	private float _kerbHit;
	private float _drawnYaw;   // el rumbo con el que está dibujada
	private float _kerbAmplitude;
	private float _kerbTime;   // reloj de la vibración del piano: avanza con los pasos de física
	private int _damageLevel;
	private RivalSynthView _sound;
	private int _boostEndsHeard;   // finales del impulso que ya han dado su cola (sonido-6)

	// Tu nave: su mezcla de sonido y su cámara (spec docs/sonido-1c-motor-5b.md, 1). Antes de añadirlo al árbol.
	public Player Listener { get; set; }

	// La nave que se ve, con su inclinación (de ahí nacen las chispas del derrape)
	public Transform3D HullTransform => _ship.DrawnTransform;
	public Spaceship Hull => _ship;
	public LiftState Lift => _lift;

	// Depuración (spec docs/rivales-3-contacto.md, 9): estado de la trazada clara y pasillo encima de cada rival. Lo
	// enciende el panel de pruebas; dura hasta cerrar el juego.
	public static bool ShowLineStates { get; set; }
	private Label3D _stateLabel;
	private MeshInstance3D _corridor;
	private ImmediateMesh _corridorMesh;
	private StandardMaterial3D _corridorMaterial;

	public RivalCar Car => _car;

	// Avisa cuando queda destruida (lo pone RivalField)
	public System.Action<RivalShip> OnDestroyed { get; init; }

	// Sus faros (spec docs/luces-faros.md, 3), siempre en automático: la noche y el túnel los pone Main
	public Headlights Headlights { get; } = new();

	// Golpes de choque y roce (spec docs/sonido-8-choques.md, 6): los decide Main con CollisionSoundGate
	public void PlayHitSound(HitSoundKind kind, HitSoundLevel level, bool wreck) => _sound?.TriggerHit(kind, level, wreck);
	public void CutHitSound(HitSoundKind kind) => _sound?.CutHit(kind);
	public void ScrapeSound(ScrapeAction action, ScrapeSoundKind kind) => _sound?.Scraping(action, kind);
	// Soplido de muros (sonido-10, 6): metros hasta la barrera más cercana (lo calcula Main). La chatarra no sopla
	public void WallSound(float gap) => _sound?.SetWall(_car.Destroyed ? WallGap.Far : gap);
	// Aire del trompo (spec docs/naves-12-choques.md, 10.2). near: es de los más cercanos a tu nave (lo calcula Main)
	public void SpinAirSound(bool near)
	{
		ShipPhysics physics = _car.Physics;
		_sound?.SetSpinAir(physics.Dynamics.RealSpeed, System.Numerics.Vector2.Dot(physics.Dynamics.Velocity, physics.Dynamics.Right),
			near ? (float)SpinAirVoice.Amount(physics.Spin.Spinning, physics.Spin.Grip) : 0f);
	}
	// Rastro y sus explosiones (spec docs/naves-10-rastro.md, 8): los da WakeView
	public void WakeSound(float intensity, bool water, float wet) => _sound?.SetWake(intensity, water, wet);
	public void BurstSound(BurstSoundKind kind, float k) => _sound?.TriggerBurst(kind, k);
	public void CutBurstSound() => _sound?.CutBurst();
	// Su fuego en nivel 3 o destruida (spec docs/naves-13-destruccion.md, 9): 1, el de la spec; 0, nada (lo dice Main). heard: es
	// de las más cercanas, las que además hacen sonar el arrastre y el metal de su chatarra (17.6)
	public void FireSound(float amount, bool heard)
	{
		if (_car.Destroyed)
		{
			DestroyedBody body = _car.Wreckage;
			amount *= (float)(DestroyedVoice.FireVolume(body.Time + body.StoppedTime, false) / FireVoice.SevereVolume)
				* (Listener?.SynthScrapFireVolume ?? 1f);
			_sound?.SetDestroyed(heard ? body.DragSpeed : 0f, heard ? body.StoppedTime : 0f);
		}
		_sound?.SetFire(amount);
	}
	// Túnel (sonido-9): u de este rival y, si cruzó una boca, su golpe de aire, con su velocidad
	public void TunnelSound(float inside, TunnelCrossing crossing)
	{
		if (_sound == null)
			return;
		_sound.SetTunnelInside(inside);
		if (crossing != TunnelCrossing.None && !_car.Destroyed)
			_sound.TriggerMouth(crossing == TunnelCrossing.Entered, _car.Dynamics.RealSpeed);
	}

	// Rozaduras del casco (spec docs/efectos-5-danos-casco.md): las pone Main con los golpes de la carrera
	private readonly HullWear _hullWear = new(HullWearSettings.Default);
	private int _hullWearVersion;

	public void WearBarrier(in BarrierTouch touch, float dt)
	{
		if (!touch.Contact)
			return;
		_hullWear.Barrier(touch.Side, touch.Level, touch.IsNewImpact, dt);
		PushHullWear();
	}

	public void WearShip(System.Numerics.Vector2 point, ImpactLevel level, bool isNewImpact, float dt)
	{
		ShipVisualProfile visual = _car.Ship.Visual;
		_hullWear.ContactAt(point, new System.Numerics.Vector2(_car.Position.X, _car.Position.Z), _car.Dynamics.Yaw,
			visual.CollisionFront, visual.CollisionBack, level, isNewImpact, dt);
		PushHullWear();
	}

	private void PushHullWear()
	{
		if (_hullWear.Version == _hullWearVersion || _ship == null)
			return;
		_hullWearVersion = _hullWear.Version;
		_ship.SetHullWear(_hullWear.Zones);
	}

	// Su nave dibujada (las chispas de sus luces las suelta Main)
	public Spaceship ShipView => _ship;

	// Antes de añadirlo al árbol
	public void Setup(RivalCar car, RaceSession race, RaceShipList raceShips, RivalLook look, float flickerOpacity)
	{
		_car = car;
		_race = race;
		_raceShips = raceShips;
		_look = look;
		_flickerOpacity = flickerOpacity;
		Name = car.Entry.Id;
	}

	public override void _Ready()
	{
		// Después de Main (prioridad 1, su padre), que mueve los rivales con RivalField.StepPhysics
		ProcessPhysicsPriority = 1;

		ShipDefinition definition = _car.Ship;
		_ship = new Spaceship
		{
			Name = "Spaceship",
			Visual = definition.Visual,
			Use3DHull = true,
			Hull3DLayer = ShipHull3D.RivalLayer,
			Hull3DOwnLights = false
		};
		// La luz en pista y los faros, en el cuerpo: no se mueven con el casco
		var lightMount = new Node3D { Name = "LightMount" };
		_ship.LightMount = lightMount;
		_ship.SetHull3DSettings(_look.Hull);
		_ship.EnableThrusters(_look.Thrusters, 1.7f * _car.Entry.Number);
		_ship.EnableLift(1.7f * _car.Entry.Number);
		_ship.EnableLights(_look.Lights, _car.Entry.Number + 1);
		_ship.EnableTrails(_look.Trails, WingTrailPalette.For(definition.Id, _car.Entry.PaintIndex, _look.Trails));
		if (definition.Visual.Hull3D != null)
			_ship.SetHullPaint(definition.Visual.Hull3D.Style, _car.Entry.PaintIndex);
		AddChild(lightMount);
		AddChild(_ship);
		int number = _car.Entry.Number;
		_ride = new RideMotion(definition.Visual.Ride, definition.Visual.RideExtremes, number, definition.Visual.RolledExtremes);
		_idle = new IdleMotion(definition.Visual.Idle, number, new System.Random(IdleMotion.SeedFor(number)));
		_lift = new LiftState(_ship.LiftMouths, new System.Random(IdleMotion.SeedFor(number, 1)));

		// Sonido del motor: el núcleo de su nave, desafinado al azar por rival (spec docs/sonido-3-motores-naves.md, 9)
		var soundRandom = new System.Random(System.Random.Shared.Next() ^ (_car.Entry.Number * 7919));
		_sound = new RivalSynthView { Name = "EngineSound", KerbSeed = Vectory.Audio.KerbRumbleVoice.SeedFor(definition.Id, 2 + SoundIndex), IdleProfile = definition.Visual.Idle };
		_sound.Setup(Listener?.SoundMix, Listener?.SoundRecipe, Listener?.SoundGasBrake, Listener?.RivalVoices, CoreCatalog.For(definition.Id),
			soundRandom.Next(), RivalEngineSynth.RandomDetune(soundRandom), Listener?.RivalLandings, Listener?.RivalHits, Listener?.TunnelBus,
			Listener?.RivalMouths);
		AddChild(_sound);

		_car.Damage.LevelChanged += OnDamageLevelChanged;
		string id = _car.Entry.Id;
		_car.Tracker.LapCompleted += (lap, time, _) => GD.Print($"[Race] {id} lap {lap}: {Core.TimeFormat.Format(time)}");
		_car.Tracker.RaceFinished += total => GD.Print($"[Race] {id} finished: {Core.TimeFormat.Format(total)}");
		SettleOnSurface();
		Publish();
	}

	// ---------------------------------------------------------------
	// Destruida (spec docs/naves-13-destruccion.md, 17)
	// ---------------------------------------------------------------

	private const float WreckVisibleTo = 1200f;   // m a la cámara: más lejos, sus restos son unos pocos píxeles

	// Los focos del fuego de su chatarra
	public NVec3[] DestroyedFire { get; private set; }

	// Al montar la carrera, ya en el árbol: en el golpe no se crea nada. track: el de todos los rivales
	public void PrepareDestruction(DestroyedTrack track)
	{
		_ship.EnableDestroyedHull(WreckVisibleTo);
		DestroyedFire = _ship.DestroyedFire();
		_car.PrepareDestruction(track, _ship.DestroyedExtremes);
		_car.Drawn = DrawnNow;
		_car.HasBeenDestroyed += OnCarDestroyed;
		_sound?.PrepareDestroyed();
	}

	// El casco tal como se vería ahora mismo: el nodo va un paso por detrás de su carrera
	private DrawnPose DrawnNow()
	{
		Transform3D hull = _ship.DrawnTransform.Orthonormalized();
		var turned = new Basis(Vector3.Up, _car.Dynamics.Yaw - _drawnYaw);
		Quaternion q = (turned * hull.Basis).GetRotationQuaternion();
		return new DrawnPose(_car.Position + ToNumerics(turned * (hull.Origin - GlobalPosition)), new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W));
	}

	// Todo lo que hacía la nave se apaga; al motor lo sustituye el que se muere
	private void OnCarDestroyed(RivalCar car)
	{
		_shownIdle = default;
		_ship.SetIdle(_shownIdle);
		_ship.SetDestroyed(true);
		_kerbHit = 0f;
		CameraDistance = float.PositiveInfinity;   // no ocupa plaza de las que llevan luz bajo la panza
		_raceShips.Remove(_car.Entry.Number);
		_sound?.SetIdle(default, false);
		_sound?.TriggerBreak();
		PoseDestroyed();
		GD.Print($"[Race] {_car.Entry.Pilot.Nickname} destroyed on lap {_car.Tracker.CurrentLap}");
		OnDestroyed?.Invoke(this);
	}

	// Un paso de la caída, ya dado por su RivalCar (lo llama RivalField, antes de los efectos)
	public void StepDestroyed()
	{
		DestroyedBody body = _car.Wreckage;
		for (int i = 0; i < body.HitCount; i++)
			_sound?.TriggerFall(body.Hit(i).Wall, body.Hit(i).Strength);
		if (!body.Stopped || !_wreckPlaced)
			PoseDestroyed();
		_wreckPlaced = body.Stopped;
	}

	private bool _wreckPlaced;   // parada y ya en su sitio: moverla cuesta

	private void PoseDestroyed()
	{
		NVec3 p = _car.Wreckage.Position;
		System.Numerics.Quaternion q = _car.Wreckage.Rotation;
		var position = new Vector3(p.X, p.Y, p.Z);
		GlobalPosition = position;
		_ship.GlobalTransform = new Transform3D(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)), position);
	}

	private void SetWreckSource()
	{
		NVec3 v = _car.Wreckage.Velocity;
		_sound?.SetSource(0f, _car.Ship.Technical.MaxSpeed * KmhPerMs, false, false, false, v, Listener != null && Listener.View == CameraView.Cockpit);
	}

	// Pinta el paso que acaba de dar su RivalCar (lo mueve RivalField, con los contactos entre naves)
	public override void _PhysicsProcess(double delta)
	{
		if (_car.Destroyed)
		{
			SetWreckSource();
			return;
		}
		ShipDynamics d = _car.Dynamics;
		float top = _car.Ship.Technical.MaxSpeed * _car.Damage.TopSpeedFactor;
		float speedRatio = top > 0f ? d.RealSpeed / top : 0f;
		_bank.Update(d.Steer, speedRatio, d.Drifting, _look.Bank, (float)delta);
		_kerbTime += (float)delta;
		ShipPhysics physics = _car.Physics;
		if (physics.HasSurface)
		{
			_attitude.Update(physics.Vertical.Grounded || physics.Spin.Wreck.Active, physics.Vertical.Landed, physics.Surface.Frame.Normal, d.Yaw,
				physics.Vertical.VerticalSpeed, d.RealSpeed, _look.Attitude, (float)delta);
		}
		ShipInput input = _car.LastInput;
		RideSettings rideSettings = Listener != null ? Listener.BuildRideSettings() : RideSettings.Default;
		_ride.TakeCrash(physics, rideSettings.CrashWeight);
		_ride.Update(RideInput.From(physics, RideInput.OrderOf(input), top, _car.Position.Y, _car.Ship.Visual.CollisionHalfWidth,
			Circuit.Track.ShipHover, Listener?.Gravity ?? ShipPhysicsDefaults.Gravity),
			rideSettings, (float)delta);
		ApplyTransform();
		_ship.FeedThrusters(new ThrusterInput
		{
			Accelerate = input.Accelerate,
			Brake = input.Brake,
			Steer = ThrusterInput.SteerOf(input),
			Drifting = d.Drifting,
			SlipAngle = d.SlipAngle,
			Boosting = _car.Boost.IsImpulseActive,
			Speed = d.RealSpeed,
			TopSpeed = _car.Ship.Technical.MaxSpeed,
			DamageLevel = _damageLevel
		});
		Headlights.Update((float)delta);
		_ship.FeedLightContext(new ShipLightContext
		{
			Altitude = physics.HasSurface ? physics.Surface.Height - Circuit.Track.ShipHover : 0f,
			OnGrid = _car.Phase == RivalPhase.PreStart,
			HeadlightsOut = 1f - Headlights.On,
			Day = !Headlights.Night
		});
		_ship.FeedTrails((float)delta, new WingTrailMotion { Velocity = d.Velocity, Drifting = d.Drifting, SlipAngle = d.SlipAngle });
		float baseTop = _car.Ship.Technical.MaxSpeed;
		_sound.SetSource(baseTop > 0f ? d.RealSpeed / baseTop : 0f, baseTop * KmhPerMs, input.Accelerate, input.Brake,
			_car.Boost.IsImpulseActive, new NVec3(d.Velocity.X, physics.Vertical.VerticalSpeed, d.Velocity.Y), Listener != null && Listener.View == CameraView.Cockpit);
		// Cola del boost (spec docs/sonido-6-cola-boost.md, 5): corta si lo canceló frenando; entera si acabó solo o en la meta
		if (_car.Boost.ImpulseEnds != _boostEndsHeard)
		{
			_boostEndsHeard = _car.Boost.ImpulseEnds;
			_sound.TriggerBoostTail(_car.Boost.LastImpulseEnd != BoostEnd.Braked);
		}
		// Aterrizaje (spec docs/sonido-7-aterrizaje.md, 5): con el nivel de su caída y los umbrales y el mínimo de tu nave
		if (physics.Vertical.Landed && Listener != null)
			_sound.TriggerLanding(LandingSound.Level(physics.Vertical.LandingSpeed, Listener.SoundRecipe.LandingMinSpeed,
				Listener.LandingThresholds));
		if (physics.Vertical.Crashed)
			_sound.TriggerWreckLanding();
		Publish();
	}

	// Efectos del casco: anticolisión, balizas y parpadeo. Con la pausa no avanzan.
	public override void _Process(double delta)
	{
		if (_car.Destroyed)
		{
			UpdateLineStateDebug();   // para quitar su texto
			return;
		}
		float dt = (float)delta;
		_time += dt;
		UpdateIdle(dt);
		ShipPhysics physics = _car.Physics;
		if (_ship.HasHull3D && physics.HasSurface)
		{
			_ship.UpdateHullEffects(_time);
			(float boost, float damage) = IndustrialHullBeacons.Intensities(_car.Boost.IsImpulseActive, _damageLevel, true, _time, _look.Lamps);
			_ship.SetHullBeacons(boost, damage);
		}

		if (_flicker != null && _flicker.Update(dt))
			_ship.ShowEdgeFlicker(_flicker, _flickerOpacity);

		UpdateLineStateDebug();
	}

	// Texto del estado (CLEAR, PASS L, PASS R, FOLLOW) y pasillo de la trazada, desplazada, hasta la distancia de mirada
	private void UpdateLineStateDebug()
	{
		bool show = ShowLineStates && OS.IsDebugBuild() && _car.Phase == RivalPhase.Running;
		if (!show)
		{
			if (_stateLabel != null)
			{
				_stateLabel.Visible = false;
				_corridor.Visible = false;
			}
			return;
		}

		if (_stateLabel == null)
		{
			_stateLabel = new Label3D
			{
				Name = "LineState",
				TopLevel = true,
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				FixedSize = true,
				FontSize = 32,
				PixelSize = 0.0012f,
				Shaded = false
			};
			AddChild(_stateLabel);
			_corridorMesh = new ImmediateMesh();
			_corridorMaterial = new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				VertexColorUseAsAlbedo = true,
				NoDepthTest = true
			};
			_corridor = new MeshInstance3D { Name = "Corridor", TopLevel = true, Mesh = _corridorMesh };
			AddChild(_corridor);
		}

		ClearLine line = _car.Driver.ClearLine;
		(string text, Color color) = line.State switch
		{
			LineState.PassLeft => ("PASS L", Palette.RivalStatePass),
			LineState.PassRight => ("PASS R", Palette.RivalStatePass),
			LineState.Follow => ("FOLLOW", Palette.RivalStateFollow),
			LineState.Slip => ("SLIP", Palette.RivalStateSlip),
			LineState.AttackLeft => ("ATTACK L", Palette.RivalStateAttack),
			LineState.AttackRight => ("ATTACK R", Palette.RivalStateAttack),
			LineState.DefendLeft => ("DEFEND L", Palette.RivalStateDefend),
			LineState.DefendRight => ("DEFEND R", Palette.RivalStateDefend),
			_ => ("CLEAR", Palette.RivalStateClear)
		};
		_stateLabel.Visible = true;
		_stateLabel.Text = text;
		_stateLabel.Modulate = color;
		_stateLabel.GlobalPosition = GlobalPosition + Vector3.Up * 3f;

		_corridor.Visible = true;
		_corridorMesh.ClearSurfaces();
		_corridorMesh.SurfaceBegin(Mesh.PrimitiveType.Lines, _corridorMaterial);
		RacingLine racing = _car.Driver.Pilot.Line;
		Circuit.TrackFrame frame = _car.Frame;
		float start = _car.TrackDistance;
		float half = _car.Shape.HalfWidth;
		const float Step = 4f;
		for (float d = 0f; d < line.Lookahead; d += Step)
		{
			foreach (float side in new[] { -half, half })
			{
				AddCorridorPoint(frame, racing, start + d, line.Offset + side, color);
				AddCorridorPoint(frame, racing, start + d + Step, line.Offset + side, color);
			}
		}
		_corridorMesh.SurfaceEnd();
	}

	private void AddCorridorPoint(Circuit.TrackFrame frame, RacingLine racing, float distance, float lateral, Color color)
	{
		float lap = frame.LapLength;
		float s = ((distance % lap) + lap) % lap;
		Circuit.FramePoint f = frame.At(s);
		NVec3 p = f.Position + f.Right * (racing.LateralAt(s) + lateral) + f.Normal * 0.3f;
		_corridorMesh.SurfaceSetColor(color);
		_corridorMesh.SurfaceAddVertex(new Vector3(p.X, p.Y, p.Z));
	}

	private void OnDamageLevelChanged(int level)
	{
		_damageLevel = level;
		_ship.SetHullDamage(level, false);
		_flicker ??= new EdgeFlicker(_ship.EdgeCount, _look.Flicker, _flickerRandom);
		_flicker.SetLevel(level);
		_ship.ShowEdgeFlicker(_flicker, _flickerOpacity);
	}

	// En el suelo y con la orientación de la superficie al momento (al colocarla)
	private void SettleOnSurface()
	{
		ShipPhysics physics = _car.Physics;
		if (physics.HasSurface)
		{
			ShipAttitude.SurfaceAngles(physics.Surface.Frame.Normal, _car.Dynamics.Yaw, out float pitch, out float roll);
			_attitude.Reset(pitch, roll);
		}
		else
		{
			_attitude.Reset();
		}
		ApplyTransform();
	}

	// Cuerpo con rumbo, cabeceo y ladeo (orden YXZ de Godot, como el del jugador) y, dentro, el casco con su movimiento en
	// marcha; con RideAmount a 0, solo la inclinación de antes y los choques. De una vez cada uno: mover el casco cuesta
	private void ApplyTransform()
	{
		NVec3 p = _car.Position;
		_drawnYaw = _car.Dynamics.Yaw;
		GlobalTransform = new Transform3D(Basis.FromEuler(new Vector3(_attitude.Pitch, _car.Dynamics.Yaw, _attitude.Roll)),
			new Vector3(p.X, p.Y, p.Z));
		RidePose pose = _ride.Blend(new RidePose(0f, 0f, 0f, _bank.Angle, 0f, 0f), Listener?.RideAmount ?? 1f);
		float kerb = KerbShake.Hull(_kerbHit, _kerbTime, _kerbAmplitude);
		_ship.Transform = new Transform3D(Basis.FromEuler(new Vector3(pose.Pitch, pose.Yaw, pose.Roll)),
			new Vector3(pose.Lateral, kerb + pose.Rise, pose.Back));
	}

	// Idle en cada frame, con los ajustes de tu nave. Con la pausa no avanza. Mover el casco cuesta: solo se escribe cuando el
	// cambio llega a verse desde la cámara; en marcha, a 0, nada.
	private void UpdateIdle(float dt)
	{
		IdleSettings settings = Listener != null ? Listener.BuildIdleSettings() : IdleSettings.Default;
		float kmh = _car.Dynamics.RealSpeed * KmhPerMs;
		_idle.Update(kmh, _damageLevel, settings, dt);
		ShipPhysics physics = _car.Physics;
		_lift.Update(_idle, kmh, _damageLevel, settings, dt, physics.HasSurface && physics.Vertical.Airborne);
		_sound.SetIdle(IdleSoundFrame.From(_idle, _lift), NearCamera);
		Camera3D camera = GetViewport().GetCamera3D();
		float distance = camera != null ? camera.GlobalPosition.DistanceTo(GlobalPosition) : 0f;
		CameraDistance = distance;
		_ship.ShowLift(_lift, new LiftView(settings, distance, NearCamera, Headlights.Night), dt);
		if (!IdlePose.IsVisibleChange(_shownIdle, _idle.Pose, distance))
			return;
		_shownIdle = _idle.Pose;
		_ship.SetIdle(_shownIdle);
	}

	// Contacto con el piano de este paso (spec docs/circuito-suelo-pianos-barrera.md, 8.3): su casco vibra; lo pone Main
	// después de su paso, así que la vibración va un paso detrás (no se nota)
	public void SetKerbHit(float hit, float amplitude)
	{
		_kerbHit = hit;
		_kerbAmplitude = amplitude;
		_sound?.SetKerb(hit);
	}

	// Su índice entre los rivales (para la semilla de su piano, 15.2.5), antes de entrar en el árbol
	public int SoundIndex;

	// Para la lista de naves en carrera (radar y minimapa)
	private void Publish()
	{
		Basis basis = GlobalBasis;
		_raceShips.Set(new RaceShip(_car.Entry.Number, ToNumerics(GlobalPosition), ToNumerics(-basis.Z), ToNumerics(basis.Y)));
	}

	private static NVec3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);
}
