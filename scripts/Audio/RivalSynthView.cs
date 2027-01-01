using Godot;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Audio;

// Sonido del motor de un rival (spec docs/sonido-1b-motores-sinteticos.md, 9; con el núcleo de su nave,
// docs/sonido-3-motores-naves.md, 9): un AudioStreamPlayer3D colgado de la nave, en el bus EngineRivals (sin efectos),
// con un AudioStreamGenerator que rellena el RivalEngineSynth. El reproductor pone el lado y la atenuación (inversa:
// entero hasta RivalReach m y luego RivalReach / d, con los dos valores de SynthMix; la maqueta daba ≈ 5,7 / d, que se
// quedaba corto); su filtro de atenuación y su Doppler, apagados: el filtro de distancia y el Doppler los hace el
// sintetizador. El volumen de los rivales (RivalVolume) va al bus.
//
// Sin reglas: el RivalShip le pasa cada paso la velocidad relativa, la punta base, el gas, el freno, el boost, su velocidad
// en el
// mundo y tu cámara (SetSource). Aquí se mide la cámara activa (posición y velocidad, por diferencia entre pasos de
// física) y se le pasan al sintetizador la distancia, el Doppler y la velocidad relativa, con RivalSoundMath. Con la
// pausa no avanza.
public partial class RivalSynthView : AudioStreamPlayer3D
{
	private static readonly StringName SnBus = "EngineRivals";
	private const int Chunk = EngineSynth.BlockSize * 2;
	private const float BufferLength = 0.1f;
	private const float CameraJump = 30f;           // m en un frame: cambio de cámara o recolocación, no velocidad

	private readonly float[] _mono = new float[Chunk];
	private readonly Vector2[] _frames = new Vector2[Chunk];

	private RivalEngineSynth _synth;
	private SynthMix _mix;
	private EngineRecipe _recipe;
	private GasBrakeSettings _gasBrake;
	private ShipCore _core;
	private RivalVoiceGroup _group;
	private LandingRenderer _landings;   // el de todos los rivales (Player.RivalLandings), con una plaza para este
	private int _landingSlot = -1;
	private SynthRandom _landingSeeds;
	private CollisionRenderer _hits;   // el de todos los rivales (Player.RivalHits), con dos plazas para este: barrera y naves (sonido-8, 6)
	private int _hitSlot = -1;
	private SynthRandom _hitSeeds;
	// Túnel (sonido-9): el búfer de los envíos (Player.TunnelBus; null sin túneles), el envío de este trozo, las muestras
	// empujadas y el desfase con la salida de tu nave (TunnelSendBus.Offset); y el golpe de boca (Player.RivalMouths), una plaza
	private TunnelSendBus _bus;
	private readonly float[] _send = new float[Chunk];
	private long _pushed, _busOffset;
	private bool _busSynced;
	private MouthRenderer _mouths;
	private int _mouthSlot = -1;
	private SynthRandom _mouthSeeds;
	private int _groupSlot = -1;
	private int _seed;
	private double _detune;
	private AudioStreamGeneratorPlayback _playback;
	private int _capacity;   // muestras que caben en el búfer del generador
	private float _rate;
	private Camera3D _camera;
	private Vector3 _cameraPosition;
	private NVec3 _sourceVelocity;
	private float _appliedVolume = -1f;
	private float _appliedReach = -1f;

	public RivalEngineSynth Synth => _synth;

	// Antes de entrar en el árbol: la mezcla, la receta y el gas y freno de tu nave y el grupo de rivales (los objetos del
	// Player) y el
	// núcleo de su nave
	public void Setup(SynthMix mix, EngineRecipe recipe, GasBrakeSettings gasBrake, RivalVoiceGroup group, ShipCore core, int seed,
		double detune, LandingRenderer landings = null, CollisionRenderer hits = null, TunnelSendBus tunnelBus = null,
		MouthRenderer mouths = null)
	{
		_bus = tunnelBus;
		_mouths = tunnelBus != null ? mouths : null;
		_hits = hits;
		_landings = landings;
		_group = group;
		_mix = mix;
		_recipe = recipe;
		_gasBrake = gasBrake;
		_core = core;
		_seed = seed;
		_detune = detune;
	}

	public void SetSource(float speedRatio, float topKmh, bool accelerate, bool brake, bool boost, NVec3 velocity, bool cockpit)
	{
		if (_synth == null)
			return;
		_synth.SpeedRatio = speedRatio;
		_synth.TopKmh = topKmh;
		_synth.Accelerate = accelerate;
		_synth.Brake = brake;
		_synth.BoostActive = boost;
		_synth.Cockpit = cockpit;
		_sourceVelocity = velocity;
	}

	// Aterrizaje del rival (sonido-7, 5): lo pide con semilla nueva; suena en cuanto está calculado (Fill). Lejos (a más de
	// 400 m), ni se pide
	public void TriggerLanding(LandingSoundLevel level)
	{
		if (level == LandingSoundLevel.None || _synth == null || _landingSlot < 0 || _synth.LandingFactor <= 0
			|| _synth.Distance > RivalEngineSynth.SilenceDistance)
			return;
		_landings.Request(_landingSlot, level, _synth.Recipe, (int)(_landingSeeds.Next() * int.MaxValue) + 1);
	}

	// Caída de un siniestro del rival (naves-12-choques, 10.2): el aterrizaje fuerte, a su volumen
	public void TriggerWreckLanding()
	{
		if (_synth == null || _landingSlot < 0 || _synth.LandingFactor <= 0 || _synth.Distance > RivalEngineSynth.SilenceDistance)
			return;
		_landings.Request(_landingSlot, LandingSoundLevel.Strong, _synth.Recipe, (int)(_landingSeeds.Next() * int.MaxValue) + 1,
			WreckSound.RivalLandingVolume);
	}

	// Aire del trompo de este paso (SpinAirVoice): m/s de la nave, los que van de lado y cuánto sopla
	public void SetSpinAir(float speed, float side, float amount)
	{
		if (_synth == null)
			return;
		_synth.SpinAirSpeed = speed;
		_synth.SpinAirSide = side;
		_synth.SpinAirAmount = amount;
	}

	// Fuego de este paso (FireVoice): 1, el del daño 3; 0, nada
	public void SetFire(float amount)
	{
		if (_synth != null)
			_synth.FireAmount = amount;
	}

	// Rastro de este paso (WakeVoice): la I de la nave, si levanta agua y lo mojada que está la pista
	public void SetWake(float intensity, bool water, float wet)
	{
		if (_synth == null)
			return;
		_synth.WakeIntensity = intensity;
		_synth.WakeWater = water;
		_synth.WakeWet = wet;
	}

	// Una explosión de su rastro, con su fuerza, y cortarla (BurstSoundLimit)
	public void TriggerBurst(BurstSoundKind kind, float k) => _synth?.PlayBurst(kind, k);
	public void CutBurst() => _synth?.Burst.Cut();

	// Destruida (naves-13-destruccion, 17.6): al montar la carrera, su voz; la rotura, con el motor que se muere; los golpes de la
	// caída; y cada paso, lo que se arrastra y lo que lleva parada
	public void PrepareDestroyed() => _synth?.PrepareDestroyed(_seed ^ 0x3D97, DestroyedSoundBank.For(_rate));
	public void TriggerBreak() => _synth?.Break();
	public void TriggerFall(bool wall, float strength) => _synth?.Fall(wall, strength);
	public void SetDestroyed(float dragSpeed, float stopped) => _synth?.SetDestroyed(dragSpeed, stopped);

	// Golpe de choque del rival (sonido-8, 6): lo pide con semilla nueva, los G y k de tu nave y tu vista (el fuerte entre
	// naves, F2 en cabina y F3 fuera; 1.2); suena en cuanto está
	// calculado (Fill). Lejos (a más de 400 m), ni se pide
	public void TriggerHit(HitSoundKind kind, HitSoundLevel level, bool wreck = false)
	{
		if (_synth == null || _hitSlot < 0 || _synth.CollisionFactor <= 0 || _synth.Distance > RivalEngineSynth.SilenceDistance)
			return;
		EngineRecipe r = _synth.Recipe;
		int li = (int)level;
		_hits.Request(_hitSlot + (int)kind, kind, level, r.HitG[li], r.HitK[li], (int)(_hitSeeds.Next() * int.MaxValue) + 1,
			_synth.Cockpit, wreck);
	}

	// Golpe sustituido o cortado (sonido-8, 5): lo pedido no llega y lo que suena se funde en 5 ms
	public void CutHit(HitSoundKind kind)
	{
		if (_hitSlot >= 0)
			_hits.Cancel(_hitSlot + (int)kind);
		_synth?.CutHit(kind);
	}

	// Roce continuo del rival (sonido-8, 4): lo que decide CollisionSoundGate
	public void Scraping(ScrapeAction action, ScrapeSoundKind kind)
	{
		if (action == ScrapeAction.None || _synth == null)
			return;
		int seed = action == ScrapeAction.Start ? (int)(_hitSeeds.Next() * int.MaxValue) + 1 : 0;
		_synth.Scraping(action, kind, seed);
	}

	// u de este rival este frame (TunnelHearing, sonido-9)
	public void SetTunnelInside(float inside)
	{
		if (_synth != null)
			_synth.TunnelInside = inside;
	}

	// Semilla de su piano (15.2.5), antes de entrar en el árbol
	public int KerbSeed = -1;

	// Su contacto con el piano de este paso (8.3)
	public void SetKerb(float hit)
	{
		if (_synth != null)
			_synth.KerbHit = hit;
	}

	// Ficha del idle de su nave, antes de entrar en el árbol
	public Vectory.Ship.IdleProfile IdleProfile;

	// Lo del idle de este frame (naves-7-idle 6.3); vapor: si suenan sus soplos
	public void SetIdle(in IdleSoundFrame frame, bool vapor) => _synth?.SetIdle(frame, vapor);

	// Metros hasta la barrera más cercana de este paso (sonido-10, 6); WallGap.Far sin suelo debajo
	public void SetWall(float gap)
	{
		if (_synth != null)
			_synth.WallDistance = gap;
	}

	// Golpe de aire al cruzar la boca de entrada (enter) o de salida, a speed m/s (sonido-9, 5): semilla nueva cada vez;
	// suena en cuanto está calculado (Fill). Lejos (a más de 400 m), ni se pide
	public void TriggerMouth(bool enter, float speed)
	{
		if (_synth == null || _mouthSlot < 0 || _synth.Distance > RivalEngineSynth.SilenceDistance)
			return;
		_mouths.Request(_mouthSlot, enter, MouthGenerator.K(speed), MouthGenerator.MouthAmp, (int)(_mouthSeeds.Next() * int.MaxValue) + 1);
	}

	// Final del impulso del boost del rival (sonido-6, 5): su cola, entera (full) o corta
	public void TriggerBoostTail(bool full)
	{
		_synth?.TriggerBoostTail(full);
	}

	public override void _Ready()
	{
		Bus = SnBus;
		AttenuationModel = AttenuationModelEnum.InverseDistance;
		MaxDb = RivalSoundMath.PlayerMaxDb;   // tope de Godot: muy cerca no pasa de +6 dB
		MaxDistance = RivalSoundMath.PlayerMaxDistance;
		AttenuationFilterDb = 0f;
		AttenuationFilterCutoffHz = 20500f;
		DopplerTracking = DopplerTrackingEnum.Disabled;
		float rate = AudioServer.GetMixRate();
		_rate = rate;
		_synth = new RivalEngineSynth(rate, _seed, _detune, _core, KerbSeed);
		_synth.SetIdleProfile(IdleProfile, _seed ^ 0x1D1E);
		_mix ??= SynthMix.Default;
		if (_recipe != null)
			_synth.Recipe = _recipe;
		if (_gasBrake != null)
			_synth.GasBrake = _gasBrake;
		ApplyMix();
		_groupSlot = _group?.Register() ?? -1;
		_landingSlot = _landings?.AddSlot() ?? -1;
		_landingSeeds = new SynthRandom(_seed ^ 0x5A17);
		if (_hits != null)
		{
			_hitSlot = _hits.AddSlot();
			_hits.AddSlot();
		}
		_hitSeeds = new SynthRandom(_seed ^ 0x3C41);
		_mouthSlot = _mouths?.AddSlot() ?? -1;
		_mouthSeeds = new SynthRandom(_seed ^ 0x7B23);
		if (_bus != null)
			_synth.TunnelSend = _send;
		Stream = new AudioStreamGenerator { MixRate = rate, BufferLength = BufferLength };
	}

	public override void _Process(double delta)
	{
		if (_playback == null)
		{
			Play();
			_playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
			_capacity = _playback?.GetFramesAvailable() ?? 0;   // vacío: todo el búfer libre
		}
		ApplyMix();
		ApplyLevel();
		Fill();
	}

	// La cámara y las naves se mueven en el paso de física: su velocidad se mide aquí, sin los saltos que daría medirla por
	// frame con más fps que pasos de física
	public override void _PhysicsProcess(double delta)
	{
		UpdateListener((float)delta);
	}

	// Lo de la mezcla que va al sintetizador, cada frame (así un cambio en el Inspector se oye al momento)
	private void ApplyMix()
	{
		_synth.Master = _mix.Master;
		_synth.IdleLevel = _mix.RivalIdleLevel;
		_synth.IdleSpeed = _mix.RivalIdleSpeed;
		_synth.CoreLayer = _mix.RivalCoreLayer;
		_synth.ThrustLayer = _mix.RivalThrustLayer;
		_synth.AntiGravLayer = _mix.RivalAntiGravLayer;
		_synth.PassLayer = _mix.RivalPassLayer;
		_synth.KickLayer = _mix.RivalKickLayer;
		_synth.SignatureLayer = _mix.RivalSignatureLayer;
		_synth.EventsLayer = _mix.RivalEventsLayer;
		_synth.TailFactor = _mix.RivalTail;
		_synth.LandingFactor = _mix.RivalLanding;
		_synth.LandingFar = _mix.RivalLandingFar;
		_synth.CollisionFactor = _mix.RivalCollision;
		_synth.WallLayer = _mix.RivalWall;
		_synth.KerbLayer = _mix.RivalKerb;
		_synth.HoverLayer = _mix.RivalHover;
		_synth.Reach = _mix.RivalReach;
		_synth.DopplerAmount = _mix.RivalDoppler;
		_synth.GasHold = _mix.RivalGasHold;
		_synth.BrakeHold = _mix.RivalBrakeHold;
		_synth.TunnelSendVolume = _mix.RivalVolume;
		if (_group != null)
		{
			_group.Enabled = _mix.RivalGroup;
			_synth.GroupTarget = _group.Factor;
		}
	}

	// Lo fuerte que le llega este rival a la cámara, para el volumen de conjunto. Destruido, ya no tiene motor: no baja a los demás
	private void ReportToGroup()
	{
		_group?.Report(_groupSlot, _synth.EngineOff ? 0f : RivalVoiceGroup.Weight(_synth.Distance, _mix.RivalReach));
	}

	// Volumen y alcance de la mezcla (SynthMix), solo cuando cambian
	private void ApplyLevel()
	{
		// El volumen va al bus EngineRivals (el mismo para todos): el del reproductor 3D topa en MaxDb y de cerca no subiría
		if (_mix.RivalVolume != _appliedVolume)
		{
			_appliedVolume = _mix.RivalVolume;
			int bus = AudioServer.GetBusIndex(SnBus);
			if (bus >= 0)
				AudioServer.SetBusVolumeDb(bus, Mathf.LinearToDb(Mathf.Max(_appliedVolume, 0.0001f)));
		}
		if (_mix.RivalReach != _appliedReach)
		{
			_appliedReach = _mix.RivalReach;
			UnitSize = Mathf.Max(_appliedReach, 0.1f);
		}
	}

	public override void _ExitTree()
	{
		_group?.Unregister(_groupSlot);
		_groupSlot = -1;
		Stop();
		_playback?.Dispose();
		_playback = null;
	}

	// Distancia, Doppler y velocidad relativa respecto a la cámara activa
	private void UpdateListener(float dt)
	{
		Camera3D camera = GetViewport().GetCamera3D();
		if (camera == null)
		{
			_synth.Distance = RivalEngineSynth.SilenceDistance + 1f;
			ReportToGroup();
			return;
		}
		Vector3 position = camera.GlobalPosition;
		Vector3 velocity = Vector3.Zero;
		if (camera == _camera && dt > 0f && position.DistanceTo(_cameraPosition) < CameraJump)
			velocity = (position - _cameraPosition) / dt;
		_camera = camera;
		_cameraPosition = position;

		var listener = new NVec3(position.X, position.Y, position.Z);
		var listenerVelocity = new NVec3(velocity.X, velocity.Y, velocity.Z);
		Vector3 own = GlobalPosition;
		var source = new NVec3(own.X, own.Y, own.Z);
		_synth.Distance = NVec3.Distance(listener, source);
		_synth.DopplerTarget = RivalSoundMath.Doppler(listener, listenerVelocity, source, _sourceVelocity);
		_synth.RelativeSpeed = (_sourceVelocity - listenerVelocity).Length();
		ReportToGroup();
	}

	private void Fill()
	{
		if (_playback == null)
			return;
		// Solo hasta el adelanto (GeneratorLead), no el búfer entero: si no, todo sonaba unos 190 ms tarde
		if (_landingSlot >= 0 && _landings.TryTake(_landingSlot, out float[] landing, out int length, out double landingVolume))
			_synth.PlayLanding(landing, length, landingVolume);
		if (_hitSlot >= 0)
			for (int k = 0; k < 2; k++)
				if (_hits.TryTake(_hitSlot + k, out float[] hit, out int hitLength, out bool wreck))
					_synth.PlayHit((HitSoundKind)k, hit, hitLength, wreck);
		if (_mouthSlot >= 0 && _mouths.TryTake(_mouthSlot, out float[] mouth, out int mouthLength))
			_synth.PlayMouth(mouth, mouthLength);
		int available = _playback.GetFramesAvailable();
		int chunks = GeneratorLead.Chunks(_capacity, available, GeneratorLead.Frames(_mix.AudioLead, _rate, Chunk), Chunk);
		// Túnel (sonido-9, 4.3): su envío va al búfer común en la posición de tu nave que le toca (lo que suena ahora aquí
		// es lo que suena ahora allí); el desfase se mantiene salvo que cambie mucho
		ITunnelClock clock = _bus?.Clock;
		if (clock != null && !clock.Running)
			clock = null;   // tu nave aún no suena: sin envío
		if (clock != null && chunks > 0)
		{
			_busOffset = TunnelSendBus.Offset(_busOffset, _busSynced, _pushed - (_capacity - available), clock.Playhead);
			_busSynced = true;
		}
		for (int c = 0; c < chunks; c++)
		{
			_synth.Mix(_mono, Chunk);
			for (int i = 0; i < Chunk; i++)
				_frames[i] = new Vector2(_mono[i], _mono[i]);
			_playback.PushBuffer(_frames);
			if (clock != null && _synth.TunnelSent)
				_bus.Write(_pushed + _busOffset, _send, Chunk);
			_pushed += Chunk;
		}
	}
}
