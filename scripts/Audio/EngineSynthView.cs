using Godot;
using Vectory.Ship;

namespace Vectory.Audio;

// Sonido del motor de tu nave (spec docs/sonido-3-motores-naves.md; generador de docs/sonido-1b-motores-sinteticos.md,
// 6): un AudioStreamPlayer (no 3D) en el bus EnginePlayer, sin efectos, con un AudioStreamGenerator que rellenan dos
// EngineSynth a la frecuencia de mezcla del proyecto, uno por canal: estéreo como la maqueta, donde cada ruido es distinto
// en cada canal (sonido-4; los dos hacen las mismas cuentas y solo cambian los ruidos), y a la salida el compresor de la
// maqueta (BrowserCompressor). La cabina la tiene en cuenta el propio sintetizador.
//
// Sin reglas: el Player le pasa cada paso la velocidad relativa, la punta, el gas, el boost, la cámara y el freno (SetSource); la
// receta del Inspector es el mismo objeto que rellena el Player. Aquí se empujan al generador todos los frames que
// quepan, en trozos fijos (sin basura por frame). Con el árbol en pausa no se procesa: el reproductor se pausa con él y
// el sintetizador no avanza; al volver, sigue donde estaba.
public partial class EngineSynthView : AudioStreamPlayer, ITunnelClock
{
	private static readonly StringName SnBus = "EnginePlayer";
	private const int Chunk = EngineSynth.BlockSize * 2;
	private const float BufferLength = 0.1f;   // s: el de serie (0,5 s) da demasiado retraso

	private readonly float[] _left = new float[Chunk], _right = new float[Chunk];
	private readonly Vector2[] _frames = new Vector2[Chunk];

	private readonly EngineSynth[] _synths = new EngineSynth[2];
	private BrowserCompressor _compressor;   // el de la maqueta (sonido-4); el bus Master solo lleva el limitador
	private EngineRecipe _recipe;
	private ShipCore _core;
	private GasBrakeSettings _gasBrake;
	private int _seed;
	private AudioStreamGeneratorPlayback _playback;
	private int _capacity;   // muestras que caben en el búfer del generador
	private float _rate;
	private int _skips;
	private LandingRenderer _landing;   // calcula el aterrizaje en su hilo (sonido-7 v2.0, 2.2)
	private SynthRandom _landingSeeds;
	private CollisionRenderer _hits;   // calcula los golpes de choque en su hilo (sonido-8, 3.1): plaza 0 barrera, 1 naves
	private SynthRandom _hitSeeds;
	// Túneles (sonido-9): el efecto (uno por carrera, solo si el circuito tiene túneles), los envíos de los dos canales, su
	// suma mono, el eco que vuelve (de un trozo al siguiente: un trozo de retraso, ~5 ms) y el golpe de boca en su hilo
	private TunnelFx _tunnelFx;
	private float _tunnelHalfWidth = -1;
	private double _tunnelHeight = TunnelFx.DefaultHeight;   // m: alto del techo (el de la pieza del túnel)
	private readonly float[] _sendL = new float[Chunk], _sendR = new float[Chunk], _fxIn = new float[Chunk];
	private readonly float[] _wetL = new float[Chunk], _wetR = new float[Chunk];
	private MouthRenderer _mouths;
	private SynthRandom _mouthSeeds;
	// Los envíos de los rivales (sonido-9, 4.3): el búfer común, lo que se saca de él en cada trozo y las muestras empujadas
	// al generador (el reloj con el que los rivales se alinean)
	private TunnelSendBus _bus;
	private readonly float[] _rivalIn = new float[Chunk];
	private long _pushed;
	// Soplido de muros (sonido-10): una voz para los dos canales, ya repartida en L y R, y la distancia al muro de este paso
	private WallAirVoice _wall;
	private readonly float[] _wallL = new float[Chunk], _wallR = new float[Chunk];
	private float _wallGap = WallGap.Far;
	private int _wallSide = 1;
	// Aire del trompo (naves-12-choques, 10.2): mono, sumado al soplido, con lo de fuera; lo de este paso
	private SpinAirVoice _spinAir;
	private readonly float[] _spinAirMono = new float[Chunk];
	private float _spinSpeed, _spinSide, _spinAmount;
	// Fuego del daño 3 (naves-13-destruccion, 9): mono, sumado al soplido, con lo de fuera; lo de este paso
	private FireVoice _fire;
	private readonly float[] _fireMono = new float[Chunk];
	private float _fireAmount;
	// Rastro y explosiones (naves-10-rastro, 8): mono, sumados al soplido, con lo de fuera; lo de este paso
	private WakeVoice _wake;
	private BurstVoice _burst;
	private readonly float[] _wakeMono = new float[Chunk];
	private float _wakeIntensity, _wakeWet;
	private bool _wakeWater;
	// Tu nave destruida (naves-13-destruccion, 9): mono, sumado al soplido, con lo de fuera; solo en RACE
	private DestroyedVoice _destroyed;
	private readonly float[] _destroyedMono = new float[Chunk];
	// Pianos (circuito-suelo-pianos-barrera 15.2.3): su voz, ya repartida en L y R, con el cuerpo de cabina (lowshelf por
	// canal) y sumada al soplido, con lo de fuera; su hit y el lado del último piano pisado
	private KerbRumbleVoice _kerb;
	private int _kerbSeed = KerbRumbleVoice.SeedFor(KerbRumbleVoice.VectorId, 1);
	private readonly float[] _kerbL = new float[Chunk], _kerbR = new float[Chunk];
	private LowShelf _kerbShelfL, _kerbShelfR;
	private float _kerbHit;
	private int _kerbSide = 1;
	// Idle (naves-7-idle 6.1): zumbido, thrusters y vapor, mono, sumados al soplido, con lo de fuera
	private IdleVoices _idle;
	private IdleProfile _idleProfile;
	private readonly float[] _idleMono = new float[Chunk];
	// Meta, semáforo, parrilla y checkpoints (circuito-meta-salida 2.4): sus trozos ya calculados, sumados con lo de fuera
	// (por la cabina y el envío del túnel)
	private TrackSfxPlayer _trackSfx;

	// Adelanto del sonido sobre el reproductor, s (GeneratorLead): el Player lo pasa del Inspector cada frame
	public float Lead = GeneratorLead.DefaultSeconds;

	// El sintetizador del canal izquierdo, para las pruebas (null hasta _Ready)
	public EngineSynth Synth => _synths[0];

	// Antes de entrar en el árbol: la receta del Inspector, el núcleo de la nave y la semilla de su piano (15.2.5)
	public void Setup(EngineRecipe recipe, ShipCore core, int seed, int kerbSeed)
	{
		_recipe = recipe;
		_core = core;
		_seed = seed;
		_kerbSeed = kerbSeed;
	}

	public void SetSource(float speedRatio, float topKmh, bool accelerate, bool boost, bool cockpit, bool brake)
	{
		for (int c = 0; c < 2; c++)
		{
			EngineSynth s = _synths[c];
			if (s == null)
				return;
			s.SpeedRatio = speedRatio;
			s.TopKmh = topKmh;
			s.Accelerate = accelerate;
			s.BoostActive = boost;
			s.Cockpit = cockpit;
			s.Brake = brake;
		}
	}

	// La nave está destruida: el motor se apaga con un fundido corto y no vuelve (EngineSynth.EngineOff)
	public void StopEngine()
	{
		for (int c = 0; c < 2; c++)
			if (_synths[c] != null)
				_synths[c].EngineOff = true;
	}

	// Otro núcleo (F10, panel de ajuste: otra nave en plena carrera), con la semilla de piano de esa nave
	public void SetCore(ShipCore core, int kerbSeed)
	{
		_destroyed?.Reset();
		_core = core;
		_landing?.Cancel();
		_hits?.CancelAll();
		ResetTunnel();
		_wall?.Reset();
		_spinAir?.Reset();
		_fire?.Reset();
		_wake?.Reset();
		_burst?.Stop();
		_kerbSeed = kerbSeed;
		if (_kerb != null)
			_kerb = new KerbRumbleVoice(_rate, kerbSeed);   // en reposo, con su semilla
		_kerbHit = 0f;
		for (int c = 0; c < 2; c++)
			_synths[c]?.SetCore(core);
	}

	// Distancia al muro más cercano (m) y su lado (±1) de este paso (sonido-10, 3); WallGap.Far sin suelo debajo
	public void SetWall(float gap, int side)
	{
		_wallGap = gap;
		_wallSide = side;
	}

	// Aire del trompo de este paso: m/s de la nave, los que van de lado y cuánto sopla (SpinAirVoice.Amount)
	public void SetSpinAir(float speed, float side, float amount)
	{
		_spinSpeed = speed;
		_spinSide = side;
		_spinAmount = amount;
	}

	// La nave puede acabar destruida (RACE), ya en el árbol: sus sonidos se calculan ahora, en otro hilo
	public void PrepareDestroyed()
	{
		if (_rate > 0)
			_destroyed ??= new DestroyedVoice(_rate, _seed ^ 0x3D97, DestroyedSoundBank.For(_rate));
	}

	// Se acaba de romper, y cada golpe de la caída, con su fuerza (0–1)
	public void TriggerBreak() => _destroyed?.Break(_synths[0].Recipe);
	public void TriggerFall(bool wall, float strength) => _destroyed?.Hit(wall, strength, _synths[0].Recipe);

	// Lo de este paso de la chatarra: m/s de arrastre, s parada y m a la cámara
	public void SetDestroyed(float dragSpeed, float stopped, float distance) => _destroyed?.Set(dragSpeed, stopped, distance);

	// Fuego de este paso: 1, el del daño 3; 0, nada
	public void SetFire(float amount) => _fireAmount = amount;

	// Rastro de este paso: la I de la nave, si levanta agua y lo mojada que está la pista
	public void SetWake(float intensity, bool water, float wet)
	{
		_wakeIntensity = intensity;
		_wakeWater = water;
		_wakeWet = wet;
	}

	// Una explosión del rastro, con su fuerza
	public void TriggerBurst(BurstSoundKind kind, float k) => _burst?.Play(kind, k);

	public WakeVoice Wake => _wake;
	public BurstVoice Burst => _burst;

	// La voz del soplido, para las pruebas (null hasta _Ready)
	public WallAirVoice Wall => _wall;

	// Contacto con el piano de este paso (8.3) y el lado del último piano pisado (±1)
	public void SetKerb(float hit, int side)
	{
		_kerbHit = hit;
		_kerbSide = side >= 0 ? 1 : -1;
	}

	public KerbRumbleVoice Kerb => _kerb;

	// Ficha del idle de la nave: antes de entrar en el árbol y con F10
	public void SetIdleProfile(IdleProfile profile)
	{
		_idleProfile = profile;
		_idle?.SetProfile(profile);
	}

	// Lo del idle de este frame (naves-7-idle 6)
	public void SetIdle(in IdleSoundFrame frame)
	{
		_idle?.Set(frame);
		for (int c = 0; c < 2; c++)
			if (_synths[c] != null)
				_synths[c].IdleAmount = frame.K;
	}

	public IdleVoices Idle => _idle;

	// Lo que suena de la meta, el semáforo, la parrilla y los checkpoints (null, nada)
	public void SetTrackSfx(TrackSfxPlayer player) => _trackSfx = player;

	// Ajustes de soltar gas y frenar (sonido-2, 8): el mismo objeto del Player, que lo rellena del Inspector
	public void SetGasBrake(GasBrakeSettings settings)
	{
		_gasBrake = settings;
		for (int c = 0; c < 2; c++)
			if (_synths[c] != null)
				_synths[c].GasBrake = settings;
	}

	// Lo de este frame (sonido-2, 3.4; sonido-3, 6 y 7): golpes, soplido, válvula, golpe al retomar con su corte y su pop,
	// fuerza de frenada y latido magnético; entra en los dos sintetizadores antes de rellenar el búfer. Con quietLift (el
	// piloto de depuración, F7, que suelta y pisa sin parar) no suenan los petardeos al soltar, la válvula ni el tsik al soltar
	public void Feed(GasBrakeEvents events, GasKick kick, bool quietLift = false)
	{
		for (int c = 0; c < 2; c++)
		{
			EngineSynth s = _synths[c];
			if (s == null)
				return;
			s.BrakeStrength = events.BrakeStrength;
			s.SetBeat(events.BeatPhase);
			if (events.HasPop && !quietLift)
				s.TriggerPop(events.Pop.Strength);
			if (events.HasBlow)
				s.TriggerBlow(events.BlowSpeed);
			if (events.HasValve && !quietLift)
				s.TriggerValve(events.BlowSpeed);
			if (kick.HasStart)
				s.StartKick(kick.StartIsBoost);
			if (kick.HasCut)
				s.CutKick();
			if (kick.HasPop)
				s.TriggerKickPop();
			if ((events.HasTsikLift && !quietLift) || events.HasTsikBrake)
				s.TriggerTsik(events.TsikSpeed);
		}
	}

	// Final del impulso del boost (sonido-6): la cola, entera (full) o corta, en los dos sintetizadores
	public void TriggerBoostTail(bool full)
	{
		for (int c = 0; c < 2; c++)
			_synths[c]?.TriggerBoostTail(full);
	}

	// Aterrizaje (sonido-7 v2.0): pide el del nivel de su caída, con semilla nueva; suena en los dos sintetizadores (el
	// mismo búfer, mono como la maqueta) en cuanto está calculado (Fill)
	public void TriggerLanding(LandingSoundLevel level)
	{
		if (level == LandingSoundLevel.None || _landing == null)
			return;
		_landing.Request(level, _synths[0].Recipe, (int)(_landingSeeds.Next() * int.MaxValue) + 1);
	}

	// Caída de un siniestro (naves-12-choques, 10.2): el aterrizaje fuerte, a su volumen
	public void TriggerWreckLanding()
	{
		_landing?.Request(0, LandingSoundLevel.Strong, _synths[0].Recipe, (int)(_landingSeeds.Next() * int.MaxValue) + 1,
			WreckSound.LandingVolume);
	}

	// Golpe de choque (sonido-8): pide el de ese tipo y nivel, con semilla nueva y tu vista (el fuerte entre naves, F2 en
	// cabina y F3 fuera; 1.2); suena en los dos sintetizadores (el mismo
	// búfer, mono como la maqueta) en cuanto está calculado (Fill)
	public void TriggerHit(HitSoundKind kind, HitSoundLevel level, bool wreck = false)
	{
		if (_hits == null)
			return;
		EngineRecipe r = _synths[0].Recipe;
		int li = (int)level;
		_hits.Request((int)kind, kind, level, r.HitG[li], r.HitK[li], (int)(_hitSeeds.Next() * int.MaxValue) + 1,
			_synths[0].Cockpit, wreck);
	}

	// Golpe sustituido o cortado (sonido-8, 5): lo pedido no llega y lo que suena se funde en 5 ms
	public void CutHit(HitSoundKind kind)
	{
		_hits?.Cancel((int)kind);
		for (int c = 0; c < 2; c++)
			_synths[c]?.CutHit(kind);
	}

	// Roce continuo (sonido-8, 4): lo que decide CollisionSoundGate, en los dos sintetizadores con la misma semilla (mono)
	public void Scraping(ScrapeAction action, ScrapeSoundKind kind)
	{
		if (action == ScrapeAction.None || _hitSeeds == null)
			return;
		int seed = action == ScrapeAction.Start ? (int)(_hitSeeds.Next() * int.MaxValue) + 1 : 0;
		for (int c = 0; c < 2; c++)
			_synths[c]?.Scraping(action, kind, seed);
	}

	// Túneles (sonido-9): el circuito los tiene, con este medio ancho de pista, el alto de la sección de la pieza del túnel
	// (apex de su manifiesto; 0 sin pieza: TunnelFx.CeilingHeight) y el búfer de los envíos de los rivales; el efecto se
	// crea una vez (aquí o en _Ready)
	public void SetupTunnels(float halfTrackWidth, float apex, TunnelSendBus bus)
	{
		_tunnelHalfWidth = halfTrackWidth;
		_tunnelHeight = TunnelFx.CeilingHeight(apex);
		_bus = bus;
		CreateTunnel();
	}

	// La muestra de tu salida que suena ahora: las empujadas menos las que esperan en el generador
	public bool Running => _playback != null;
	public long Playhead => _playback == null ? _pushed : _pushed - (_capacity - _playback.GetFramesAvailable());

	private void CreateTunnel()
	{
		if (_tunnelFx != null || _tunnelHalfWidth < 0 || _rate <= 0)
			return;
		_tunnelFx = TunnelFx.ForTrack(_rate, _tunnelHalfWidth, _tunnelHeight);
		_mouths = new MouthRenderer(_rate);
		if (_bus != null)
			_bus.Clock = this;
		// Después de los rivales (prioridad 0): cada frame llenan antes sus envíos (4.3)
		ProcessPriority = 1;
		for (int c = 0; c < 2; c++)
		{
			_synths[c].TunnelSend = c == 0 ? _sendL : _sendR;
			_synths[c].TunnelReturn = c == 0 ? _wetL : _wetR;
		}
	}

	// u de tu nave este frame (TunnelHearing)
	public void SetTunnelInside(float inside)
	{
		for (int c = 0; c < 2; c++)
			if (_synths[c] != null)
				_synths[c].TunnelInside = inside;
	}

	// Golpe de aire al cruzar la boca de entrada (enter) o de salida, a speed m/s; semilla nueva cada vez
	public void TriggerMouth(bool enter, float speed)
	{
		_mouths?.Request(0, enter, MouthGenerator.K(speed), MouthGenerator.MouthAmp, (int)(_mouthSeeds.Next() * int.MaxValue) + 1);
	}

	// F10 (sonido-9, 6): el eco se vacía y el golpe de boca se corta, sin sonido
	public void ResetTunnel()
	{
		if (_tunnelFx == null)
			return;
		_tunnelFx.Reset();
		_bus?.Reset();
		System.Array.Clear(_wetL);
		System.Array.Clear(_wetR);
		_mouths.Cancel();
		for (int c = 0; c < 2; c++)
			_synths[c]?.StopMouth();
	}

	// Recolocación: gas, boost, bajón y frenada a 0 al momento; el aterrizaje, los golpes y el roce, sin sonido
	public void ResetDrive()
	{
		_destroyed?.Reset();
		_mouths?.Cancel();
		_landing?.Cancel();
		_hits?.CancelAll();
		_idle?.Reset();
		_spinAir?.Reset();
		_fire?.Reset();
		_wake?.Reset();
		_burst?.Stop();
		for (int c = 0; c < 2; c++)
			_synths[c]?.ResetDrive();
	}

	public override void _Ready()
	{
		Bus = SnBus;
		float rate = AudioServer.GetMixRate();
		_rate = rate;
		for (int c = 0; c < 2; c++)
		{
			var s = new EngineSynth(rate, _seed, _core, c);
			if (_recipe != null)
				s.Recipe = _recipe;
			if (_gasBrake != null)
				s.GasBrake = _gasBrake;
			_synths[c] = s;
		}
		_compressor = new BrowserCompressor(rate);
		_landing = new LandingRenderer(rate);
		_landingSeeds = new SynthRandom(_seed ^ 0x5A17);
		_hits = new CollisionRenderer(rate, 2);
		_hitSeeds = new SynthRandom(_seed ^ 0x3C41);
		_mouthSeeds = new SynthRandom(_seed ^ 0x7B23);
		_wall = new WallAirVoice(rate, _seed ^ 0x2E51);
		_spinAir = new SpinAirVoice(rate, _seed ^ 0x4F1D);
		_fire = new FireVoice(rate, _seed ^ 0x6A97);
		_wake = new WakeVoice(rate, _seed ^ 0x58B3);
		_burst = new BurstVoice(rate, _seed ^ 0x2C6D, BurstSoundBank.For(rate));
		_kerb = new KerbRumbleVoice(rate, _kerbSeed);
		_idle = new IdleVoices(rate, _seed ^ 0x1D1E, _idleProfile);
		_kerbShelfL = new LowShelf(rate);
		_kerbShelfR = new LowShelf(rate);
		for (int c = 0; c < 2; c++)
			_synths[c].WallIn = c == 0 ? _wallL : _wallR;
		CreateTunnel();
		Stream = new AudioStreamGenerator { MixRate = rate, BufferLength = BufferLength };
	}

	public override void _Process(double delta)
	{
		// Arranca en el primer frame, no en _Ready: mientras se monta la escena el búfer se vaciaría sin rellenarse
		if (_playback == null)
		{
			Play();
			_playback = GetStreamPlayback() as AudioStreamGeneratorPlayback;
			_capacity = _playback?.GetFramesAvailable() ?? 0;   // vacío: todo el búfer libre
		}
		Fill();
	}

	// Suelta ya la referencia al playback: si espera al recolector de .NET, al cerrar el juego queda como fuga
	public override void _ExitTree()
	{
		Stop();
		_playback?.Dispose();
		_playback = null;
		_landing?.Dispose();
		_landing = null;
		_hits?.Dispose();
		_hits = null;
		_mouths?.Dispose();
		_mouths = null;
		if (_bus != null && _bus.Clock == this)
			_bus.Clock = null;
	}

	// Rellena el búfer del generador con trozos enteros, solo hasta el adelanto (GeneratorLead), no entero: si no, todo lo
	// que se disparaba sonaba unos 190 ms tarde. En depuración avisa si al reproductor le faltó sonido (un corte)
	private void Fill()
	{
		if (_playback == null)
			return;
		if (OS.IsDebugBuild())
		{
			int skips = _playback.GetSkips();
			if (skips != _skips)
			{
				_skips = skips;
				GD.Print("[Audio] Engine buffer underrun (", skips, "): raise SynthAudioLead");
			}
		}
		if (_landing != null && _landing.TryTake(0, out float[] landing, out int length, out double landingVolume))
			for (int c = 0; c < 2; c++)
				_synths[c].PlayLanding(landing, length, landingVolume);
		if (_hits != null)
			for (int slot = 0; slot < 2; slot++)
				if (_hits.TryTake(slot, out float[] hit, out int hitLength, out bool wreck))
					for (int c = 0; c < 2; c++)
						_synths[c].PlayHit((HitSoundKind)slot, hit, hitLength, wreck);
		if (_mouths != null && _mouths.TryTake(0, out float[] mouth, out int mouthLength))
			for (int c = 0; c < 2; c++)
				_synths[c].PlayMouth(mouth, mouthLength);
		int available = _playback.GetFramesAvailable();
		int chunks = GeneratorLead.Chunks(_capacity, available, GeneratorLead.Frames(Lead, _rate, Chunk), Chunk);
		for (int k = 0; k < chunks; k++)
		{
			// Soplido de muros (sonido-10, 4 y 5): v y punta de tu nave, la vista ya suavizada del filtro de cabina; entra
			// repartido en cada canal con lo de fuera (cabina, graves y envío del túnel)
			EngineSynth s0 = _synths[0];
			_wall.Update(s0.SpeedRatio * s0.TopKmh, s0.TopKmh, _wallGap, _wallSide, s0.Cabin.Amount, 1, 1, s0.Recipe.Wall);
			bool wall = _wall.MixStereo(_wallL, _wallR, 0, Chunk);
			// Aire del trompo: centrado
			_spinAir.Update(_spinSpeed, _spinSide, _spinAmount, 1, s0.Recipe.SpinAirVolume);
			if (_spinAir.Mix(_spinAirMono, 0, Chunk))
			{
				for (int i = 0; i < Chunk; i++)
				{
					_wallL[i] += _spinAirMono[i];
					_wallR[i] += _spinAirMono[i];
				}
				wall = true;
			}
			// Fuego: centrado
			_fire.Update(_fireAmount, 1);
			if (_fire.Mix(_fireMono, 0, Chunk))
			{
				for (int i = 0; i < Chunk; i++)
				{
					_wallL[i] += _fireMono[i];
					_wallR[i] += _fireMono[i];
				}
				wall = true;
			}
			// Rastro y explosiones: centrados
			WakeSoundSettings ws = s0.Recipe.Wake;
			_wake.Update(_wakeIntensity, _wakeWater, _wakeWet, ws.Wake(s0.Cabin.Amount));
			if (_wake.Mix(_wakeMono, 0, Chunk))
			{
				for (int i = 0; i < Chunk; i++)
				{
					_wallL[i] += _wakeMono[i];
					_wallR[i] += _wakeMono[i];
				}
				wall = true;
			}
			if (_burst.Mix(_wakeMono, 0, Chunk, ws.Burst(s0.Cabin.Amount)))
			{
				for (int i = 0; i < Chunk; i++)
				{
					_wallL[i] += _wakeMono[i];
					_wallR[i] += _wakeMono[i];
				}
				wall = true;
			}
			// Tu nave destruida: centrado
			if (_destroyed != null && _destroyed.Mix(_destroyedMono, 0, Chunk, s0.Recipe))
			{
				for (int i = 0; i < Chunk; i++)
				{
					_wallL[i] += _destroyedMono[i];
					_wallR[i] += _destroyedMono[i];
				}
				wall = true;
			}
			// Pianos (15.2.3): como el soplido, con +4 dB · cabS de cuerpo (lowshelf a 90 Hz) por el casco
			KerbRumbleSettings ks = s0.Recipe.Kerb;
			double cabS = s0.Cabin.Amount;
			_kerb.Update(s0.SpeedRatio * s0.TopKmh, s0.TopKmh, _kerbHit, 1, KerbRumbleVoice.Volume(cabS, ks), _kerbSide * ks.Stereo, ks);
			if (_kerb.MixStereo(_kerbL, _kerbR, 0, Chunk))
			{
				double body = KerbRumbleVoice.CabinBody(cabS, ks);
				_kerbShelfL.Set(ks.CabinBodyHz, body);
				_kerbShelfR.Set(ks.CabinBodyHz, body);
				for (int i = 0; i < Chunk; i++)
				{
					_wallL[i] += (float)_kerbShelfL.Process(_kerbL[i]);
					_wallR[i] += (float)_kerbShelfR.Process(_kerbR[i]);
				}
				wall = true;
			}
			else if (!_kerb.Active)
			{
				_kerbShelfL.Clear();
				_kerbShelfR.Clear();
			}
			// Idle: centrado
			if (_idle.Mix(_idleMono, 0, Chunk, s0.Recipe.Idle))
			{
				for (int i = 0; i < Chunk; i++)
				{
					_wallL[i] += _idleMono[i];
					_wallR[i] += _idleMono[i];
				}
				wall = true;
			}
			// Meta, semáforo, parrilla y checkpoints: con lo de fuera
			if (_trackSfx != null && _trackSfx.Mix(_wallL, _wallR, Chunk))
				wall = true;
			_synths[0].WallActive = wall;
			_synths[1].WallActive = wall;
			_synths[0].Mix(_left, Chunk);
			_synths[1].Mix(_right, Chunk);
			if (_tunnelFx != null)
			{
				// Envío mono (la media de los dos canales) al efecto, más los de los rivales (Latency por detrás, ya llenos);
				// su eco vuelve en el trozo siguiente
				if (_bus != null)
				{
					_bus.Read(_pushed - TunnelSendBus.Latency, _rivalIn, Chunk);
					for (int i = 0; i < Chunk; i++)
						_fxIn[i] = 0.5f * (_sendL[i] + _sendR[i]) + _rivalIn[i];
				}
				else
					for (int i = 0; i < Chunk; i++)
						_fxIn[i] = 0.5f * (_sendL[i] + _sendR[i]);
				_tunnelFx.Mix(_fxIn, _wetL, _wetR, Chunk, _synths[0].Recipe.TunnelWet);
			}
			_compressor.Process(_left, _right, Chunk);
			for (int i = 0; i < Chunk; i++)
				_frames[i] = new Vector2(_left[i], _right[i]);
			_playback.PushBuffer(_frames);
			_pushed += Chunk;
		}
	}
}
