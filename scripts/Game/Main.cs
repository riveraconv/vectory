using System;
using Godot;
using System.Collections.Generic;
using System.Linq;
using Vectory.Audio;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Core;
using Vectory.Effects;
using Vectory.Ghost;
using Vectory.Menu;
using Vectory.Radar;
using Vectory.Records;
using Vectory.Rivals;
using Vectory.Ship;
using Vectory.UI;

namespace Vectory.Game;

// Se adjunta a un nodo raíz "Main" de tipo Node3D en una escena vacía.
// Monta WorldEnvironment (fondo oscuro + glow), una rejilla de referencia
// de fondo, el circuito (Track), el Player, la carrera (RaceSession), el HUD y la pausa,
// según el modo que haya dejado el menú en GameSession (RACE si la escena se ejecuta sola).
//
// RACE: la nave sale de una posición de parrilla aleatoria, espera al semáforo y, al terminar
// la última vuelta, se guardan los récords de RACE y se muestra la pantalla de resultados con
// RESTART RACE / BACK TO MAIN MENU. Daños acumulativos (DamageModel): los impactos medios y fuertes contra la
// barrera suben el nivel, que baja la punta y el giro, bloquea el boost, hace parpadear la nave y se ve en el HUD.
// TIME TRIAL: READY? (nave quieta), en el GO! salida lanzada antes de la meta, y vueltas libres; delta por sector y franja de fin
// de vuelta contra el récord de TIME TRIAL, que se guarda al batirlo. Nave fantasma con la vuelta récord:
// se graba cada vuelta (GhostRecorder) y, si es récord, pasa a ser el fantasma (user://ghosts/); GHOST: ON / OFF
// en la pausa (user://settings.json).
// ESC abre la pausa (PauseMenu) en cualquier momento. Las reglas de récords viven en RecordBook.
public partial class Main : Node3D
{
	// Nombres de acciones y de parámetros de shader creados una vez: con un texto, cada llamada crea un StringName
	// nuevo (con finalizador), y en cada frame eso alargaba las pausas del recolector de .NET
	private static readonly StringName SnMenuAccept = "menu_accept";
	private static readonly StringName SnMenuDown = "menu_down";
	private static readonly StringName SnMenuLeft = "menu_left";
	private static readonly StringName SnMenuRight = "menu_right";
	private static readonly StringName SnMenuUp = "menu_up";

	private const string RestartRaceId = "RESTART_RACE";
	private const string BackToMenuId = "BACK_TO_MENU";

	private static readonly MenuOption[] ResultsOptions =
	{
		new(RestartRaceId, "RESTART RACE", true),
		new(BackToMenuId, "BACK TO MAIN MENU", true)
	};

	[ExportGroup("Salida")]
	[Export] public float FirstLightDelay = 1f;   // segundos antes de la primera luz
	[Export] public float LightInterval = 1f;     // segundos entre luces
	[Export] public int LightCount = 5;           // número de luces
	[Export] public float GoDuration = 1f;        // segundos con el GO! visible
	[Export] public int StartTextFontSize = 56;   // cuenta atrás, READY? y GO! (px sobre 1280×720; RACE y TIME TRIAL)

	[ExportGroup("Resultados")]
	[Export] public float ResultsDelay = 1.5f;    // segundos desde la meta hasta la pantalla de resultados
	[Export] public float ResultsBandHeight = 440f;   // alto de la franja de resultados (px sobre 1280×720)
	[Export] public int ResultsOptionFontSize = 22;   // opciones RESTART RACE / BACK TO MAIN MENU, en fila (máximo: se reduce si no caben)
	[Export] public int ResultsShipNameFontSize = 16; // nombre de la nave, bajo la posición (px sobre 1280×720)
	[Export(PropertyHint.File, "*.tscn")] public string MainMenuScenePath = SceneChanger.MainMenuScene;

	[ExportGroup("Time Trial")]
	[Export] public float FlyingStartDistance = 150f;     // metros antes de la meta (sobre la línea central)
	[Export(PropertyHint.Range, "0,1,0.01")] public float FlyingStartSpeed = 0.6f;   // fracción de la velocidad punta (sin boost), aplicada en el GO!
	[Export] public float ReadyDuration = 5f;             // segundos con READY? antes de la salida
	[Export] public float ReadyGoDuration = 1f;           // segundos con el GO! visible
	[Export] public float DeltaVisibleTime = 2.5f;        // segundos con el delta por sector visible
	[Export] public float LapBandVisibleTime = 2.5f;      // segundos con la franja de fin de vuelta visible
	[Export] public float LapBandHeight = 120f;           // alto de la franja de fin de vuelta (px sobre 1280×720)
	[Export] public int DeltaFontSize = 44;               // tamaño del delta (px sobre 1280×720)

	[ExportGroup("Fantasma")]
	[Export] public int GhostSampleRate = GhostRecorder.DefaultSampleRate;   // muestras por segundo de la grabación

	[ExportGroup("Daños")]
	[Export] public int DamageMediumPoints = DamageSettings.DefaultMediumPoints;      // puntos por impacto medio
	[Export] public int DamageStrongPoints = DamageSettings.DefaultStrongPoints;      // puntos por impacto fuerte
	[Export] public int DamageWreckPoints = DamageSettings.DefaultWreckPoints;        // ídem si acaba en siniestro, en lugar de los del fuerte
	[Export] public int DamageLevel1Points = DamageSettings.DefaultLevel1Points;      // puntos para cada nivel
	[Export] public int DamageLevel2Points = DamageSettings.DefaultLevel2Points;
	[Export] public int DamageLevel3Points = DamageSettings.DefaultLevel3Points;
	[Export(PropertyHint.Range, "0,1,0.01")] public float DamageLevel2TopSpeed = DamageSettings.DefaultLevel2TopSpeedFactor;   // factor de la velocidad punta
	[Export(PropertyHint.Range, "0,1,0.01")] public float DamageLevel3TopSpeed = DamageSettings.DefaultLevel3TopSpeedFactor;
	[Export(PropertyHint.Range, "0,1,0.01")] public float DamageLevel3Turn = DamageSettings.DefaultLevel3TurnFactor;       // factor del giro
	[Export] public float DamageSegmentWidth = 22f;    // indicador del HUD (px sobre 1280×720)
	[Export] public float DamageSegmentHeight = 8f;
	[Export] public float DamageSegmentGap = 4f;
	[Export] public float DamageIndicatorGap = 24f;    // separación entre el indicador y las esferas de boost
	[Export] public float DamageBlinkFrequency = 2f;   // Hz del parpadeo del indicador con nivel 3
	// Golpes entre naves (spec docs/rivales-3-contacto.md, 4): puntos según el papel; el roce no suma
	[Export] public int ContactMediumRammer = ContactDamageSettings.DefaultMediumRammer;       // medio: el que embiste
	[Export] public int ContactMediumReceiver = ContactDamageSettings.DefaultMediumReceiver;   // medio: el que recibe
	[Export] public int ContactMediumMutual = ContactDamageSettings.DefaultMediumMutual;       // medio mutuo: cada uno
	[Export] public int ContactStrongRammer = ContactDamageSettings.DefaultStrongRammer;
	[Export] public int ContactStrongReceiver = ContactDamageSettings.DefaultStrongReceiver;
	[Export] public int ContactStrongMutual = ContactDamageSettings.DefaultStrongMutual;
	[Export] public int ContactWreckRammer = ContactDamageSettings.DefaultWreckRammer;         // siniestro, en lugar de los del fuerte
	[Export] public int ContactWreckReceiver = ContactDamageSettings.DefaultWreckReceiver;
	[Export] public int ContactWreckMutual = ContactDamageSettings.DefaultWreckMutual;

	// Tu nave destruida (spec docs/naves-13-destruccion.md, 2 y 8); la caída y su golpe de cámara, en el Player
	[ExportGroup("Destrucción")]
	[Export(PropertyHint.Range, "0,10,0.1")] public float DestructionMargin = DestructionSettings.DefaultMargin;             // s en nivel 3 antes de que un golpe fuerte la destruya
	[Export(PropertyHint.Range, "0,10,0.1")] public float DestructionNoticeDelay = DestructionSettings.DefaultNoticeDelay;   // s desde que se para la chatarra hasta el aviso

	[ExportGroup("Radar")]
	[Export] public float RadarRange = RadarSettings.DefaultRange;                                 // alcance (m)
	[Export] public float RadarCloseDistance = RadarSettings.DefaultCloseDistance;                 // nave pegada por debajo (m)
	[Export] public float RadarMaxHeightDifference = RadarSettings.DefaultMaxHeightDifference;     // más diferencia de altura, no sale (m)
	[Export] public float RadarSweepPeriod = RadarSettings.DefaultSweepPeriod;                     // segundos por vuelta del barrido
	[Export] public float RadarEchoFade = RadarSettings.DefaultEchoFade;                           // segundos en apagarse un eco
	[Export] public float RadarDiameter = 120f;                                                    // diámetro en el HUD (px sobre 1280×720)

	[ExportGroup("Minimapa")]
	[Export] public float MinimapWindowRadius = 450f;   // metros de circuito del centro al borde
	[Export] public float MinimapDiameter = 112f;       // diámetro en el HUD (px sobre 1280×720)
	[Export] public float MinimapGap = 32f;             // de la línea de BEST al borde de arriba del minimapa (px sobre 1280×720)

	[ExportGroup("Clasificación")]
	[Export] public float StandingsRowHeight = 22f;                                     // alto de fila del panel (px sobre 1280×720)
	[Export(PropertyHint.Range, "0,1,0.01")] public float StandingsFadeOne = 0.62f;     // opacidad de las filas a un puesto
	[Export(PropertyHint.Range, "0,1,0.01")] public float StandingsFadeTwo = 0.30f;     // y a dos
	[Export] public float IntervalRefresh = 0.25f;                                      // segundos entre refrescos de los intervalos
	[Export] public float StandingsMarkStep = TimeMarks.DefaultStep;                    // metros entre marcas de tiempo de cada nave

	[ExportGroup("Rivales")]
	[Export] public int RivalCount = 7;   // como mucho, una por marca libre de la parrilla (participantes − 1)
	[Export(PropertyHint.Range, "-15,5,0.5")] public float RivalPaceOffset = 0f;   // puntos sobre los márgenes de cada piloto (ajuste de depuración)
	[Export(PropertyHint.Range, "0.1,1,0.01")] public float RivalCooldownPace = RivalDriver.DefaultCooldownPace;   // vuelta de enfriamiento: fracción de su objetivo

	// Sonidos de la meta, el semáforo, la parrilla y los checkpoints (spec circuito-meta-salida, 9): volumen de cada uno
	// sobre el de la maqueta; × 4 (+12 dB) tras probarlos, porque con el motor no se oían
	[ExportGroup("Meta y salida (sonido)")]
	[Export(PropertyHint.Range, "0,10,0.1")] public float ArpeggioVolume = 4f;
	[Export(PropertyHint.Range, "0,10,0.1")] public float WhooshVolume = 4f;
	[Export(PropertyHint.Range, "0,10,0.1")] public float StartBeepsVolume = 4f;
	[Export(PropertyHint.Range, "0,10,0.1")] public float GridPulseVolume = 4f;
	[Export(PropertyHint.Range, "0,20,0.1")] public float TelemetryVolume = 10f;   // la maqueta la tiene mucho más baja
	// Stab de la franja de cresta (spec circuito-cresta, 5), con el mismo × 4 de partida
	[Export(PropertyHint.Range, "0,10,0.1")] public float CrestStabVolume = 4f;

	private Player _player;
	// Meta, semáforo, parrilla y checkpoints del kit (spec circuito-meta-salida): sus sonidos y lo que hay que disparar
	private TrackSfxBank _sfxBank;
	private TrackSfxPlayer _sfx;
	private readonly FinishCrossCue _finishCue = new();
	private bool _telemetryCue, _humStarted, _goBeepPlayed, _stabCue;
	private int _beepLights;
	private Track _track;
	private Vectory.Audio.TunnelHearing _tunnelHearing;   // túneles del sonido (sonido-9): u y cruces de las bocas; null sin túneles
	private const int MaxTunnelShips = 16;                // tu nave (plaza 0) y los rivales (1 + índice)
	private RaceSession _race;
	private Hud _hud;
	private PauseMenu _pause;
	private MenuModel _resultsMenu;
	private RaceAmbience _ambience;
	private ContactShadows _shadows;
	private readonly CockpitMirrorLight[] _cockpitLights = new CockpitMirrorLight[CockpitMirrorLight.Count];

	private GameMode _mode;
	private RecordStore _records;
	private RaceRecordResult _raceRecords;   // récords de RACE batidos por la carrera terminada

	private float _finishedTime;   // segundos desde que terminó la carrera
	private bool _resultsShown;

	// Barreras: destello en el punto de contacto
	private BarrierFlash _barrierFlash;
	private BarrierFlash[] _allFlashes;      // la tuya y las de los rivales, sin listas nuevas cada paso
	private KerbContact[] _kerbContacts;     // ranura 0 tu nave, 1–7 los rivales (spec circuito-suelo-pianos-barrera, 8.3)

	// Daños (solo RACE; null en TIME TRIAL)
	private DamageModel _damage;
	private DestructionRule _destruction;   // cuándo se destruye tu nave; solo en RACE
	private DestroyedMenu _destroyedMenu;

	// Sonido de los golpes de choque (spec docs/sonido-8-choques.md, 5 y 8): la puerta sin metralleta de todas las naves,
	// con el tiempo de física (no avanza en pausa)
	private readonly Vectory.Audio.CollisionSoundGate _hitGate = new();
	private double _hitClock;
	private readonly Vectory.Audio.ScrapeSoundKind[] _scrapeKinds = new Vectory.Audio.ScrapeSoundKind[16];   // roce de cada nave en este paso, por id

	// Las demás naves de la carrera (rivales y naves de prueba; el fantasma no entra) y el radar que las lee
	private readonly RaceShipList _raceShips = new();

	// Alineación de los rivales y sus naves (solo RACE; null en TIME TRIAL)
	private IReadOnlyList<RivalEntry> _lineup;
	private RivalField _rivals;
	private CollisionEffects _collisionFx;
	private RadarSweep _radar;

	// Clasificación (solo RACE; null en TIME TRIAL): el jugador es el 0 y cada rival, su número
	private const int PlayerStandingsId = 0;
	private readonly OvertakeCounter _overtakes = new();
	private bool _reportPrinted;
	private RaceStandings _standings;
	private int _playerGridPosition;
	private readonly List<StandingsShip> _standingsShips = new();
	private readonly Dictionary<int, string> _standingsNames = new();
	private readonly Dictionary<int, string> _standingsShipNames = new();
	private readonly Dictionary<int, string> _intervalTexts = new();
	private float _intervalRefreshLeft;

	// Fantasma (solo TIME TRIAL; null en RACE)
	private GhostShip _ghostShip;
	private GhostRecorder _recorder;
	private GlobalTuningMark _globalMark;   // vueltas y carrera con el bloque GLOBAL cambiado (null fuera de depuración)
	private GhostStore _ghosts;
	private SettingsStore _settings;
	private GhostRecording _ghost;   // fantasma válido del circuito (null si no hay)
	private string _trackSignature;

	public override void _Ready()
	{
		// Los ajustes de SETTINGS (ejecutada sola desde el editor, sin pasar por el menú)
		SettingsService.EnsureLoaded();

		// El fantasma graba la nave después de que se mueva en cada paso de física (Player tiene prioridad 0)
		ProcessPhysicsPriority = 1;

		// Si Track y Player ya están en la escena (así se editan sus parámetros en el
		// Inspector) se usan tal cual; si no, se crean por código.
		_track = GetNodeOrNull<Track>("Track");
		if (_track == null)
		{
			_track = new Track { Name = "Track" };
			AddChild(_track);
		}

		// Entorno de la carrera con la ambientación que ha fijado Track al montarse (spec docs/circuito-luz-ambiente.md,
		// 3 y 4): cielo, sol o luna, ambiente, niebla y exposición, antes de las sondas de reflejo y de la cuenta atrás
		_ambience = GetNodeOrNull<RaceAmbience>("RaceAmbience");
		if (_ambience == null)
		{
			_ambience = new RaceAmbience { Name = "RaceAmbience" };
			AddChild(_ambience);
		}
		// La niebla de altura cuelga de la cota más baja del trazado (spec docs/circuito-atmosfera.md, 6.1)
		WorldEnvironment world = _ambience.Build(_track.Ambience, _track.LowestSurfaceY);
		// Luces reales y haces de los postes con el PostLight y el PostBeam de la ambientación (spec docs/circuito-postes.md, 5.2)
		_ambience.SetLightPosts(_track.LightPostPool, _track.LightPosts);

		// Perfil de render del kit de circuito (solo si el circuito tiene piezas; spec docs/circuito-kit-base.md, 4.3)
		_track.ApplyRenderProfile(world.Environment, _ambience.Sun, _ambience.TunnelSunDrop);
		// Estrellas y lluvia (5.4): dentro del túnel del kit no llueve
		if (_ambience.Weather != null)
			_ambience.Weather.Tunnels = _track.KitTunnels;
		// Ciudad, anclajes y polvo (5.1 a 5.3), con el circuito montado
		_ambience.BuildScenery(_track.Ambience, _track);

		_player = GetNodeOrNull<Player>("Player");
		if (_player == null)
		{
			_player = new Player { Name = "Player" };
			AddChild(_player);
		}
		// Bloque GLOBAL del panel de ajuste, que sigue puesto de la carrera anterior: antes de colocar la nave y de la
		// salida lanzada (spec docs/circuito-amber-1-trazado.md, 4)
		if (OS.IsDebugBuild())
		{
			_player.Global = TuningLabPanel.Global;
			_globalMark = new GlobalTuningMark(TuningLabPanel.Global);
		}
		// Sol y luces de los cascos con la ambientación (tu nave y, al crearlos, los rivales)
		_ambience.SetShips(_player, null);
		// La cabina 3D con el etalonaje de la carrera (spec docs/circuito-atmosfera.md, 5.3); al cambiar de nave con el
		// panel de ajuste, la nueva (ViewChanged, más abajo)
		_ambience.SetCockpitEnvironment(_player.CockpitEnvironment);
		// Viñeta y grano de la atmósfera (spec docs/circuito-atmosfera.md, 7), en el shader de la visión túnel
		_ambience.SetScreenView(_player.TunnelView);
		LoadSettings();
		ApplySavedPaints();

		// Pausa (ESC): igual que Track y Player, se usa la de la escena si existe
		_pause = GetNodeOrNull<PauseMenu>("PauseMenu");
		if (_pause == null)
		{
			_pause = new PauseMenu { Name = "PauseMenu", MainMenuScenePath = MainMenuScenePath };
			AddChild(_pause);
		}
		// Al continuar, las teclas pulsadas durante la pausa no deben llegar a la nave
		_pause.Resumed += _player.BlockInputUntilReleased;

		// Sin circuito generado (TrackDefinition ausente o no válido; Track ya ha dado el error)
		// no hay parrilla, límites ni carrera: no se monta nada que dependa de él.
		if (!_track.IsBuilt)
		{
			GD.PushError("Main: el circuito no se ha generado; no se monta la carrera.");
			return;
		}

		_player.SetTrack(_track);
		if (_track.Tunnels.Count > 0)
		{
			_tunnelHearing = new Vectory.Audio.TunnelHearing(_track.Tunnels, MaxTunnelShips);
			_player.SetupTunnelSound(_track.TrackWidth * 0.5f, _track.TunnelApex);
		}
		_mode = GameSession.Mode;

		_records = new RecordStore(new FileRecordStorage());
		_records.Load();
		if (_records.Warning != null)
			GD.PushWarning($"Records: {_records.Warning}");
		if (!RecordBook.IsValidCircuitId(_track.CircuitId))
			GD.PushWarning($"Main: the circuit '{_track.DisplayName}' has no Id; records will not be saved.");

		int participants = _track.GridSlots;
		if (_mode == GameMode.TimeTrial)
		{
			// Salida lanzada: centrada en la pista, antes de la meta y ya en movimiento
			// Salida lanzada: quieta en su punto con READY?; en el GO! sale ya en movimiento
			_track.GetFlyingStart(FlyingStartDistance, out Vector3 startPosition, out float startYaw);
			_player.PlaceAt(startPosition, startYaw);
			_race = RaceSession.ForTimeTrial(_track, new ReadySettings
			{
				ReadyDuration = ReadyDuration,
				GoDuration = ReadyGoDuration
			});
			_race.ReadySequence.Started += () => _player.Launch(_player.MaxSpeed * FlyingStartSpeed);
			SetupGhost();
		}
		else
		{
			// Una marca de parrilla por participante. Las posiciones se reparten al azar sin repetir: la primera es la del
			// jugador y las demás, de los rivales, que salen del mismo generador (alineación: nave y pintura)
			var rng = new System.Random();
			int[] gridOrder = GridLayout.RandomOrder(participants, rng);
			_playerGridPosition = gridOrder[0];
			_lineup = RivalLineup.Build(gridOrder, rng, RivalLineup.CountFor(_mode, participants, RivalCount));
			float noseDistance = _player.Definition.Visual.NoseDistance;
			_track.GetGridStart(gridOrder[0], noseDistance, out Vector3 startPosition, out float startYaw);
			_player.PlaceAt(startPosition, startYaw);
			// La nave de la sesión: Definition no cambia aunque se use F10 en la carrera
			string shipName = ShipCatalog.Find(_player.Definition.Id)?.Name ?? "";
			_race = RaceSession.ForRace(_track, BuildStartSettings(), participants, shipName);
			_track.Elements.ShowGrid(gridOrder[0], noseDistance);
			_track.ShowGridFields(gridOrder[0], _race.StartSequence);
		}
		_player.SetRaceSession(_race);

		// Elementos del circuito: meta y checkpoints destellan al cruzarlos, el panel muestra el tiempo del sector
		// y el semáforo y la parrilla siguen la secuencia de salida (null en TIME TRIAL: semáforo apagado)
		_track.Elements.SetStartSequence(_race.StartSequence);
		_race.FinishLineCrossed += _track.Elements.FlashFinish;
		_race.CheckpointLineCrossed += _track.Elements.FlashCheckpoint;
		_race.SectorTimed += OnSectorTimed;
		// Kit de la meta y los checkpoints (spec circuito-meta-salida): destellos al cruzar, semáforo y cuenta, y sonidos
		_track.SetKitStartSequence(_race.StartSequence);
		_race.FinishLineCrossed += OnKitFinishCrossed;
		_race.CheckpointLineCrossed += OnKitCheckpointCrossed;
		_race.CrestLineCrossed += OnKitCrestCrossed;
		SetupTrackSfx();

		_barrierFlash = new BarrierFlash(_track.LapLength, _track.BarrierFlashSettings);

		_race.CheckpointPassed += OnCheckpointPassed;
		_race.LapCompleted += OnLapCompleted;
		_race.RaceFinished += OnRaceFinished;

		_hud = new Hud
		{
			Name = "Hud",
			StartTextFontSize = StartTextFontSize,
			DamageSegmentWidth = DamageSegmentWidth,
			DamageSegmentHeight = DamageSegmentHeight,
			DamageSegmentGap = DamageSegmentGap,
			DamageIndicatorGap = DamageIndicatorGap,
			DamageBlinkFrequency = DamageBlinkFrequency,
			RadarDiameter = RadarDiameter,
			MinimapDiameter = MinimapDiameter,
			MinimapGap = MinimapGap,
			StandingsRowHeight = StandingsRowHeight,
			StandingsFadeOne = StandingsFadeOne,
			StandingsFadeTwo = StandingsFadeTwo
		};
		AddChild(_hud);
		_hud.ResultsOptionChosen += ExecuteResultsOption;

		_radar = new RadarSweep(new RadarSettings
		{
			Range = RadarRange,
			CloseDistance = RadarCloseDistance,
			MaxHeightDifference = RadarMaxHeightDifference,
			SweepPeriod = RadarSweepPeriod,
			EchoFade = RadarEchoFade
		});
		_hud.SetRadar(_radar);
		var minimapPath = new MinimapPath(_track.Frame, _track.TrackWidth);
		_hud.SetMinimap(minimapPath, MinimapWindowRadius, _raceShips.Ships);
		_player.SetCockpitRadar(_radar, minimapPath, MinimapWindowRadius, _raceShips.Ships);

		// Velocidad, boost, daño, radar y minimapa: en pantalla o en la cabina, según la cámara y la nave
		ApplyViewRules();
		_player.ViewChanged += _ => ApplyViewRules();
		_player.ViewChanged += _ => _ambience.SetCockpitEnvironment(_player.CockpitEnvironment);

		if (_mode == GameMode.TimeTrial)
		{
			_hud.SetTimeTrialHeader(_track.DisplayName);
			TimeTrialView view = _hud.TimeTrial;
			view.DeltaVisibleTime = DeltaVisibleTime;
			view.LapBandVisibleTime = LapBandVisibleTime;
			view.LapBandHeight = LapBandHeight;
			view.DeltaFontSize = DeltaFontSize;
		}
		else
		{
			// F10 en la carrera anterior pudo dejar alguno, y ese ya no se precalentaría
			DestroyedHull.ForgetModels();
			SetupDamage();
		}

		// Rivales (solo RACE): en su marca, en el radar y en el minimapa
		if (_lineup != null && _lineup.Count > 0)
		{
			_rivals = new RivalField { Name = "Rivals" };
			AddChild(_rivals);
			_rivals.Setup(_lineup, _track, _player, _race, _raceShips, BuildRivalContext(), RivalPaceOffset / 100f, RivalCooldownPace,
				BuildContactDamageSettings());
			_rivals.ShipDestroyed += OnRivalDestroyed;
			// Desde aquí, el ajuste en vivo de la ambientación también llega a sus cascos
			_ambience.SetShips(_player, _rivals);
		}
		if (_mode == GameMode.Race)
			SetupStandings();

		_shadows = new ContactShadows { Name = "ContactShadows" };
		AddChild(_shadows);
		_shadows.Setup(_track, _track.Ambience?.IsNight ?? true, 1 + (_rivals?.Ships.Count ?? 0));

		int rivalCount = _rivals == null ? 0 : _rivals.Ships.Count;
		bool night = _track.Ambience?.IsNight ?? true;
		_player.Headlights.Night = night;
		for (int ri = 0; ri < rivalCount; ri++)
			_rivals.Ships[ri].Headlights.Night = night;
		for (int ri = 0; ri < rivalCount; ri++)
			WatchRivalForKit(_rivals.Ships[ri].Car);
		_allFlashes = new BarrierFlash[1 + rivalCount];
		_allFlashes[0] = _barrierFlash;
		for (int ri = 0; ri < rivalCount; ri++)
			_allFlashes[1 + ri] = _rivals.Ships[ri].Car.Flash;
		_kerbContacts = new KerbContact[TrackKitUniforms.MaxShips];
		KerbContactSettings kerbSettings = _track.KerbContactSettings;
		for (int i = 0; i < _kerbContacts.Length; i++)
			_kerbContacts[i] = new KerbContact(kerbSettings);

		// Chispas, destellos y humo de los choques (spec docs/efectos-1-choques.md); en la escena, para afinarlos
		_collisionFx = GetNodeOrNull<CollisionEffects>("CollisionEffects");
		if (_collisionFx == null)
		{
			_collisionFx = new CollisionEffects { Name = "CollisionEffects" };
			AddChild(_collisionFx);
		}
		_collisionFx.Setup(_track);
		if (_damage != null)
		{
			_collisionFx.PrepareDestroyed(_player.Id);
			for (int ri = 0; ri < rivalCount; ri++)
				_collisionFx.PrepareDestroyed(_rivals.Ships[ri].Car.Id);
			DestroyedHull.ForgetModels();
		}
		// El primer golpe fuerte daba un tirón: todo lo suyo se compilaba en su frame
		JitWarmup.PrepareAllInBackground(typeof(List<Spark>), typeof(List<SmokePuff>), typeof(List<ShipContactEvent>),
			typeof(List<Vectory.Radar.RadarWarning>), typeof(Dictionary<int, float>), typeof(Dictionary<int, System.Numerics.Vector3>),
			typeof(Dictionary<StringName, Transform3D>), typeof(CrashEvent?), typeof(CrashImpulse?), typeof(Span<System.Numerics.Vector2>),
			typeof(ReadOnlySpan<System.Numerics.Vector2>));

		// Vapor de las bocas de sustentación de todas las naves (spec docs/naves-7-idle.md, 5.4)
		var vapor = new VaporView { Name = "Vapor" };
		vapor.Setup(_track, _player, _rivals, _collisionFx.Clouds);
		AddChild(vapor);

		// Agua o polvo que levantan todas las naves (spec docs/naves-10-rastro.md)
		var wake = new WakeView { Name = "Wake" };
		wake.Setup(_track, _player, _rivals, _collisionFx.Puff, _collisionFx.Fx.Sparks);
		AddChild(wake);

		// Panel de ajuste para pruebas: no existe en una exportación de release
		if (OS.IsDebugBuild())
		{
			var tuningPanel = new TuningLabPanel { Name = "TuningLabPanel", Player = _player, Rivals = _rivals, Ambience = _ambience, Bursts = wake.Bursts };
			AddChild(tuningPanel);
			AddChild(new HullShapeView { Name = "HullShapeView", Player = _player, Rivals = _rivals });
			AddChild(new AutopilotToggle { Name = "AutopilotToggle", Player = _player });
			AddChild(new BurstZoneView { Name = "BurstZoneView", Track = _track, Zones = wake.Bursts.Zones });
			AddChild(new BurstTrigger { Name = "BurstTrigger", Wake = wake });
			AddChild(new CrashTrigger { Name = "CrashTrigger", Player = _player });
			AddChild(new SevereDamageTrigger { Name = "SevereDamageTrigger", Force = ForceSevereDamage, ForceDestruction = ForceDestruction,
				ForceRivalDestruction = () => _rivals != null && _rivals.ForceDestruction(_player.GlobalPosition) });
			AddChild(new DebugOrbitCamera { Name = "DebugOrbitCamera", Player = _player });

			var testShips = new TestShips { Name = "TestShips" };
			AddChild(testShips);
			testShips.Setup(_raceShips, _player, _track);
			testShips.CountChanged += tuningPanel.SetTestShipCount;
			tuningPanel.SetTestShipCount(testShips.Count);
		}
	}

	private void ApplyViewRules()
	{
		if (_player.Destroyed)
			return;   // el HUD se está yendo: al salir de la cabina no aparece nada
		CockpitViewRules rules = _player.ViewRules;
		_hud.SetDriveHudVisible(rules.ScreenDriveHud);
		_hud.SetRadarVisible(rules.ScreenRadar);
	}

	public override void _Process(double delta)
	{
		// HUD: velocidad, boost, semáforo y estado de la carrera (no hay si el circuito no se generó)
		if (_race != null)
		{
			_hud.SetSpeed(_player.Speed, _player.BoostedTopSpeed);
			_hud.SetBoostCharges(_player.BoostCharges, _player.BoostMaxCharges, _player.BoostCooldownActive, _player.BoostBlocked);
			_hud.SetSlipstream(_player.Slipstream.Strength);
			_hud.SetReadySequence(_race.ReadySequence);
			UpdateLapInfo();
			UpdateStandings((float)delta);
			UpdateGhost();
			UpdateTrackSfx();
			UpdateKitShips();
			UpdateContactShadows();
			UpdateCockpitLights();
			_ambience.Weather?.SetPlayer(_player.PlanVelocity, _player.TrackDistance, _player.HasTrackDistance);
			_radar.Update((float)delta, ToNumerics(_player.GlobalPosition), _player.PlanForward, _raceShips.Ships);
			var self = new System.Numerics.Vector2(_player.GlobalPosition.X, _player.GlobalPosition.Z);
			_hud.SetMinimapPose(self, _player.PlanForward);
			_player.SetCockpitMinimapPose(self, _player.PlanForward);
			_pause.RaceFinished = _race.State is RaceState.Finished or RaceState.Destroyed;
			UpdateDestroyedNotice();
			UpdateResults((float)delta);
			// Si una opción de los resultados ha cambiado de escena, esta ya no está en el árbol
			if (!IsInsideTree())
				return;
		}
	}

	// Contacto con los pianos de cada nave en este paso (spec docs/circuito-suelo-pianos-barrera.md, 8.3): solo visual.
	// Tu nave vibra (cámara y casco); los rivales, su casco; las juntas de luz las enciende el kit con UpdateKitShips
	private void UpdateKerbContacts(float dt)
	{
		if (_kerbContacts == null)
			return;
		TrackVisualSurface kerbs = _track.VisualSurface;
		KerbContact me = _kerbContacts[0];
		if (_player.HasTrackDistance && !_player.Destroyed)
			me.Update(kerbs, _player.TrackDistance, _player.TrackLateral, _player.IsAirborne, dt);
		else
			me.Update(kerbs, 0f, 0f, true, dt);
		_player.SetKerbHit(me.Hit, _track.KerbShakeAmplitude, me.Side == KitSide.Left ? -1 : 1);

		int rivals = _rivals == null ? 0 : System.Math.Min(_rivals.Ships.Count, _kerbContacts.Length - 1);
		for (int ri = 0; ri < rivals; ri++)
		{
			RivalShip ship = _rivals.Ships[ri];
			ShipPhysics physics = ship.Car.Physics;
			KerbContact k = _kerbContacts[1 + ri];
			if (physics.HasSurface && !ship.Car.Destroyed)
				k.Update(kerbs, physics.Surface.Frame.Distance, physics.Surface.Lateral, physics.Vertical.Airborne, dt);
			else
				k.Update(kerbs, 0f, 0f, true, dt);
			ship.SetKerbHit(k.Hit, _track.KerbShakeAmplitude);
		}
	}

	// Las naves para las piezas del kit (spec docs/circuito-kit-base.md, 4.2 y 4.4): tu nave en la ranura 0 y los rivales
	// en 1–7, con su s, su lateral, su velocidad y su contacto con el piano. Sin piezas en el circuito, nada
	private float KerbHit(int slot) => _kerbContacts != null && slot < _kerbContacts.Length ? _kerbContacts[slot].Hit : 0f;

	private void UpdateKitShips()
	{
		if (!_track.HasKitPieces)
			return;
		_player.SetHullSunFactor(_track.TunnelSunFactor);
		_rivals?.SetHullSunFactor(_track.TunnelSunFactor);
		if (_player.HasTrackDistance)
			_track.SetKitShip(0, _player.TrackDistance, _player.TrackLateral, _player.Speed, true, KerbHit(0));
		else
			_track.ClearKitShip(0);
		int rivals = _rivals == null ? 0 : System.Math.Min(_rivals.Ships.Count, TrackKitUniforms.MaxShips - 1);
		for (int ri = 0; ri < rivals; ri++)
		{
			RivalCar car = _rivals.Ships[ri].Car;
			if (car.Physics.HasSurface)
				_track.SetKitShip(1 + ri, car.Physics.Surface.Frame.Distance, car.Physics.Surface.Lateral, car.Dynamics.RealSpeed, false,
					KerbHit(1 + ri));
			else
				_track.ClearKitShip(1 + ri);
		}
	}

	// Las luces de la pista en la cabina 3D (spec docs/circuito-luz-naves.md, 5), solo con ella a la vista
	private void UpdateCockpitLights()
	{
		if (!_track.HasKitPieces || _player.View != CameraView.Cockpit || !_player.HasTrackDistance)
			return;
		_track.FillCockpitLights(_cockpitLights, _player.TrackDistance);
		_player.SetCockpitTrackLights(_cockpitLights);
	}

	// Sombra de contacto de cada nave (spec docs/circuito-luz-naves.md, 4). En cabina, la tuya no se dibuja
	private void UpdateContactShadows()
	{
		if (_shadows == null)
			return;
		_shadows.SetShip(0, _player.Hull, _player.Physics.Surface, _player.Physics.HasSurface && _player.View != CameraView.Cockpit);
		int rivals = _rivals?.Ships.Count ?? 0;
		for (int ri = 0; ri < rivals; ri++)
		{
			RivalShip ship = _rivals.Ships[ri];
			ShipPhysics physics = ship.Car.Physics;
			_shadows.SetShip(1 + ri, ship.Hull, physics.Surface, physics.HasSurface && ship.Visible);
		}
	}

	// Después de mover la nave: barreras (destello y sacudida) y, en TIME TRIAL,
	// muestras de la vuelta en curso para el fantasma
	public override void _PhysicsProcess(double delta)
	{
		if (_race == null)
			return;

		if (_damage != null)
			_destruction.Step(_damage.Level, _race.State == RaceState.Running, (float)delta);

		// Rivales y choques entre naves (solo RACE), antes de la barrera del jugador: un empujón contra ella también cuenta
		if (_rivals != null)
		{
			_rivals.StepPhysics(_race.State != RaceState.PreStart, (float)delta);
			UpdatePlayerShipContacts();
		}

		UpdateBarrierContact((float)delta);
		UpdateKerbContacts((float)delta);
		UpdateCollisionEffects((float)delta);
		UpdateCollisionSounds(delta);
		UpdateTunnelSounds();
		UpdateWallSounds();
		UpdateSpinSounds();
		UpdateFireSounds();

		if (_recorder != null && _recorder.IsRecording && _race.State == RaceState.Running)
			SampleGhost();
	}

	// Efectos de los choques de este paso (solo visual): contra la barrera, el jugador y los rivales; entre naves, los
	// contactos del paso (solo RACE); los aterrizajes de todas; y el humo de daños de todas (solo RACE tiene daño). Luz y temblor de la cabina con los tuyos.
	private void UpdateCollisionEffects(float delta)
	{
		if (_collisionFx == null)
			return;
		_player.FeelBarrier(_player.LastBarrierTouch);
		// Rozaduras del casco: solo RACE, como el daño (spec docs/efectos-5-danos-casco.md)
		bool wear = _damage != null;
		if (wear)
			_player.WearBarrier(_player.LastBarrierTouch, delta);
		_collisionFx.SetReference(_player.PlanVelocity);
		_collisionFx.CrashLight = _player.Physics.UseCrash ? _player.CrashLight : 0f;
		_collisionFx.BarrierContact(_player.Id, _player.LastBarrierTouch, _player.PlanForward, _player.PlanVelocity,
			_player.Physics.Spin.Spinning, delta);
		Vector3 p = _player.GlobalPosition;
		_collisionFx.SpinShip(_player.Id, _player.Physics, new System.Numerics.Vector3(p.X, p.Y, p.Z), _player.CollisionHalfWidth, delta);
		_collisionFx.DriftShip(_player.Id, _player.Drifting, _player.IsAirborne, _player.SlipAngle,
			new System.Numerics.Vector3(p.X, p.Y, p.Z), _player.PlanForward, _player.PlanVelocity, _player.HullTransform,
			_player.CollisionHalfWidth, _player.DriftContact, delta);
		LandingSettings landing = _player.LandingThresholds;
		if (_player.JustLanded)
			_collisionFx.Landing(_player.LandingSpeed, landing, _player.HullTransform, _player.PlanVelocity, _player.ExteriorProfile);
		System.Numerics.Vector2 pv = _player.PlanVelocity;
		if (_player.Destroyed)
			_collisionFx.DestroyedShip(_player.Id, _player.Wreckage, _player.DestroyedFire, _player.HullTransform, _player.ExteriorProfile, true,
				_player.View != CameraView.Cockpit, delta);
		else
			_collisionFx.DamageShip(_player.Id, _damage?.Level ?? 0, _player.HullTransform,
				new System.Numerics.Vector3(pv.X, _player.VerticalSpeed, pv.Y), _player.ExteriorProfile,
				_player.Physics, true, _player.View != CameraView.Cockpit, delta);
		_collisionFx.LightSparks(_player.ShipView, new System.Numerics.Vector3(pv.X, _player.VerticalSpeed, pv.Y));
		if (_rivals != null)
		{
			for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			{
				RivalShip ship = _rivals.Ships[ri];
				RivalCar car = ship.Car;
				_collisionFx.BarrierContact(car.Id, car.LastTouch, car.Dynamics.Forward, car.Dynamics.Velocity,
					car.Physics.Spin.Spinning, delta);
				_collisionFx.SpinShip(car.Id, car.Physics, car.Position, car.Ship.Visual.CollisionHalfWidth, delta);
				if (wear)
					ship.WearBarrier(car.LastTouch, delta);
				// Los rivales no derrapan nunca (su piloto no pulsa la tecla); si un día lo hacen, ya dejan marcas
				_collisionFx.DriftShip(car.Id, car.Dynamics.Drifting, car.Physics.Vertical.Airborne, car.Dynamics.SlipAngle,
					car.Position, car.Dynamics.Forward, car.Dynamics.Velocity, ship.HullTransform,
					car.Ship.Visual.CollisionHalfWidth, car.Ship.Visual.DriftContact, delta);
				if (car.Physics.Vertical.Landed)
					_collisionFx.Landing(car.Physics.Vertical.LandingSpeed, landing, ship.HullTransform, car.Dynamics.Velocity,
						car.Ship.Visual);
				System.Numerics.Vector2 rv = car.Dynamics.Velocity;
				if (car.Destroyed)
					_collisionFx.DestroyedShip(car.Id, car.Wreckage, ship.DestroyedFire, ship.HullTransform, car.Ship.Visual, false, true, delta);
				else
					_collisionFx.DamageShip(car.Id, car.Damage.Level, ship.HullTransform,
						new System.Numerics.Vector3(rv.X, car.Physics.Vertical.VerticalSpeed, rv.Y), car.Ship.Visual,
						car.Physics, false, true, delta);
				_collisionFx.LightSparks(ship.ShipView, new System.Numerics.Vector3(rv.X, car.Physics.Vertical.VerticalSpeed, rv.Y));
			}
			for (int ci = 0; ci < _rivals.Contacts.Events.Count; ci++)
			{
				ShipContactEvent e = _rivals.Contacts.Events[ci];
				_collisionFx.ShipContact(e, ContactVelocity(e), delta);
				if (e.A == _player.Id || e.B == _player.Id)
					_player.FeelShip(e.Point, e.Level, e.IsNewImpact, e.Graze, e.Facing);
				if (wear)
				{
					WearShip(e.A, e);
					WearShip(e.B, e);
				}
			}
		}
		_player.StepCrashFeel(delta);
	}

	// Túneles (spec docs/sonido-9-tuneles.md, 3 y 5): u de dentro y cruces de las bocas de cada nave, cada paso: la tuya en la
	// plaza 0 y cada rival en la suya (1 + su índice).
	// También los faros en automático, que se encienden dentro (spec docs/luces-faros.md, 3).
	private void UpdateTunnelSounds()
	{
		if (_tunnelHearing == null)
			return;
		Vectory.Audio.TunnelCrossing crossing = _tunnelHearing.Update(0, _player.TrackDistance, _player.HasTrackDistance,
			out float inside);
		_player.TunnelSound(inside, crossing);
		_player.Headlights.Tunnel = inside;
		if (_rivals == null)
			return;
		int count = System.Math.Min(_rivals.Ships.Count, MaxTunnelShips - 1);
		for (int ri = 0; ri < count; ri++)
		{
			RivalShip ship = _rivals.Ships[ri];
			RivalCar car = ship.Car;
			int slot = ri + 1;
			crossing = _tunnelHearing.Update(slot, car.TrackDistance, car.Physics.HasSurface, out inside);
			ship.TunnelSound(inside, crossing);
			ship.Headlights.Tunnel = inside;
		}
	}

	// Soplido de muros (spec docs/sonido-10-muros.md, 3 y 6): metros entre el casco de cada nave, con su rumbo, y la barrera más cercana
	// (la real, BarrierOffset; decisión del usuario), cada paso; en tu nave, también su lado. En el aire, lejos (no suena)
	private void UpdateWallSounds()
	{
		float gap = _player.Physics.WallDistance(_player.CollisionHalfWidth, out int side);
		_player.WallSound(gap, side);
		if (_rivals == null)
			return;
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
		{
			RivalShip ship = _rivals.Ships[ri];
			ship.WallSound(ship.Car.Physics.WallDistance(ship.Car.Ship.Visual.CollisionHalfWidth, out _));
		}
	}

	private const int SpinAirRivals = 3;

	// Aire del trompo de este paso (spec docs/naves-12-choques.md, 10.2): el tuyo y el de los rivales más cercanos
	private void UpdateSpinSounds()
	{
		_player.SpinAirSound();
		if (_rivals == null)
			return;
		Vector3 g = _player.GlobalPosition;
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
		{
			float mine = PlanDistanceSquared(_rivals.Ships[ri].Car.Position, g);
			int nearer = 0;
			for (int o = 0; o < _rivals.Ships.Count; o++)
			{
				if (_rivals.Ships[o].Car.Destroyed)
					continue;   // la chatarra no sopla
				float other = PlanDistanceSquared(_rivals.Ships[o].Car.Position, g);
				if (other < mine || (other == mine && o < ri))
					nearer++;
			}
			_rivals.Ships[ri].SpinAirSound(nearer < SpinAirRivals);
		}
	}

	// Fuego de las naves en nivel 3 (spec docs/naves-13-destruccion.md, 9): el tuyo y el de los rivales más cercanos
	private void UpdateFireSounds()
	{
		if (_collisionFx == null)
			return;
		_player.FireSound(_collisionFx.FireSound(_player.Id));
		if (_rivals == null)
			return;
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
		{
			int id = _rivals.Ships[ri].Car.Id;
			_rivals.Ships[ri].FireSound(_collisionFx.FireSound(id), _collisionFx.IsWreckHeard(id));
		}
	}

	private static float PlanDistanceSquared(System.Numerics.Vector3 p, Vector3 to) =>
		(p.X - to.X) * (p.X - to.X) + (p.Z - to.Z) * (p.Z - to.Z);

	// Golpes de choque y roce de este paso (spec docs/sonido-8-choques.md): los golpes de todas las naves pasan por la puerta
	// sin metralleta (contra la barrera, y entre naves solo en RACE) y suenan en la nave que diga, la tuya o un rival (etapa
	// 3). Solo los golpes que cuentan (la espera de 0,3 s); sin contacto entre naves (F9 CONTACT, atravesables) no hay
	// avisos. Lo de un rival a más de 400 m de tu nave ni se pasa a la puerta: no suena (6)
	private void UpdateCollisionSounds(double delta)
	{
		_hitClock += delta;
		Vectory.Audio.CollisionSoundGate gate = _hitGate;
		gate.HitCooldown = _player.SynthHitSoundCooldown;
		gate.MaxVoices = _player.SynthMaxHitVoices;
		gate.PlayerId = _player.Id;
		gate.ScrapeHold = _player.SynthScrapeHold;
		double t = _hitClock;

		BarrierTouch touch = _player.LastBarrierTouch;
		if (touch.Contact && Vectory.Audio.CollisionSoundGate.TryLevel(touch.IsNewImpact, touch.Level, out var level))
			ApplyHit(gate.Barrier(_player.Id, level, t, 0), touch.IsWreck);
		if (_rivals != null)
		{
			for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			{
				RivalCar car = _rivals.Ships[ri].Car;
				BarrierTouch rt = car.LastTouch;
				if (rt.Contact && Vectory.Audio.CollisionSoundGate.TryLevel(rt.IsNewImpact, rt.Level, out var rl))
				{
					double d = DistanceToPlayer(car.Id);
					if (d <= Vectory.Audio.RivalEngineSynth.SilenceDistance)
						ApplyHit(gate.Barrier(car.Id, rl, t, d), rt.IsWreck);
				}
			}
			for (int ci = 0; ci < _rivals.Contacts.Events.Count; ci++)
			{
				ShipContactEvent e = _rivals.Contacts.Events[ci];
				if (!Vectory.Audio.CollisionSoundGate.TryLevel(e.IsNewImpact, e.Level, out var el))
					continue;
				double dA = DistanceToPlayer(e.A), dB = DistanceToPlayer(e.B);
				if (dA > Vectory.Audio.RivalEngineSynth.SilenceDistance && dB > Vectory.Audio.RivalEngineSynth.SilenceDistance)
					continue;
				int rammer = e.RoleA == ContactRole.Rammer ? e.A : e.RoleB == ContactRole.Rammer ? e.B : -1;
				ApplyHit(gate.Ships(e.A, e.B, rammer, el, t, dA, dB), e.WreckA || e.WreckB);
			}
		}
		UpdateScrapes(gate, touch, t);
	}

	// Roce continuo de todas las naves (spec docs/sonido-8-choques.md, 4.3 y 5.4): cualquier paso en contacto con la barrera
	// que no sea un golpe que cuenta, o un roce con otra nave (de lado o por detrás); si roza la barrera y una nave a la vez,
	// manda la barrera. Un roce entre dos naves suena una vez, como los golpes (5.3): en tu nave si está en la pareja; si no,
	// en la de menor identificador. Un golpe suena encima del roce, que sigue. Un rival a más de 400 m no roza
	private void UpdateScrapes(Vectory.Audio.CollisionSoundGate gate, in BarrierTouch touch, double t)
	{
		Vectory.Audio.ScrapeSoundKind[] kinds = _scrapeKinds;
		System.Array.Clear(kinds);
		if (touch.Contact && !touch.IsNewImpact)
			SetScrape(_player.Id, Vectory.Audio.ScrapeSoundKind.Barrier);
		if (_rivals != null)
		{
			for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			{
				RivalCar car = _rivals.Ships[ri].Car;
				if (car.LastTouch.Contact && !car.LastTouch.IsNewImpact)
					SetScrape(car.Id, Vectory.Audio.ScrapeSoundKind.Barrier);
			}
			for (int ci = 0; ci < _rivals.Contacts.Events.Count; ci++)
			{
				ShipContactEvent e = _rivals.Contacts.Events[ci];
				if (e.IsNewImpact)
					continue;
				var kind = e.Graze == GrazeKind.Side ? Vectory.Audio.ScrapeSoundKind.Side
					: e.Graze == GrazeKind.Rear ? Vectory.Audio.ScrapeSoundKind.Rear : Vectory.Audio.ScrapeSoundKind.None;
				if (kind == Vectory.Audio.ScrapeSoundKind.None)
					continue;
				int id = e.A == _player.Id || e.B == _player.Id ? _player.Id : System.Math.Min(e.A, e.B);
				SetScrape(id, kind);
			}
		}

		ScrapeShip(gate, _player.Id, t);
		if (_rivals != null)
			for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			{
				int id = _rivals.Ships[ri].Car.Id;
				if (id >= 0 && id < kinds.Length && kinds[id] != Vectory.Audio.ScrapeSoundKind.None
					&& DistanceToPlayer(id) > Vectory.Audio.RivalEngineSynth.SilenceDistance)
					kinds[id] = Vectory.Audio.ScrapeSoundKind.None;
				ScrapeShip(gate, id, t);
			}
	}

	// El roce de la nave id en este paso, si no tiene ya uno (la barrera va primero)
	private void SetScrape(int id, Vectory.Audio.ScrapeSoundKind kind)
	{
		if (id >= 0 && id < _scrapeKinds.Length && _scrapeKinds[id] == Vectory.Audio.ScrapeSoundKind.None)
			_scrapeKinds[id] = kind;
	}

	private void ScrapeShip(Vectory.Audio.CollisionSoundGate gate, int id, double t)
	{
		if (id < 0 || id >= _scrapeKinds.Length)
			return;
		Vectory.Audio.ScrapeSoundKind kind = _scrapeKinds[id];
		Vectory.Audio.ScrapeAction action = gate.Scrape(id, kind, t);
		if (action == Vectory.Audio.ScrapeAction.None)
			return;
		if (action == Vectory.Audio.ScrapeAction.Stop)
			kind = gate.ScrapeKind(id);
		if (id == _player.Id)
			_player.ScrapeSound(action, kind);
		else
			RivalById(id)?.ScrapeSound(action, kind);
	}

	// Lo que decide la puerta: cortes (fundido de 5 ms) y el golpe, en tu nave o en el rival que toque
	private void ApplyHit(in Vectory.Audio.HitSoundDecision d, bool wreck)
	{
		if (d.CutShip >= 0)
			CutHit(d.CutShip, d.CutKind);
		if (d.CutShip2 >= 0)
			CutHit(d.CutShip2, d.CutKind2);
		if (!d.Play)
			return;
		if (d.Ship == _player.Id)
			_player.PlayHitSound(d.Kind, d.Level, wreck);
		else
			RivalById(d.Ship)?.PlayHitSound(d.Kind, d.Level, wreck);
	}

	private void CutHit(int ship, Vectory.Audio.HitSoundKind kind)
	{
		if (ship == _player.Id)
			_player.CutHitSound(kind);
		else
			RivalById(ship)?.CutHitSound(kind);
	}

	private RivalShip RivalById(int id)
	{
		if (_rivals == null)
			return null;
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			if (_rivals.Ships[ri].Car.Id == id)
				return _rivals.Ships[ri];
		return null;
	}

	// Distancia en planta de una nave a la tuya (para el tope de golpes a la vez y el corte de 400 m)
	private double DistanceToPlayer(int id)
	{
		if (id == _player.Id)
			return 0;
		Vector3 g = _player.GlobalPosition;
		var p = new System.Numerics.Vector2(g.X, g.Z);
		RivalShip ship = RivalById(id);
		if (ship == null)
			return double.MaxValue;
		System.Numerics.Vector3 c = ship.Car.Position;
		return System.Numerics.Vector2.Distance(p, new System.Numerics.Vector2(c.X, c.Z));
	}

	// Las rozaduras de un contacto entre naves, en la nave id
	private void WearShip(int id, in ShipContactEvent e)
	{
		if (id == _player.Id)
		{
			_player.WearShip(e.Point, e.Level, e.IsNewImpact, (float)GetPhysicsProcessDeltaTime());
			return;
		}
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			if (_rivals.Ships[ri].Car.Id == id)
				_rivals.Ships[ri].WearShip(e.Point, e.Level, e.IsNewImpact, (float)GetPhysicsProcessDeltaTime());
	}

	// La velocidad que heredan los efectos de un contacto entre naves: la del que embiste, o la media
	private System.Numerics.Vector2 ContactVelocity(in ShipContactEvent e)
	{
		System.Numerics.Vector2 a = PlanVelocityOf(e.A);
		System.Numerics.Vector2 b = PlanVelocityOf(e.B);
		if (e.IsNewImpact && e.RoleA == ContactRole.Rammer)
			return a;
		if (e.IsNewImpact && e.RoleB == ContactRole.Rammer)
			return b;
		return (a + b) * 0.5f;
	}

	private System.Numerics.Vector2 PlanVelocityOf(int id)
	{
		if (id == _player.Id)
			return _player.PlanVelocity;
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			if (_rivals.Ships[ri].Car.Id == id)
				return _rivals.Ships[ri].Car.Dynamics.Velocity;
		return System.Numerics.Vector2.Zero;
	}

	// Contacto de la nave con la barrera en este paso: destello en el lado tocado y sacudida en los
	// impactos medios y fuertes
	private void UpdateBarrierContact(float delta)
	{
		BarrierTouch touch = _player.LastBarrierTouch;

		_barrierFlash.Update(delta);
		if (touch.Contact)
		{
			if (touch.IsNewImpact)
			{
				_barrierFlash.Impact(touch.Side, touch.AxisDistance, touch.Level);
				_player.ShakeFromHit(touch.Level, touch.OnHull);
				// Daños: solo cuentan los impactos en carrera (ni en la previa ni con la carrera terminada)
				if (_race.State == RaceState.Running && !DestroyedBy(touch.Level))
					_damage?.AddImpact(touch.Level, touch.IsWreck);
			}
			else
			{
				_barrierFlash.Graze(touch.Side, touch.AxisDistance);
			}
		}
		// El del jugador y los de los rivales
		_track.SetBarrierFlashes(_allFlashes, _allFlashes.Length, _player.Physics.UseCrash);
	}

	// Golpes del jugador con otras naves en este paso: sacudida como con la barrera (medio y fuerte) y daño según su papel
	// (solo en carrera)
	private void UpdatePlayerShipContacts()
	{
		for (int ci = 0; ci < _rivals.Contacts.Events.Count; ci++)
		{
			ShipContactEvent e = _rivals.Contacts.Events[ci];
			if (!e.IsNewImpact || (e.A != _player.Id && e.B != _player.Id))
				continue;
			bool first = e.A == _player.Id;
			ContactRole role = first ? e.RoleA : e.RoleB;
			_player.ShakeFromHit(e.Level, true);
			if (_race.State == RaceState.Running && !DestroyedBy(e.Level))
				_damage?.AddPoints(_rivals.ContactPoints(role, e.Level, first ? e.WreckA : e.WreckB));
		}
	}

	// La pantalla de resultados aparece ResultsDelay segundos después de cruzar la meta, con
	// RESTART RACE (seleccionada) y BACK TO MAIN MENU. Con la pausa abierta no se llega aquí
	// (Main está congelado), así que la lista de resultados no responde.
	private void UpdateResults(float delta)
	{
		if (_race.State != RaceState.Finished)
			return;

		if (!_resultsShown)
		{
			_finishedTime += delta;
			if (_finishedTime < ResultsDelay)
				return;

			_resultsMenu = new MenuModel(ResultsOptions);
			// La posición sale de la clasificación final (la misma del panel); sin ella, la del propio tracker
			RaceResult result = _race.Tracker.Result?.WithClassification(_standings?.Final, PlayerStandingsId);
			_hud.ShowResults(result, _resultsMenu, ResultsBandHeight, ResultsOptionFontSize, ResultsShipNameFontSize,
				_raceRecords.NewTotalTime, _raceRecords.NewBestLap);
			_resultsShown = true;
			return;   // el Enter de este frame no elige todavía
		}

		// Opciones en fila: también ← →
		if (Input.IsActionJustPressed(SnMenuDown) || Input.IsActionJustPressed(SnMenuRight))
		{
			_resultsMenu.MoveNext();
			_hud.RefreshResultsOptions();
		}
		else if (Input.IsActionJustPressed(SnMenuUp) || Input.IsActionJustPressed(SnMenuLeft))
		{
			_resultsMenu.MovePrevious();
			_hud.RefreshResultsOptions();
		}
		else if (Input.IsActionJustPressed(SnMenuAccept))
		{
			ExecuteResultsOption(_resultsMenu.Confirm());
		}
	}

	private void ExecuteResultsOption(string id)
	{
		switch (id)
		{
			case RestartRaceId:
				SceneChanger.Reload(this);
				break;
			case BackToMenuId:
				SceneChanger.ChangeTo(this, MainMenuScenePath);
				break;
		}
	}

	// Bloque de vuelta del HUD según el modo:
	// RACE: LAP 2/3, tiempo de vuelta y mejor vuelta de esta carrera.
	// TIME TRIAL: OUT LAP hasta cruzar la meta, luego LAP N; BEST es el récord de TIME TRIAL del circuito.
	private void UpdateLapInfo()
	{
		RaceTracker tracker = _race.Tracker;

		float lapFraction = CockpitInstruments.LapFraction(_player.TrackDistance, _track.LapLength);

		if (_mode == GameMode.TimeTrial)
		{
			bool outLap = tracker == null || tracker.State == RaceState.PreStart;
			string lapText = outLap ? "OUT LAP" : $"LAP {tracker.CurrentLap}";
			_hud.SetLapInfo(lapText, outLap ? 0 : tracker.CurrentLapTime, TimeTrialRecord()?.LapTime);
			_player.SetCockpitLap(lapText, lapFraction);
			_track.SetKitPlayer(Math.Max(1, tracker?.CurrentLap ?? 1), 0, 0, tracker?.LastLapTime, TimeTrialRecord()?.LapTime,
				outLap ? 0 : tracker.CurrentLapTime, TrackLapRecord());
			return;
		}

		if (tracker == null)
			return;

		// Antes de arrancar CurrentLap vale 0; se muestra como vuelta 1
		int lap = Math.Max(1, tracker.CurrentLap);
		string text = tracker.HasLapLimit ? $"LAP {lap}/{tracker.TotalLaps}" : $"LAP {lap}";
		_hud.SetLapInfo(text, tracker.CurrentLapTime, tracker.BestLapTime);
		_player.SetCockpitLap(text, lapFraction);
		_track.SetKitPlayer(lap, tracker.HasLapLimit ? tracker.TotalLaps : 0, _player.Destroyed ? 0 : PlayerPosition(), tracker.LastLapTime,
			tracker.BestLapTime, tracker.State == RaceState.PreStart ? 0 : tracker.CurrentLapTime, TrackLapRecord());
	}

	private TimeTrialRecord TimeTrialRecord() => _records.Book.GetTimeTrial(_track.CircuitId);

	// Récord de vuelta de la pista (el de los pórticos): la mejor vuelta guardada, de TIME TRIAL o de RACE
	private double? TrackLapRecord()
	{
		double? tt = TimeTrialRecord()?.LapTime;
		double? race = _records.Book.GetRace(_track.CircuitId)?.BestLap?.Time;
		if (tt.HasValue && race.HasValue)
			return Math.Min(tt.Value, race.Value);
		return tt ?? race;
	}

	// Posición del jugador en la clasificación (1..N; 0 sin clasificación). Con un for: va cada frame
	private int PlayerPosition()
	{
		if (_standings == null)
			return 0;
		IReadOnlyList<int> order = _standings.Order;
		for (int i = 0; i < order.Count; i++)
		{
			if (order[i] == PlayerStandingsId)
				return i + 1;
		}
		return 0;
	}

	// Clasificación de RACE (spec docs/rivales-2-clasificacion.md, 3): el jugador y los rivales; ni las naves de prueba
	// ni el fantasma
	private void SetupStandings()
	{
		// En RACE sin final (EndlessRace) nadie llega a la meta y las vueltas de la clasificación no se usan
		_standings = new RaceStandings(_track.CheckpointDistances, _track.LapLength, PlayerStandingsId, StandingsMarkStep,
			RaceSession.RaceLaps);
		_standings.FinalChanged += OnFinalClassificationChanged;
		_standingsNames[PlayerStandingsId] = PilotCatalog.PlayerName;
		// La nave de la sesión, como en los resultados (F10 no la cambia)
		_standingsShipNames[PlayerStandingsId] = ShipCatalog.Find(_player.Definition.Id)?.Name ?? "";
		if (_rivals != null)
		{
			for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			{
				RivalShip ship = _rivals.Ships[ri];
				_standingsNames[ship.Car.Entry.Number] = ship.Car.Entry.Pilot.Nickname;
				_standingsShipNames[ship.Car.Entry.Number] = ShipCatalog.Find(ship.Car.Ship.Id)?.Name ?? ship.Car.Ship.Id;
			}
		}
		UpdateStandings(0f);
	}

	// Cada frame: el orden cambia al momento; los intervalos, cada IntervalRefresh s, para que no tiemblen
	private void UpdateStandings(float delta)
	{
		if (_standings == null)
			return;

		_standingsShips.Clear();
		RaceTracker tracker = _race.Tracker;
		if (tracker != null)
			_standingsShips.Add(ToStandings(PlayerStandingsId, _playerGridPosition, tracker, _player.TrackDistance));
		if (_rivals != null)
		{
			for (int ri = 0; ri < _rivals.Ships.Count; ri++)
			{
				RivalShip ship = _rivals.Ships[ri];
				RivalCar car = ship.Car;
				_standingsShips.Add(ToStandings(car.Entry.Number, car.Entry.GridPosition, car.Tracker, car.TrackDistance));
			}
		}
		_standings.Update(_standingsShips);
		_overtakes.Update(_standings.Order, IsRacing);
		PrintReportWhenAllFinished();

		_intervalRefreshLeft -= delta;
		if (_intervalRefreshLeft <= 0f || _intervalTexts.Count == 0)
		{
			_intervalRefreshLeft = IntervalRefresh;
			foreach (int id in _standings.Order)
			{
				if (id != PlayerStandingsId)
					_intervalTexts[id] = StandingsFormat.Interval(_standings.IntervalOf(id));
			}
		}

		if (_player.Destroyed)
			return;   // el panel se va con el HUD tal como estaba
		StandingsRow?[] rows = StandingsFormat.Slots(_standings.Order, PlayerStandingsId,
			id => _standingsNames.TryGetValue(id, out string name) ? name : "",
			id => _intervalTexts.TryGetValue(id, out string text) ? text : StandingsFormat.NoData);
		_hud.SetStandings(rows, _standings.Count);
	}

	// Corriendo de verdad (para los adelantamientos): ni en la previa ni terminada
	// Con bucles for sobre las naves: un foreach sobre la lista crea un enumerador en cada vuelta, y esto va en cada frame
	private bool IsRacing(int id)
	{
		if (id == PlayerStandingsId)
			return _race.Tracker?.State == RaceState.Running;
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
		{
			RivalShip ship = _rivals.Ships[ri];
			if (ship.Car.Entry.Number == id)
				return ship.Car.Phase == RivalPhase.Running;
		}
		return false;
	}

	// Informe de carrera (spec docs/rivales-4-personalidades.md, 8) en la consola, una vez, cuando han terminado todos
	// los rivales o están destruidos; el puesto es el de la clasificación en ese momento
	private void PrintReportWhenAllFinished()
	{
		if (_reportPrinted || _rivals == null || _rivals.Ships.Count == 0)
			return;
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
		{
			RivalShip ship = _rivals.Ships[ri];
			if (ship.Car.Phase is not (RivalPhase.Finished or RivalPhase.Destroyed))
				return;
		}
		_reportPrinted = true;

		var rows = new List<RaceReportRow>();
		IReadOnlyList<int> order = _standings.Order;
		int PositionOf(int id)
		{
			for (int i = 0; i < order.Count; i++)
			{
				if (order[i] == id)
					return i + 1;
			}
			return order.Count + 1;
		}
		rows.Add(new RaceReportRow(_player.Destroyed ? null : PositionOf(PlayerStandingsId), PilotCatalog.PlayerName, "—",
			_standingsShipNames.GetValueOrDefault(PlayerStandingsId, ""), _overtakes.Made(PlayerStandingsId),
			_overtakes.Suffered(PlayerStandingsId), null, null, null, _damage?.Points ?? 0, _damage?.Level ?? 0, null, null, null, null));
		for (int ri = 0; ri < _rivals.Ships.Count; ri++)
		{
			RivalShip ship = _rivals.Ships[ri];
			RivalCar car = ship.Car;
			int id = car.Entry.Number;
			PilotErrors errors = car.Driver.Errors;
			rows.Add(new RaceReportRow(car.Destroyed ? null : PositionOf(id), car.Entry.Pilot.Nickname, PilotProfiles.ScreenName(car.Entry.Pilot.Profile),
				_standingsShipNames.GetValueOrDefault(id, ""), _overtakes.Made(id), _overtakes.Suffered(id), car.Rams, car.Received,
				car.Mutual, car.Damage.Points, car.Damage.Level, car.Driver.Boosts, errors.LateBrakings, errors.WideExits, errors.BadStarts));
		}
		GD.Print(RaceReport.Text(rows));
	}

	private StandingsShip ToStandings(int id, int grid, RaceTracker tracker, float trackDistance) =>
		new(id, grid, tracker.CurrentLap, tracker.NextCheckpointIndex, trackDistance,
			tracker.State == RaceState.Running, tracker.State == RaceState.Finished, tracker.TotalTime,
			tracker.LastLapTime, tracker.BestLapTime, _standingsNames.GetValueOrDefault(id, ""), _standingsShipNames.GetValueOrDefault(id, ""),
			tracker.State == RaceState.Destroyed);

	// Clasificación final (spec docs/rivales-2-clasificacion.md, 4): en la consola al fijarla con tu llegada y con cada
	// llegada de un rival, que pasa de estimado a real. Hasta la etapa 3 los resultados solo enseñan la posición.
	private void OnFinalClassificationChanged(RaceClassification final, int movedId)
	{
		if (movedId >= 0)
		{
			GD.Print($"[Race] {_standingsNames.GetValueOrDefault(movedId, movedId.ToString())} finished in position "
				+ $"{final.PositionOf(movedId)}, not where it was at your arrival");
		}
		var text = new System.Text.StringBuilder();
		text.Append($"[Race] Classification ({final.EstimatedCount} estimated):");
		foreach (ClassificationRow row in final.Rows)
		{
			string best = row.BestLapTime is double lap ? TimeFormat.Format(lap) : NoTimeText;
			if (row.IsOut)
			{
				text.Append($"\n  {row.Position}  {row.Name,-8}{row.ShipName,-7}{StandingsFormat.OutText}  best {best}");
				continue;
			}
			string gap = row.Position == 1 ? "" : $"  +{TimeFormat.Format(final.GapToLeader(row.Position))}";
			text.Append('\n');
			text.Append($"  {row.Position}  {row.Name,-8}{row.ShipName,-7}{TimeFormat.Format(row.TotalTime)}"
				+ $"{(row.IsEstimated ? " EST" : "    ")}{gap}  best {best}");
		}
		GD.Print(text.ToString());
	}

	private const string NoTimeText = "--:--.---";

	// ---------- Meta, semáforo, parrilla y checkpoints del kit (spec circuito-meta-salida, etapa 4) ----------

	// Tu nave cruza la meta: soplo (3.6); el destello naranja y el arpegio, solo si completa vuelta (OnLapCompleted)
	private void OnKitFinishCrossed()
	{
		_finishCue.LineCrossed();
	}

	// Tu nave cruza una franja de cresta (spec circuito-cresta, 4.4 y 5): destello, onda desde tu lateral y stab
	private void OnKitCrestCrossed(int band)
	{
		_track.CrossKitCrest(band, _player.TrackLateral);
		_stabCue = true;
	}

	// Tu nave cruza un pórtico: destello (6.3) y telemetría (6.5)
	private void OnKitCheckpointCrossed(int index)
	{
		_track.FlashKitCheckpoint(index);
		_telemetryCue = true;
	}

	// Un rival: ánimo y destello de la meta al completar vuelta (no al salir de la parrilla), destello del pórtico al
	// cruzarlo y su paso por el cartel central al cerrar sector; sin sonido. Una vez al montar
	private void WatchRivalForKit(RivalCar car)
	{
		string nickname = car.Entry.Pilot.Nickname;
		car.Tracker.LapCompleted += (_, _, _) => _track.CheerKitFinish();
		car.CheckpointCrossed += (_, index) => _track.FlashKitCheckpoint(index);
		car.CrestCrossed += (c, band) => _track.CrossKitCrest(band, c.Physics.Surface.Lateral);
		car.Tracker.SectorCompleted += (_, sector, time, _) =>
		{
			if (sector < _track.CheckpointIndices.Count)
				_track.ShowKitCheckpointPass(sector, false, nickname, sector, time, car.Tracker.LastSectorPreviousBest);
		};
	}

	// Los sonidos se calculan en su hilo al montar la carrera; suenan con lo de fuera de tu nave
	private void SetupTrackSfx()
	{
		var volumes = new TrackSfxVolumes
		{
			Arpeggio = ArpeggioVolume,
			Whoosh = WhooshVolume,
			Beeps = StartBeepsVolume,
			Pulse = GridPulseVolume,
			Telemetry = TelemetryVolume,
			Stab = CrestStabVolume
		};
		StartSequence seq = _race.StartSequence;
		double rate = AudioServer.GetMixRate();
		_sfxBank = new TrackSfxBank(rate, volumes, seq != null, seq?.GoTime ?? 0, System.Random.Shared.Next());
		_sfx = new TrackSfxPlayer(rate);
		_player.SetTrackSfx(_sfx);
	}

	// Cada frame: lo que toca disparar (cruces de este frame, luces que se encienden, GO)
	private void UpdateTrackSfx()
	{
		if (_sfx == null)
			return;
		_finishCue.Take(out bool whoosh, out bool arpeggio);
		if (whoosh && _sfxBank.TryGet(TrackSfxKind.Whoosh, out TrackSfxSound w))
			_sfx.Play(w);
		if (arpeggio && _sfxBank.TryGet(TrackSfxKind.Arpeggio, out TrackSfxSound a))
			_sfx.Play(a, whoosh ? FinishCrossCue.ArpeggioDelay : 0);
		if (_telemetryCue && _sfxBank.TryGet(TrackSfxKind.Telemetry, out TrackSfxSound t))
			_sfx.Play(t);
		_telemetryCue = false;
		if (_stabCue && _sfxBank.TryGet(TrackSfxKind.Stab, out TrackSfxSound stab))
			_sfx.Play(stab);
		_stabCue = false;
		StartSequence seq = _race?.StartSequence;
		if (seq == null)
			return;
		// El pulso, desde que te colocas (si aún no está calculado, empieza por donde vaya la previa)
		if (!_humStarted && !seq.HasStarted && _sfxBank.TryGet(TrackSfxKind.GridHum, out TrackSfxSound hum))
		{
			_sfx.Play(hum, 0, seq.Elapsed);
			_humStarted = true;
		}
		if (seq.LightsOn > _beepLights && _sfxBank.TryGet(TrackSfxKind.LightBeep, out TrackSfxSound beep))
			_sfx.Play(beep);
		_beepLights = seq.LightsOn;
		if (seq.HasStarted && !_goBeepPlayed)
		{
			_goBeepPlayed = true;
			if (_sfxBank.TryGet(TrackSfxKind.GoBeep, out TrackSfxSound go))
				_sfx.Play(go);
		}
	}

	public override void _ExitTree()
	{
		_sfxBank?.Dispose();
		_sfxBank = null;
	}

	// Sector cerrado: tiempo y diferencia con el mejor anterior de la nave, en el panel del checkpoint (si el sector
	// termina en uno; el último termina en la meta) y en el HUD
	private void OnSectorTimed(int sector, double time, double? previousBest)
	{
		SectorTimeText text = SectorTimeText.Build(sector, time, previousBest);
		if (sector < _track.CheckpointIndices.Count)
		{
			_track.Elements.ShowCheckpointTime(sector, text);
			_track.ShowKitCheckpointPass(sector, true, null, sector, time, previousBest);
		}
		_hud.ShowSectorTime(text);
	}

	// TIME TRIAL: delta del checkpoint contra el tiempo de paso del récord (si hay récord con
	// tiempos de paso válidos para los checkpoints actuales)
	private void OnCheckpointPassed(int index, double lapTime)
	{
		if (_mode != GameMode.TimeTrial)
			return;

		TimeTrialRecord record = TimeTrialRecord();
		if (record == null || !record.SplitsMatch(_track.CheckpointIndices.Count))
			return;

		double delta = DeltaFormat.Delta(lapTime, record.Splits[index]);
		_hud.TimeTrial.ShowSectorDelta(index + 1, DeltaFormat.Format(delta), DeltaFormat.IsBetter(delta));
	}

	// TIME TRIAL: al completar una vuelta se compara con el récord, se guarda si lo bate
	// y se muestra la franja de fin de vuelta
	private void OnLapCompleted(int lap, double lapTime, IReadOnlyList<double> splits)
	{
		_finishCue.LapCompleted();
		_track.FlashKitFinishPlayer();
		if (_mode != GameMode.TimeTrial)
			return;

		bool globalTuned = _globalMark != null && _globalMark.CloseLap(_player.HasGlobalAdvantage);
		GhostRecording lapGhost = _recorder.Finish(lapTime, ToNumerics(_player.GlobalPosition), ToNumerics(_player.ShipRotation));

		if (!RecordBook.IsValidCircuitId(_track.CircuitId))
		{
			_hud.TimeTrial.ShowLapBand(new LapBandContent(lap, lapTime, "LAP COMPLETE", LapBandTitleStyle.Record,
				"RECORDS OFF  ·  CIRCUIT HAS NO ID"));
			return;
		}

		// Con el piloto automático, esta carrera no guarda récord ni fantasma
		if (_player.AutopilotUsed)
		{
			_hud.TimeTrial.ShowLapBand(new LapBandContent(lap, lapTime, "LAP COMPLETE", LapBandTitleStyle.Record,
				"RECORDS OFF  ·  AUTOPILOT"));
			return;
		}

		// Con el bloque GLOBAL fuera de TODAY en algún momento de la vuelta, tampoco
		if (globalTuned)
		{
			_hud.TimeTrial.ShowLapBand(new LapBandContent(lap, lapTime, "LAP COMPLETE", LapBandTitleStyle.Record,
				"RECORDS OFF  ·  GLOBAL TUNING"));
			return;
		}

		TimeTrialLapResult result = _records.Book.SubmitTimeTrialLap(_track.CircuitId, lapTime, splits, DateTime.Now, TuningLabPanel.DrivenShipId(GameSession.ShipDesignId));
		LapBandContent content;
		if (result.IsNewRecord)
		{
			string detail = result.PreviousLapTime.HasValue
				? $"{DeltaFormat.Format(lapTime - result.PreviousLapTime.Value)}  ·  PREVIOUS {TimeFormat.Format(result.PreviousLapTime.Value)}"
				: "FIRST RECORD";
			content = new LapBandContent(lap, lapTime, "NEW RECORD", LapBandTitleStyle.Record, detail);
			SaveRecords();
			SaveGhost(lapGhost);
		}
		else
		{
			content = ComparedLapBand(lap, lapTime, result.PreviousLapTime ?? lapTime);
		}

		_hud.TimeTrial.ShowLapBand(content);
	}

	// Franja de una vuelta que no es récord nuevo: su delta contra el mejor tiempo
	private static LapBandContent ComparedLapBand(int lap, double lapTime, double best)
	{
		double delta = DeltaFormat.Delta(lapTime, best);
		return new LapBandContent(lap, lapTime, DeltaFormat.Format(delta),
			DeltaFormat.IsBetter(delta) ? LapBandTitleStyle.Better : LapBandTitleStyle.Worse,
			$"BEST {TimeFormat.Format(best)}");
	}

	// RACE terminada: tiempo total y mejor vuelta contra los récords de RACE (una carrera
	// abandonada desde la pausa no llega aquí y no guarda nada)
	private void OnRaceFinished(RaceResult result)
	{
		if (_mode != GameMode.Race || result == null)
			return;

		_damage?.Stop();
		_player.Passable.Finished = true;

		// Con el piloto automático, esta carrera no guarda récords
		if (_player.AutopilotUsed)
			return;

		// Con el bloque GLOBAL fuera de TODAY en algún momento de la carrera, tampoco
		if (_globalMark != null && _globalMark.RaceMarked)
		{
			GD.Print("[Race] Records off: global tuning");
			return;
		}

		_raceRecords =_records.Book.SubmitRace(_track.CircuitId, result.TotalTime, result.BestLapTime, DateTime.Now, TuningLabPanel.DrivenShipId(GameSession.ShipDesignId));
		if (_raceRecords.NewTotalTime || _raceRecords.NewBestLap)
			SaveRecords();
	}

	// ---------------------------------------------------------------
	// Daños (RACE)
	// ---------------------------------------------------------------

	// Cada carrera empieza sin daño (RESTART recarga la escena y crea un modelo nuevo)
	private void SetupDamage()
	{
		_damage = new DamageModel(BuildDamageSettings());
		_damage.LevelChanged += OnDamageLevelChanged;
		_hud.ShowDamageIndicator();
		_player.CockpitDamageEnabled = true;

		// La nave destruida (spec docs/naves-13-destruccion.md): todo listo desde aquí, para que el golpe no dé un tirón
		DestructionSettings destruction = DestructionSettings.Default;
		destruction.Margin = DestructionMargin;
		_destruction = new DestructionRule(destruction);
		_player.PrepareDestruction(_track);
		_destroyedMenu = new DestroyedMenu(ResultsOptions) { Name = "DestroyedMenu", Delay = DestructionNoticeDelay };
		_destroyedMenu.Chosen += ExecuteResultsOption;
		AddChild(_destroyedMenu);
		JitWarmup.Prepare(typeof(DestroyedNotice));
		JitWarmup.Prepare(typeof(Main), nameof(DestroyPlayer), nameof(UpdateDestroyedNotice));
		JitWarmup.Prepare(typeof(RaceSession), nameof(RaceSession.Destroy));
		JitWarmup.Prepare(typeof(RaceTracker), nameof(RaceTracker.Destroy));
		JitWarmup.Prepare(typeof(DamageModel), nameof(DamageModel.Stop));
		JitWarmup.Prepare(typeof(Hud), nameof(Hud.FadeOut));
		JitWarmup.Prepare(typeof(ShipContactSolver), nameof(ShipContactSolver.ClearWreck));
	}

	private const float DestroyedHudFade = 0.3f;   // s

	// Un rival destruido (spec docs/naves-13-destruccion.md, 17.4): su OUT, en el panel al momento
	private void OnRivalDestroyed(RivalShip ship) => _intervalRefreshLeft = 0f;

	// Un golpe tuyo que cuenta, en carrera: true si con él la nave queda destruida, y entonces no suma puntos
	private bool DestroyedBy(ImpactLevel level)
	{
		if (_destruction == null || !_destruction.Hit(level, true, _race.State == RaceState.Running))
			return false;
		DestroyPlayer(false);
		return true;
	}

	// Tu carrera acaba aquí: sin puesto, resultados ni récords, y los rivales siguen y te atraviesan (Player.CanCollide)
	private void DestroyPlayer(bool simulated)
	{
		_hud.FadeOut(DestroyedHudFade);
		_player.Destroy(simulated);
		_rivals?.Contacts.ClearWreck(_player.Id);
		_damage.Stop();
		_race.Destroy();
	}

	// SHIP DESTROYED, cuando la chatarra lleva un momento parada
	private void UpdateDestroyedNotice()
	{
		if (_destroyedMenu == null || !_player.Destroyed)
			return;
		_destroyedMenu.StoppedTime = _player.DestroyedStoppedTime;
		_player.DestroyedNoticeShown = _destroyedMenu.Shown;
		_pause.Blocked = _destroyedMenu.Shown;
	}

	// Depuración (F2): los puntos que faltan para el nivel 3, por el camino de un golpe de verdad
	private bool ForceSevereDamage()
	{
		if (_damage == null || _race.State != RaceState.Running || _damage.Level >= DamageModel.MaxLevel)
			return false;
		_damage.AddPoints(DamageLevel3Points - _damage.Points);
		return true;
	}

	// Depuración (Mayúsculas + F2): destruye tu nave, esté o no en nivel 3, con un golpe contra el muro más cercano
	private bool ForceDestruction()
	{
		if (_destruction == null || _destruction.Destroyed)
			return false;
		bool racing = _race.State == RaceState.Running;
		if (racing)
			ForceSevereDamage();   // la chatarra arde
		if (!_destruction.Force(racing))
			return false;
		DestroyPlayer(true);
		return true;
	}

	// Reglas del daño del grupo Daños: las del jugador y las de los rivales
	private DamageSettings BuildDamageSettings()
	{
		return new DamageSettings
		{
			MediumPoints = DamageMediumPoints,
			StrongPoints = DamageStrongPoints,
			WreckPoints = DamageWreckPoints,
			Level1Points = DamageLevel1Points,
			Level2Points = DamageLevel2Points,
			Level3Points = DamageLevel3Points,
			Level2TopSpeedFactor = DamageLevel2TopSpeed,
			Level3TopSpeedFactor = DamageLevel3TopSpeed,
			Level3TurnFactor = DamageLevel3Turn
		};
	}

	// Lo que comparten los rivales: el circuito y las mismas reglas que el jugador (física, daño y destello)
	private ContactDamageSettings BuildContactDamageSettings()
	{
		return new ContactDamageSettings
		{
			MediumRammer = ContactMediumRammer,
			MediumReceiver = ContactMediumReceiver,
			MediumMutual = ContactMediumMutual,
			StrongRammer = ContactStrongRammer,
			StrongReceiver = ContactStrongReceiver,
			StrongMutual = ContactStrongMutual,
			WreckRammer = ContactWreckRammer,
			WreckReceiver = ContactWreckReceiver,
			WreckMutual = ContactWreckMutual
		};
	}

	private RivalRaceContext BuildRivalContext()
	{
		return new RivalRaceContext
		{
			Frame = _track.Frame,
			TrackWidth = _track.TrackWidth,
			BarrierOffset = _track.BarrierOffset,
			LapLength = _track.LapLength,
			CheckpointIndices = _track.CheckpointIndices,
			CrestBandIndices = _track.CrestBandIndices,
			Laps = RaceSession.LapsFor(_track.Definition),
			Grid = _track.GridSettings,
			Hover = Track.ShipHover,
			Physics = _player.BuildPhysicsSettings(),
			Damage = BuildDamageSettings(),
			Destruction = BuildRivalDestruction(),
			Flash = _track.BarrierFlashSettings,
			StepTime = 1f / Engine.PhysicsTicksPerSecond,
			Difficulty = GameSession.Difficulty
		};
	}

	// Los rivales se destruyen con los mismos ajustes que tu nave
	private DestructionSettings BuildRivalDestruction()
	{
		DestructionSettings settings = DestructionSettings.Default;
		settings.Margin = DestructionMargin;
		settings.Tumble = _player.DestructionTumble;
		return settings;
	}

	// Reparte el nivel nuevo: factores y boost a la nave, parpadeo de sus aristas e indicador del HUD
	private void OnDamageLevelChanged(int level)
	{
		_player.TopSpeedFactor = _damage.TopSpeedFactor;
		_player.TurnRateFactor = _damage.TurnFactor;
		_player.BoostAllowed = _damage.BoostAllowed;
		_player.SetFlickerLevel(level);
		_hud.SetDamageLevel(level);
		GD.Print($"[Race] Damage level {level} ({_damage.Points} points)");
	}

	// ---------------------------------------------------------------
	// Ajustes y pintura
	// ---------------------------------------------------------------

	private void LoadSettings()
	{
		_settings = new SettingsStore(new FileRecordStorage(SettingsStore.DefaultPath));
		_settings.Load();
		if (_settings.Warning != null)
			GD.PushWarning($"Settings: {_settings.Warning}");
	}

	// Pintura guardada de cada nave (spec docs/selector-pinturas.md, 3.3): la de la nave elegida se ve al momento y la
	// de las demás queda puesta para cuando F10 cambie a ellas
	private void ApplySavedPaints()
	{
		foreach (ShipDefinition definition in ShipDefinitions.All)
		{
			if (HullPaints.StyleOf(definition.Id) is not HullStyle style || _settings.Settings.PaintFor(definition.Id) is not PaintChoice choice)
				continue;
			_player.SetHullPaint(style, HullPaints.IndexOf(style, choice));
		}
	}

	// ---------------------------------------------------------------
	// Fantasma (TIME TRIAL)
	// ---------------------------------------------------------------

	// Ajustes, grabador, nave fantasma y fantasma guardado del circuito (si sigue siendo válido)
	private void SetupGhost()
	{
		_ghosts = new GhostStore(new FileGhostStorage());
		_recorder = new GhostRecorder(Math.Max(1, GhostSampleRate));
		_trackSignature = _track.Signature;

		GhostRecording saved = _ghosts.Load(_track.CircuitId);
		if (_ghosts.Warning != null)
			GD.PushWarning($"Ghost: {_ghosts.Warning}");
		if (saved != null)
		{
			if (GhostValidity.IsValid(saved, _track.CircuitId, _track.CheckpointIndices.Count, _trackSignature, TimeTrialRecord()?.LapTime))
				_ghost = saved;
			else
				GD.Print("[Ghost] The saved ghost does not match this circuit or its record; no ghost until a new record.");
		}

		// Igual que Track y Player, se usa el de la escena si existe (así se ajusta en el Inspector)
		_ghostShip = GetNodeOrNull<GhostShip>("GhostShip");
		if (_ghostShip == null)
		{
			_ghostShip = new GhostShip { Name = "GhostShip" };
			AddChild(_ghostShip);
		}
		if (_ghost != null)
			ShowGhostShipHull();

		_pause.EnableGhostOption(_settings.Settings.GhostEnabled, () => _ghost != null);
		_pause.GhostToggled += OnGhostToggled;
		_race.LapStarted += OnLapStarted;
	}

	// Cada vuelta se graba desde cero, aunque el fantasma esté en OFF
	private void OnLapStarted(int lap)
	{
		_recorder.Begin();
		SampleGhost();
	}

	private void SampleGhost()
	{
		_recorder.Sample(_race.Tracker.CurrentLapTime, ToNumerics(_player.GlobalPosition), ToNumerics(_player.ShipRotation));
	}

	// Vuelta récord: su grabación pasa a ser el fantasma del circuito y se guarda ya
	private void SaveGhost(GhostRecording lapGhost)
	{
		if (lapGhost == null)
			return;

		_ghost = lapGhost with
		{
			CircuitId = _track.CircuitId,
			TrackSignature = _trackSignature,
			CheckpointCount = _track.CheckpointIndices.Count,
			ShipDesignId = TuningLabPanel.DrivenShipId(GameSession.ShipDesignId)
		};
		ShowGhostShipHull();
		if (_ghosts.Save(_ghost))
			GD.Print($"[Ghost] New ghost saved ({_ghost.Samples.Count} samples)");
		else
			GD.PushWarning($"Ghost: {_ghosts.Warning}");
	}

	// El casco del fantasma es el de la nave con la que se hizo la vuelta, no el de la que corre ahora
	private void ShowGhostShipHull()
	{
		_ghostShip.SetShip(_ghost.Ship(message => GD.PushWarning(message)));
	}

	private void OnGhostToggled(bool enabled)
	{
		_settings.Settings.GhostEnabled = enabled;
		if (!_settings.Save())
			GD.PushWarning($"Settings: {_settings.Warning}");
	}

	// El fantasma se ve con el ajuste en ON, con fantasma válido y durante una vuelta cronometrada;
	// su pose sale del tiempo de vuelta actual (así sigue sincronizado tras la pausa)
	private void UpdateGhost()
	{
		if (_ghostShip == null)
			return;

		RaceTracker tracker = _race.Tracker;
		if (!_settings.Settings.GhostEnabled || _ghost == null || tracker == null || tracker.State != RaceState.Running)
		{
			_ghostShip.HideGhost();
			return;
		}

		_ghostShip.ShowAt(_ghost, tracker.CurrentLapTime, _player.GlobalPosition);
	}

	private static System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);

	private static System.Numerics.Quaternion ToNumerics(Quaternion q) => new(q.X, q.Y, q.Z, q.W);

	private void SaveRecords()
	{
		if (!_records.Save())
			GD.PushWarning($"Records: {_records.Warning}");
	}

	private StartSettings BuildStartSettings()
	{
		return new StartSettings
		{
			FirstLightDelay = FirstLightDelay,
			LightInterval = LightInterval,
			LightCount = LightCount,
			GoDuration = GoDuration
		};
	}
}
