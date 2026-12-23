using Godot;
using System.Collections.Generic;
using Vectory.Core;
using Vectory.Game;
using Vectory.Ghost;
using NVec3 = System.Numerics.Vector3;

namespace Vectory.Circuit;

// Circuito cerrado de VECTORY, generado por código.
// El trazado sale de un TrackDefinition (archivo .tres por circuito): puntos de control
// medidos sobre la imagen del circuito (en píxeles), que se convierten a metros,
// se suavizan con una spline cerrada y se dibujan en estilo wireframe de neón: bordes, carriles,
// línea central y transversales cada 10 m en el suelo, y las barreras. Meta, checkpoints, semáforo, parrilla,
// avisos de curva y señales de cresta (spec docs/elementos-circuito.md) los monta TrackElements, un hijo
// de este nodo, con los parámetros de abajo.
// Pista 3D (spec docs/pista-3d.md): con las claves de altura y peralte del TrackDefinition, todo se construye
// sobre el marco local de la pista (TrackFrame: adelante, arriba y lado), así que sube, baja y se ladea con ella.
public partial class Track : Node3D
{
	// Nombres de acciones y de parámetros de shader creados una vez: con un texto, cada llamada crea un StringName
	// nuevo (con finalizador), y en cada frame eso alargaba las pausas del recolector de .NET
	private static readonly StringName SnCrestBeat = "crest_beat";
	private static readonly StringName SnFlashColor = "flash_color";
	private static readonly StringName SnFlashGlow = "flash_glow";
	private static readonly StringName SnLapLength = "lap_length";
	private static readonly StringName SnLeftFlash = "left_flash";
	private static readonly StringName SnRightFlash = "right_flash";

	// Circuito que se usa si no se asigna ninguno en el Inspector
	// Circuito por defecto: el primero de la lista de circuitos
	private static string DefaultDefinitionPath => CircuitCatalog.Default;

	// ---- Circuito ----
	[Export] public TrackDefinition Definition;

	// ---- Ajustes comunes a todos los circuitos ----
	[Export] public float TrackY = DefaultTrackY; // altura de la pista (la nave flota 2 m por encima)

	[ExportGroup("Suelo")]
	[Export] public float RungSpacing = 10f;      // separación de las transversales, sobre el eje
	[Export(PropertyHint.Range, "0,1,0.01")] public float RungOpacity = 0.65f;
	[Export] public float LaneDashLength = 5f;    // trazos de los carriles discontinuos
	[Export] public float LaneDashPeriod = 10f;   // un trazo cada tantos metros, sobre el eje
	[Export(PropertyHint.Range, "0,1,0.01")] public float LaneOpacity = 0.85f;   // carriles y línea central

	[ExportGroup("Meta")]
	[Export] public float FinishHeight = 12f;         // altura de los medios hexágonos
	[Export] public float FinishSpacing = 4f;         // separación entre los dos arcos, sobre el eje
	[Export] public float FinishClearance = 2f;       // holgura de los pilares por fuera del borde de la pista
	[Export] public float FinishFlashDuration = 0.6f; // segundos del destello al cruzar
	[Export] public float FinishCheerTime = 2.5f;     // segundos con el ánimo holográfico de un rival a la vista
	[Export(PropertyHint.Range, "0,1,0.05")] public float PlayerFinishFlashStrength = 0.35f; // tu destello naranja, suave

	[ExportGroup("Checkpoints")]
	[Export] public float CheckpointHeight = 9f;
	[Export] public float CheckpointSpacing = 3f;
	[Export] public float CheckpointClearance = 2f;
	[Export(PropertyHint.Range, "0,2,0.01")] public float CheckpointIdleBrightness = 0.5f;
	[Export] public float CheckpointFlashDuration = 0.45f;
	[Export] public float CheckpointPanelTime = 5f;    // segundos con el tiempo del sector visible en el panel

	[ExportGroup("Parrilla")]
	[Export] public int GridSlots = DefaultGridSlots;   // participantes de una carrera (una marca por cada uno)
	[Export] public float GridFirstDistance = GridSettings.DefaultFirstDistance;   // metros de la meta a la marca 1 (hacia atrás)
	[Export] public float GridRowSpacing = GridSettings.DefaultRowSpacing;         // metros entre filas de una misma columna
	[Export] public float GridEvenOffset = GridSettings.DefaultEvenOffset;         // cuánto más atrás va cada marca par
	[Export] public float GridLateralPercent = GridSettings.DefaultLateralPercent; // desplazamiento lateral de las columnas (% del ancho de pista)
	[Export] public float GridFrameWidth = 3.6f;     // marco de luz de cada puesto (m)
	[Export] public float GridFrameLength = 6.4f;
	[Export] public float GridFadeTime = 0.5f;       // segundos en apagarse desde el GO
	// Campo de fuerza del kit (spec circuito-meta-salida, 5.1): m por delante del centro de la nave en el puesto, con el
	// morro de referencia (VECTOR, el de la maqueta); así queda a la misma distancia del morro de todas
	[Export] public float GridFieldAhead = 4.4f;
	[Export] public float GridFieldReferenceNose = 4f;
	[Export] public float GridFieldDissolveTime = 0.35f;   // en el GO, s en deshacerse de arriba abajo (5.3)
	[Export] public float GridEmitterFadeTime = 0.6f;     // en el GO, s en apagarse la línea de los emisores (5.3)

	[ExportGroup("Semáforo")]
	[Export] public float StartLightsFlashDuration = 0.7f;   // destello cian de la salida (y el GO en el marcador del kit)
	[Export] public float BoardLastHighlightTime = StartFinishBoardModel.DefaultHighlightTime;   // LAST en naranja tras cruzar (3.3)

	[ExportGroup("Túneles")]
	[Export] public float TunnelBeatSpeed = TunnelBeat.DefaultSpeed;           // m/s que avanza el latido
	[Export] public float TunnelBeatFrequency = TunnelBeat.DefaultFrequency;   // latidos por segundo

	// Túnel del kit (spec docs/circuito-tunel-wipeout.md, 4.3, 4.5, 5.3, 5.4 y 10)
	[ExportGroup("Túnel del kit")]
	[Export] public int TunnelBeaconCount = TunnelBeaconLayout.DefaultCount;               // balizas por lado antes de cada boca
	[Export] public float TunnelBeaconSpacing = TunnelBeaconLayout.DefaultSpacing;         // m entre balizas
	[Export] public float TunnelBeaconMouthGap = TunnelBeaconLayout.DefaultMouthGap;       // m de la boca a la primera
	[Export] public float TunnelProbeSpacing = TunnelProbeLayout.DefaultSpacing;           // m de cada trozo con sonda, desde la boca
	[Export] public float TunnelProbeHeight = TunnelProbeLayout.DefaultHeight;             // m sobre el eje
	[Export] public Vector2 TunnelProbeBox = new(TunnelProbeLayout.DefaultWidth, TunnelProbeLayout.DefaultBoxHeight);   // ancho y alto (m)
	[Export] public float TunnelLightEnergy = TunnelLightLayout.DefaultEnergy;             // E de las luces reales del túnel
	[Export] public float TunnelLightRange = TunnelLightLayout.DefaultRange;               // m
	[Export] public float TunnelLightAttenuation = TunnelLightLayout.DefaultAttenuation;   // caída (2, cuadrática)
	[Export] public float TunnelLightBefore = TunnelLightLayout.DefaultBefore;             // m antes de la boca de entrada: empieza el tramo de luces
	[Export] public float TunnelLightAfter = TunnelLightLayout.DefaultAfter;               // m después de la de salida: acaba
	[Export] public float TunnelLightGroupFade = TunnelLightLayout.DefaultGroupFade;       // m de los extremos del tramo en los que las luces del túnel aún no entran
	[Export] public float TunnelLightBeatBoost = TunnelLightLayout.DefaultBeatBoost;       // energía × (1 + esto · latido)
	[Export(PropertyHint.Range, "0,1,0.01")] public float TunnelAmbientDrop = TunnelAmbient.DefaultAmbientDrop;   // luz ambiente dentro × (1 − esto · u)
	[Export(PropertyHint.Range, "0,1,0.01")] public float TunnelSkyDrop = TunnelAmbient.DefaultSkyDrop;           // cielo en los reflejos × (1 − esto · u)

	[ExportGroup("Avisos de curva")]
	[Export] public float ChevronSpacing = 9f;
	[Export] public float ChevronWaveFrequency = 2.2f;   // Hz

	[ExportGroup("Cresta")]
	[Export] public float[] CrestBeaconDistances = { 150f, 100f, 50f };   // m antes de la cresta
	[Export] public float CrestBarrierHalfLength = 45f;                   // barrera naranja: m antes y después
	[Export] public float CrestBarrierRaise = 0.35f;                      // segunda línea de remate, por encima de la barrera
	[Export] public float CrestStripeFade = CrestStripe.DefaultFade;       // m de fundido del tramo de cresta de la barrera del kit
	// Señal de cresta del kit (spec circuito-cresta, 10)
	[Export] public float CrestBandBottom = CrestBandLayout.Bottom;            // m sobre la pista (el alto sale de las filas)
	[Export] public float CrestBandCellWidth = CrestBandLayout.CellWidth;
	[Export] public float CrestBandRowHeight = 0.72f;
	[Export] public float CrestBandRowGap = 0.12f;
	[Export] public float CrestBandStroke = 0.12f;
	[Export] public float CrestBandPulseWidth = 0.09f;                        // ancho de la onda de la seguidilla
	[Export] public float CrestBandRateFar = CrestBandModel.DefaultRateFar;    // barridos por segundo, lejos
	[Export] public float CrestBandRateNear = CrestBandModel.DefaultRateNear;  // en el labio
	[Export] public float CrestBandNearDistance = CrestBandModel.DefaultNearDistance;   // m a los que empieza a acelerar
	[Export] public float CrestBandBrightness = 1f;
	[Export] public float CrestBandFlashTime = CrestBandModel.DefaultFlashDuration;      // s
	[Export] public float CrestBandRippleTime = CrestBandModel.DefaultRippleDuration;    // s
	[Export] public float CrestBandRippleSpeed = CrestBandModel.DefaultRippleSpeed;     // m/s
	[Export] public float CrestBandRippleWidth = 2.2f;                                  // m

	[ExportGroup("Barrera")]
	[Export] public float BarrierGap = BarrierGeometry.DefaultGap;   // separación de la barrera respecto al borde de la pista
	[Export] public float BarrierHeight = 3f;         // altura de la barrera (remate)
	[Export] public float BarrierBottomBand = 0.4f;   // alto de la franja inferior
	[Export] public float BarrierTopBand = 0.6f;      // alto de la franja superior
	[Export] public float BarrierMiddleLine = 1.4f;   // altura de la línea media del relleno
	[Export] public float BarrierPostSpacing = 4f;    // separación entre verticales y travesaños, sobre el eje (se ajusta a la vuelta)
	[Export] public float BarrierThickGap = 0.04f;    // separación vertical de las dos líneas que forman cada borde grueso (base y remate)

	[ExportGroup("Pista 3D")]
	[Export] public float MaxBankWarning = 35f;    // grados: por encima se avisa en consola al cargar el circuito
	[Export] public float MaxSlopeWarning = 15f;   // grados

	[ExportGroup("Destello de la barrera")]
	[Export] public float GrazeFlashRadius = 3f;      // metros sobre el eje
	[Export(PropertyHint.Range, "0,1,0.01")] public float GrazeFlashIntensity = 0.4f;
	[Export] public float GrazeFlashFade = 0.2f;      // segundos en apagarse al dejar de rozar
	[Export] public float MediumFlashRadius = 7f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float MediumFlashIntensity = 1f;
	[Export] public float MediumFlashDuration = 0.4f;
	[Export] public float StrongFlashRadius = 10f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float StrongFlashIntensity = 1f;
	[Export] public float StrongFlashDuration = 0.6f;
	[Export] public float FlashGlow = 1.5f;           // brillo extra del naranja en el punto de impacto (halo más fuerte)
	[Export] public float FlashAhead = 2f;            // m que se adelanta el destello respecto al centro de la nave
	// Con la barrera del kit (spec circuito-suelo-pianos-barrera, 8.1): luz real naranja por lado en el impacto
	[Export] public float FlashLightEnergy = 6f;      // × la intensidad del destello
	[Export] public float FlashLightRange = 8f;       // m
	[Export] public float FlashLightHeight = 0.75f;   // m sobre la pista
	[Export] public float FlashLightGap = 2f;         // m delante de la cara de la barrera (a 0,3 m quemaba un punto blanco)

	[ExportGroup("Ambientación")]
	// Depuración (spec docs/circuito-luz-ambiente.md, 2.3): fija una ambientación por encima de lo elegido en el menú.
	// Vacío = la de SELECT CIRCUIT (o la sorteada con RANDOM)
	[Export(PropertyHint.Enum, ",n1,n2,d1,d2,d3")] public string ForceAmbience = "";

	// Postes de luz (spec docs/circuito-postes.md, 4.2 a 4.4), en m de s salvo donde se dice
	[ExportGroup("Postes de luz")]
	// Depuración (4.1): fija un tipo por encima del PostStyle del circuito. FromCircuit, sin forzar
	[Export] public ForcedPostStyle ForcePostStyle = ForcedPostStyle.FromCircuit;
	[Export] public float PostCurveSpacing = 30f;          // por fuera de las curvas
	[Export] public float PostStraightSpacing = 60f;       // en las rectas, alternando lados
	[Export] public float PostGantrySpacing = 120f;
	[Export] public float PostGantryMinGap = 80f;          // entre dos pórticos
	[Export] public float PostGantrySearchStep = 5f;       // si su sitio no vale, busca hueco cada tantos m…
	[Export] public float PostGantrySearchMax = 40f;       // …hasta estos, hacia delante y hacia atrás
	[Export] public float PostGantryMaxBank = 0.1f;        // grados
	[Export] public float PostGantryMinRadius = 140f;
	[Export] public float PostTunnelMargin = 40f;          // de las bocas de los túneles
	[Export] public float PostGateMargin = 12f;            // de la meta y los checkpoints
	[Export] public float PostGantryGateMargin = 40f;      // lo mismo, el pórtico
	[Export] public float PostCrestBefore = 70f;           // antes de cada cresta señalizada
	[Export] public float PostCrestAfter = 260f;           // y después
	// Luces reales (5.3 y 5.4): energía de cada tipo, calibrada por la luminancia del suelo; × PostLight de la ambientación
	[Export] public float PostMastLightEnergy = 135f;
	[Export] public float PostGantryLightEnergy = 94f;
	[Export] public float PostHaloLightEnergy = 106f;
	[Export] public float PostLedArmLightEnergy = 102f;
	// Ventana alrededor de tu nave, en m de s: apagada detrás, entera entre las dos de en medio y apagada delante
	[Export] public float PostLightBehind = 30f;
	[Export] public float PostLightFullBehind = 15f;
	[Export] public float PostLightFullAhead = 95f;
	[Export] public float PostLightAhead = 135f;
	// Luz pintada (6.1), la de los postes sin luz real: fuerza del charco, × PostLight y × (1 − la ventana de arriba).
	// Calibrada con la luz real en el suelo mojado (el A, y los dos con lluvia); el seco devuelve hacia la cámara más luz
	// real de lejos, y la pintada sube con él
	[Export] public float PostPoolStrength = 0.09f;          // A, C y E
	[Export] public float PostGantryPoolStrength = 0.055f;   // cada uno de los cuatro del pórtico
	[Export] public float PostPoolDryGain = 2.4f;            // × esto con el suelo seco (vectory_wetness 0)
	// Haz (6.2): tope de brillo de cada uno, en suma
	[Export(PropertyHint.Range, "0,1,0.01")] public float PostBeamCap = 0.25f;

	[ExportGroup("Kit de circuito")]
	[Export] public float KitChunkLength = TrackChunker.DefaultChunkLength;   // m de s de cada trozo de malla (descarte por cámara)
	[Export(PropertyHint.Range, "0,1,0.01")] public float KitWetness = 0f;   // humedad global sin suelo que la fije (vectory_wetness)
	[Export] public TrackRenderProfile RenderProfile = new();
	[Export] public float KitBarrierHeight = 2.96f;     // labio de la barrera del kit, el del segundo nivel (base de las balizas de cresta)
	[Export] public float KitChevronSpacing = CurveChevronLayout.DefaultSpacing;   // m entre chevrons de la barrera del kit
	[Export] public float CurveOrangeFade = CurveOrangeSpans.DefaultFade;        // m de fundido del naranja al entrar y salir

	[ExportGroup("Luz del labio de la barrera")]
	// La que da la franja al panel, al suelo y a los pianos, × TrackLights^1,5 (spec docs/circuito-postes.md, 10.1)
	[Export] public float BarrierLipLight = 2f;

	[ExportGroup("Luz sobre naves")]
	// La del labio en los cascos, × la de arriba (spec docs/circuito-luz-naves.md, 3.2). Vale en marcha
	[Export] public float HullLipEnergy = 10f;
	// Sombra de contacto (4): opacidad en vuelo normal, m a los que se va, m a los que mide el doble y × de día
	[Export(PropertyHint.Range, "0,1,0.01")] public float ContactShadowOpacity = 0.95f;
	[Export] public float ContactShadowFadeHeight = 9f;
	[Export] public float ContactShadowGrowHeight = 5f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float ContactShadowDay = 0.75f;
	// Lo que llega a la cabina 3D (5), × la energía de fuera: de los postes al pasar (los pórticos, con dos luces, ×
	// CockpitGantry), del túnel (sus luces caen más con la distancia y piden más) y del labio. Valen en marcha
	[Export] public float CockpitPass = 0.25f;
	[Export] public float CockpitGantry = 0.6f;
	[Export] public float CockpitTunnel = 8f;
	[Export] public float CockpitLip = 0.25f;

	[ExportGroup("Pianos")]
	[Export] public float KerbMinRadius = 600f;         // m: curvas más abiertas no llevan piano
	[Export] public float KerbMinCurveLength = 40f;
	[Export] public float KerbMergeGap = 10f;           // huecos más cortos se juntan (si giran al mismo lado)
	[Export] public float KerbMin = 10f;                // pianos más cortos se descartan
	// Pisar el piano (spec circuito-suelo-pianos-barrera, 8.3): solo visual, la física no cambia
	[Export] public float KerbContactLateral = 16.6f;   // m del eje hacia el lado del piano: desde aquí se pisa
	[Export] public float KerbHitRise = 0.04f;          // s: τ de subida del contacto
	[Export] public float KerbHitFall = 0.17f;          // s: τ de bajada
	[Export] public float KerbShakeAmplitude = KerbShake.DefaultAmplitude;   // m de vibración con el contacto entero

	// ---- Datos del circuito actual (salen del TrackDefinition) ----
	public string CircuitId => Definition?.Id ?? "";
	public string DisplayName => Definition?.DisplayName ?? "";
	public bool Clockwise => Definition.Clockwise;
	public float TrackWidth => Definition.TrackWidth;
	public int CheckpointCount => Definition.CheckpointCount;

	// Desplazamiento lateral de las barreras respecto al eje (igual a los dos lados)
	public float BarrierOffset => BarrierGeometry.Offset(TrackWidth, BarrierGap);

	// Remate de la barrera de un lado: la de líneas o, si la sustituye el kit, su labio
	public float BarrierTop(BarrierSide side) =>
		ReplacedVisuals.Contains(side == BarrierSide.Right ? KitVisuals.BarrierLinesRight : KitVisuals.BarrierLinesLeft)
			? KitBarrierHeight : BarrierHeight;

	// Tramos naranjas de curva (15.1.4): en la barrera exterior de cada CurveWarnings; vacío sin barrera del kit
	public CurveOrangeSpans CurveOrange { get; private set; } = CurveOrangeSpans.Empty;

	// Paneles de los chevrons holográficos (15.1.2), en los lados de las piezas que los llevan
	public IReadOnlyList<HologramPanel> HologramPanels { get; private set; } = new List<HologramPanel>();

	// Pianos para lo que va pegado al suelo (8.4) y para pisarlos (8.3): vacío sin pianos del kit
	public TrackVisualSurface VisualSurface { get; private set; } = TrackVisualSurface.Empty;

	// Alto de la barrera para las chispas (8.2): con la del kit, su labio; con la de líneas, sin límite (como siempre)
	public float SparkBarrierTop => HasKitBarrier ? KitBarrierHeight : float.PositiveInfinity;

	private bool HasKitBarrier => ReplacedVisuals.Contains(KitVisuals.BarrierLinesRight) || ReplacedVisuals.Contains(KitVisuals.BarrierLinesLeft);

	public KerbContactSettings KerbContactSettings => new()
	{
		Lateral = KerbContactLateral, RiseTime = KerbHitRise, FallTime = KerbHitFall
	};

	public Vectory.Ship.ContactShadow HullShadow => new()
	{
		Opacity = ContactShadowOpacity, FadeHeight = ContactShadowFadeHeight, GrowHeight = ContactShadowGrowHeight, DayFactor = ContactShadowDay
	};

	// Longitud de la vuelta medida sobre el eje (m)
	public float LapLength { get; private set; }

	// Destello de cada nivel, con los valores del Inspector
	public BarrierFlashSettings BarrierFlashSettings => new()
	{
		Graze = new FlashLevelSettings { Radius = GrazeFlashRadius, Intensity = GrazeFlashIntensity, Duration = GrazeFlashFade },
		Medium = new FlashLevelSettings { Radius = MediumFlashRadius, Intensity = MediumFlashIntensity, Duration = MediumFlashDuration },
		Strong = new FlashLevelSettings { Radius = StrongFlashRadius, Intensity = StrongFlashIntensity, Duration = StrongFlashDuration },
		Ahead = FlashAhead
	};

	// Valores por defecto de TrackY y GridSlots: los usa también SELECT CIRCUIT, que calcula el eje y los datos
	// del circuito sin montar la carrera
	public const float DefaultTrackY = -2f;
	public const int DefaultGridSlots = 8;

	// La nave flota esta altura por encima de la pista (en vertical)
	public const float ShipHover = 2f;

	// Índice de la línea central donde está la meta (el primer punto de control)
	public const int FinishIndex = 0;

	// Línea central de la pista en planta, a la altura TrackY (para vueltas, checkpoints e IA de rivales más adelante)
	public List<Vector3> Centerline { get; private set; }

	// El circuito se ha generado. Es false si no había TrackDefinition o no era válido:
	// en ese caso no hay línea central y no se puede montar la carrera.
	public bool IsBuilt => Centerline != null;

	// Índices de la línea central donde está cada checkpoint, en orden de carrera
	public List<int> CheckpointIndices { get; } = new();

	// Marco 3D de la pista (altura y peralte sobre la línea central en planta)
	public TrackFrame Frame { get; private set; }

	// Y más baja de la superficie (en el centro de la pista), para dejar la rejilla de fondo por debajo
	public float LowestSurfaceY => TrackY + (Frame?.MinElevation ?? 0f);

	// Firma del trazado para los fantasmas (con la altura y, si lo hay, el peralte)
	public string Signature => ComputeSignature(Frame, TrackWidth);

	// Elementos del circuito ya validados (spec docs/elementos-circuito.md, 7.1, 8.1 y 9.1)
	public IReadOnlyList<TrackSpan> Tunnels { get; private set; } = new List<TrackSpan>();
	public IReadOnlyList<TrackSpan> CurveWarnings { get; private set; } = new List<TrackSpan>();
	public IReadOnlyList<float> CrestWarnings { get; private set; } = new List<float>();

	// Alto de la sección de la pieza del túnel del kit colocada (apex de su manifiesto, spec circuito-tunel-wipeout, 7):
	// el techo que oye el sonido de los túneles (sonido-9 v1.3). 0 sin túneles o sin la pieza
	public float TunnelApex { get; private set; }

	// Distancia sobre el eje de cada checkpoint, en orden de carrera
	public List<float> CheckpointDistances { get; } = new();

	// Meta, checkpoints, semáforo, parrilla y avisos (null si el circuito no se ha generado)
	public TrackElements Elements { get; private set; }

	// Kit de circuito (spec docs/circuito-kit-base.md): las colocaciones ya validadas, los visuales de líneas que
	// sustituyen y el suelo sorteado al montar la carrera (5.3)
	public IReadOnlyList<KitPlacement> KitPlacements { get; private set; } = new List<KitPlacement>();
	public IReadOnlySet<string> ReplacedVisuals { get; private set; } = new HashSet<string>();
	public FloorStyle FloorStyle { get; private set; }
	// Ambientación de esta carrera (spec docs/circuito-luz-ambiente.md, 2): su id y su recurso (null si no se pudo
	// cargar). Se fija una vez al montar, después del kit y antes de sus uniformes.
	public string AmbienceId { get; private set; }
	public TrackAmbience Ambience { get; private set; }
	// Campos de fuerza de la parrilla del kit, uno por puesto (spec circuito-meta-salida, 5.1); vacío sin la pieza
	public IReadOnlyList<GridFieldSpot> GridFields { get; private set; } = new List<GridFieldSpot>();

	private TrackKitRegistry _kitRegistry;
	private GridForceFields _gridFields;
	private CrestBands _crestBands;
	// Muestra del eje del labio de cada franja de cresta, en el orden de CrestBands (para los detectores de cruce)
	public IReadOnlyList<int> CrestBandIndices { get; private set; } = new List<int>();
	private KitScreens _screens;
	private StartFinishKit _startFinish;
	private FinishCheers _cheers;
	private TrackKitUniforms _kitUniforms;
	private TrackLightPool _kitLights;
	private TunnelLightLayout _tunnelLights;
	private TunnelEnvironment _tunnelEnvironment;
	// Lo que le queda al sol dentro del túnel del kit, con la s de tu nave; 1 fuera o sin túnel
	public float TunnelSunFactor => _tunnelEnvironment?.SunFactor ?? 1f;
	private BarrierFlashLights _flashLights;
	private HullLipLightPool _hullLipLights;
	private CockpitPassLights _cockpitPass;
	// Luces reales de los postes (spec docs/circuito-postes.md, 5.3); null sin postes
	public LightPostPool LightPostPool { get; private set; }
	// Los postes, con su luz pintada y sus haces (null, sin ellos)
	public LightPosts LightPosts { get; private set; }

	// Una cresta dentro de un túnel o a menos de estos metros de su entrada da aviso
	private const float CrestTunnelMargin = 50f;

	// Un túnel más corto da aviso
	private const float MinTunnelLength = 40f;

	private readonly List<Vector3> _verts = new();
	private readonly List<Color> _colors = new();

	// Distancia acumulada sobre el eje hasta cada muestra (la última entrada es la vuelta completa)
	private float[] _cumulative;

	// Marco de la pista en cada muestra de la línea central
	private FramePoint[] _samples;

	private ShaderMaterial _barrierMaterial;

	// Barreras: las líneas llevan en UV la distancia sobre el eje (x) y el lado (y: 0 izquierda, 1 derecha),
	// para que el shader pinte el destello sin rehacer la malla. Los colores de los vértices se usan
	// tal cual, como en el resto de la pista.
	private const string BarrierShaderCode = @"
shader_type spatial;
render_mode unshaded, cull_disabled, blend_mix;

uniform float lap_length = 1.0;
uniform vec3 flash_color = vec3(1.0, 0.6, 0.2);
uniform float flash_glow = 1.5;
// Un destello por nave y lado (x: punto de impacto, y: radio, z: intensidad); se pinta el más fuerte
uniform vec3 left_flash[8];
uniform vec3 right_flash[8];
uniform float crest_beat = 1.0;        // brillo del tramo naranja de las crestas (UV2.x = 1)

float flash_at(float d, vec3 f) {
	if (f.z <= 0.0 || f.y <= 0.0)
		return 0.0;
	float dd = abs(d - f.x);
	dd = min(dd, lap_length - dd);
	return f.z * clamp(1.0 - dd / f.y, 0.0, 1.0);
}

void fragment() {
	float k = 0.0;
	for (int i = 0; i < 8; i++)
		k = max(k, UV.y < 0.5 ? flash_at(UV.x, left_flash[i]) : flash_at(UV.x, right_flash[i]));
	vec3 base = UV2.x > 0.5 ? COLOR.rgb * crest_beat : COLOR.rgb;
	ALBEDO = mix(base, flash_color * (1.0 + flash_glow * k), k);
	ALPHA = mix(COLOR.a, 1.0, k);
}
";

	public override void _Ready()
	{
		// Prioridad: el circuito de la sesión (lo deja el menú), luego el del Inspector y luego el de por defecto
		string sessionPath = GameSession.CircuitPath;
		if (!string.IsNullOrEmpty(sessionPath))
		{
			var sessionDefinition = ResourceLoader.Exists(sessionPath) ? GD.Load<TrackDefinition>(sessionPath) : null;
			if (sessionDefinition != null)
				Definition = sessionDefinition;
			else
				GD.PushError($"Track: no se encuentra el circuito de la sesión '{sessionPath}'; se usa el del Inspector.");
		}

		if (Definition == null)
		{
			Definition = GD.Load<TrackDefinition>(DefaultDefinitionPath);
			if (Definition == null)
			{
				GD.PushError($"Track: no hay TrackDefinition asignado y no se encuentra {DefaultDefinitionPath}");
				return;
			}
		}

		if (!Definition.IsValid(out string error))
		{
			GD.PushError($"Track: el circuito '{Definition.DisplayName}' no es válido: {error}");
			return;
		}

		// El eje sale de CenterlineBuilder (lógica pura), el mismo que usan la miniatura y los datos de SELECT CIRCUIT;
		// el marco 3D le suma la altura y el peralte. Los avisos de la validación no impiden generar el circuito.
		var warnings = new List<string>();
		Frame = BuildFrame(Definition, TrackY, warnings);
		Frame.CheckLimits(MaxBankWarning, MaxSlopeWarning, warnings);
		foreach (string warning in warnings)
			GD.PushWarning($"Track: '{Definition.DisplayName}': {warning}");

		Centerline = BuildCenterline(Definition, TrackY).ConvertAll(p => new Vector3(p.X, p.Y, p.Z));

		int count = Centerline.Count;
		_cumulative = new float[count + 1];
		for (int i = 0; i < count; i++)
			_cumulative[i + 1] = _cumulative[i] + Centerline[i].DistanceTo(Centerline[(i + 1) % count]);
		LapLength = _cumulative[count];

		_samples = new FramePoint[count];
		for (int i = 0; i < count; i++)
			_samples[i] = Frame.At(_cumulative[i]);

		ValidateElements();
		// Antes del kit: los pórticos de checkpoint se colocan en ellos (spec circuito-meta-salida, 7)
		FindCheckpoints();
		ValidateKit();
		ResolveAmbience();
		if (!ReplacedVisuals.Contains(KitVisuals.TrackLines))
			BuildTrackLines();

		// Sin líneas (las sustituye una pieza del kit) no hay superficie: Godot no admite una vacía
		if (_verts.Count > 0)
		{
			var mesh = new ArrayMesh();
			var arrays = new Godot.Collections.Array();
			arrays.Resize((int)Mesh.ArrayType.Max);
			arrays[(int)Mesh.ArrayType.Vertex] = _verts.ToArray();
			arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
			mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
			mesh.SurfaceSetMaterial(0, new StandardMaterial3D
			{
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				VertexColorUseAsAlbedo = true
			});
			AddChild(new MeshInstance3D { Name = "TrackMesh", Mesh = mesh });
		}

		AddChild(new MeshInstance3D { Name = "BarrierMesh", Mesh = BuildBarrierMesh() });

		Elements = new TrackElements { Name = "Elements" };
		AddChild(Elements);
		Elements.Build(this);

		if (KitPlacements.Count > 0)
		{
			var kit = new Node3D { Name = "KitPieces" };
			AddChild(kit);
			List<KitLightPoint> tunnelPoints = TrackKitBuilder.Build(kit, this, KitPlacements, _kitRegistry, KitChunkLength);
			// Luces reales del túnel (spec circuito-tunel-wipeout, 5.3): las 8 del grupo pasan a ellas dentro de su tramo
			if (tunnelPoints.Count > 0)
			{
				_tunnelLights = new TunnelLightLayout(KitTunnelSpans(), tunnelPoints, LapLength, new TunnelLightSettings
				{
					Energy = TunnelLightEnergy, Before = TunnelLightBefore, After = TunnelLightAfter,
					GroupFade = TunnelLightGroupFade, BeatBoost = TunnelLightBeatBoost,
					BeatSpeed = TunnelBeatSpeed, BeatFrequency = TunnelBeatFrequency
				});
				if (_tunnelLights.Count == 0)
					_tunnelLights = null;
			}
			TrackPieceDef floor = FloorPiece();
			// Ambientación (spec circuito-luz-ambiente, 4.5): con lluvia, los dos suelos mojados; las luces de la pista
			// × TrackLights (emisión) y la luz pintada del labio de la barrera × TrackLights^1,5
			float trackLights = Ambience?.TrackLights ?? 1f;
			float floorWetness = floor != null && floor.Wetness >= 0f ? floor.Wetness : KitWetness;
			_kitUniforms = new TrackKitUniforms
			{
				Name = "KitUniforms", Track = this, Wetness = Ambience != null ? AmbienceLighting.Wetness(Ambience.Wet, floorWetness) : floorWetness,
				LipLight = HasKitBarrier ? BarrierLipLight * AmbienceLighting.RealLightScale(trackLights) : 0f,
				Orange = CurveOrange, CrestSpans = CrestStripe.Spans(CrestWarnings, CrestBarrierHalfLength), CrestFade = CrestStripeFade, TrackLights = trackLights,
				Fog = Ambience != null ? new Vector4(Ambience.FogBegin, Mathf.Max(Ambience.FogEnd, Ambience.FogBegin + 1f), 1f, 0f) : Vector4.Zero
			};
			AddChild(_kitUniforms);
			if (_tunnelLights != null)
			{
				_kitLights = new TrackLightPool { Name = "KitLights", Track = this };
				AddChild(_kitLights);
				_kitLights.Setup(_tunnelLights, Palette.TunnelLight, TunnelLightRange, TunnelLightAttenuation);
			}
			BuildScreens(kit);
			BuildCrestBands();
			if (HologramPanels.Count > 0)
			{
				var holograms = new CurveHolograms { Name = "CurveHolograms" };
				AddChild(holograms);
				holograms.Build(Frame, HologramPanels);
			}
			if (HasKitBarrier)
			{
				_flashLights = new BarrierFlashLights
				{
					Name = "FlashLights", Track = this, Energy = FlashLightEnergy, Range = FlashLightRange,
					Height = FlashLightHeight, Gap = FlashLightGap
				};
				AddChild(_flashLights);
				_hullLipLights = new HullLipLightPool
				{
					Name = "HullLipLights", Track = this, LipLight = _kitUniforms.LipLight,
					Lights = new HullLipLights(Frame, BarrierOffset, CurveOrange, _kitUniforms.CrestSpans, _kitUniforms.CrestFade,
						TrackKitUniforms.MaxShips)
				};
				AddChild(_hullLipLights);
			}
		}
		BuildLightPosts();
		if (LightPostPool != null || _tunnelLights != null)
			_cockpitPass = new CockpitPassLights(LightPostPool?.Points, _tunnelLights, LapLength);
	}

	// Las luces de la pista que se copian en la cabina 3D (spec docs/circuito-luz-naves.md, 5), con tu nave en s: dos de
	// paso (postes o túnel) y las dos del labio. lights: CockpitMirrorLight.Count
	public void FillCockpitLights(Vectory.Ship.CockpitMirrorLight[] lights, float s)
	{
		_cockpitPass?.Update(s);
		for (int i = 0; i < CockpitPassLights.Slots; i++)
		{
			lights[i] = default;
			float strength = _cockpitPass?.StrengthOf(i) ?? 0f;
			if (strength > 0f)
			{
				System.Numerics.Vector3 p = _cockpitPass.PositionOf(i);
				bool tunnel = _cockpitPass.InTunnel;
				lights[i] = new Vectory.Ship.CockpitMirrorLight
				{
					Position = new Vector3(p.X, p.Y, p.Z),
					Color = tunnel ? Palette.TunnelLight : LightPostPool.LightColor,
					Energy = strength * (tunnel ? CockpitTunnel : LightPostPool.FullEnergy * CockpitPass * (LightPostPool.PerPost > 1 ? CockpitGantry : 1f)),
					Range = tunnel ? TunnelLightRange : LightPostPool.Range,
					Attenuation = tunnel ? TunnelLightAttenuation : LightPostPool.DistanceAttenuation,
					Specular = 0.5f
				};
			}
			lights[CockpitPassLights.Slots + i] = _hullLipLights?.PlayerLight(i, CockpitLip) ?? default;
		}
	}

	// Postes de luz (spec docs/circuito-postes.md, 4): los del tipo del circuito, o el forzado. Van al montar, antes que las
	// sondas de reflejo (ApplyRenderProfile), que los capturan. No entran en KitPlacements
	private void BuildLightPosts()
	{
		PostStyle style = LightPostLayout.Resolve(ForcePostStyle, Definition.PostStyle);
		if (style == PostStyle.None)
			return;
		TrackPieceDef def = _kitRegistry.Find(LightPostLayout.PieceId(style));
		if (def == null)
		{
			GD.PushWarning($"Track: '{Definition.DisplayName}': light post '{LightPostLayout.PieceId(style)}' not found; no light posts");
			return;
		}
		var warnings = new List<string>();
		LightPostTrack data = LightPostTrack.From(Frame);
		data.Tunnels = Tunnels;
		data.Checkpoints = CheckpointDistances;
		data.Crests = CrestWarnings;
		data.Exclusions = LightPostLayout.ValidateExclusions(ToNumerics(Definition.PostExclusions), LapLength, warnings);
		foreach (string warning in warnings)
			GD.PushWarning($"Track: '{Definition.DisplayName}': {warning}");
		LightPostPlan plan = LightPostLayout.Plan(style, data, new LightPostSettings
		{
			CurveSpacing = PostCurveSpacing, StraightSpacing = PostStraightSpacing, GantrySpacing = PostGantrySpacing,
			GantryMinGap = PostGantryMinGap, GantrySearchStep = PostGantrySearchStep, GantrySearchMax = PostGantrySearchMax,
			GantryMaxBank = PostGantryMaxBank, GantryMinRadius = PostGantryMinRadius, TunnelMargin = PostTunnelMargin,
			GateMargin = PostGateMargin, GantryGateMargin = PostGantryGateMargin, CrestBefore = PostCrestBefore,
			CrestAfter = PostCrestAfter
		});
		var posts = new LightPosts { Name = "LightPosts" };
		AddChild(posts);
		if (!posts.Build(this, def, style, plan.Spots))
			return;
		LightPosts = posts;
		GD.Print($"[Track] Light posts: {style}, {plan.Spots.Count} placed, {plan.Skipped.Count} skipped");

		var pool = new LightPostPool { Name = "LightPostLights" };
		AddChild(pool);
		var window = new LightPostLightSettings
		{
			Behind = PostLightBehind, FullBehind = PostLightFullBehind, FullAhead = PostLightFullAhead, Ahead = PostLightAhead
		};
		if (!pool.Setup(this, def, style, plan.Spots, PostLightEnergy(style), window))
			return;
		LightPostPool = pool;
		posts.BuildPaint(this, def.Object, style, plan.Spots, pool.Lights, pool.LightColor, PostPoolStrengthOf(style), PostBeamCap, window);
	}

	// La fuerza del charco del tipo con el suelo de esta carrera
	private float PostPoolStrengthOf(PostStyle style) =>
		(style == PostStyle.Gantry ? PostGantryPoolStrength : PostPoolStrength) * Mathf.Lerp(PostPoolDryGain, 1f, _kitUniforms?.Wetness ?? 0f);

	private float PostLightEnergy(PostStyle style) => style switch
	{
		PostStyle.Gantry => PostGantryLightEnergy,
		PostStyle.Halo => PostHaloLightEnergy,
		PostStyle.LedArm => PostLedArmLightEnergy,
		_ => PostMastLightEnergy
	};

	// Perfil de render (spec docs/circuito-kit-base.md, 4.3) en el entorno de carrera: solo con piezas del kit, que son
	// las que reciben luz; sin ellas la carrera queda como siempre. ReflectionProbes cada ProbeSpacing m, una vez al montar,
	// que solo reflejan en las piezas (capa 1) y no ven las naves. Va después de poner la ambientación en el entorno
	// (spec circuito-luz-ambiente, 4.2): las sondas reflejan su cielo. sun: el sol o la luna, que se apaga dentro del
	// túnel × (1 − sunDrop · u) (3.2); null, ninguno
	public void ApplyRenderProfile(Godot.Environment env, DirectionalLight3D sun = null, float sunDrop = AmbienceLighting.DefaultTunnelSunDrop)
	{
		if (KitPlacements.Count == 0 || RenderProfile == null)
			return;
		RenderProfile.Apply(env);
		// Ambiente dentro del túnel del kit (spec circuito-tunel-wipeout, 5.4); sin túneles, el entorno no se toca
		IReadOnlyList<TrackSpan> kitTunnels = KitTunnelSpans();
		if (env != null && kitTunnels.Count > 0)
		{
			_tunnelEnvironment = new TunnelEnvironment
			{
				Name = "TunnelEnvironment", Environment = env, Tunnels = kitTunnels,
				AmbientDrop = TunnelAmbientDrop, SkyDrop = TunnelSkyDrop, Sun = sun, SunDrop = sunDrop,
				FogFollowsSky = Ambience?.TunnelFogFollowsSky ?? false
			};
			AddChild(_tunnelEnvironment);
		}
		if (!RenderProfile.ReflectionProbes || RenderProfile.ProbeSpacing <= 0f)
			return;
		TrackPieceDef floor = FloorPiece();
		float probeIntensity = floor != null && floor.ProbeIntensity >= 0f ? floor.ProbeIntensity : 1f;
		var probes = new Node3D { Name = "ReflectionProbes" };
		AddChild(probes);
		// Con el túnel del kit (spec circuito-tunel-wipeout, 4.5), las de la pista que caen dentro o cerca de una boca no
		// se ponen; dentro van las del túnel, de interior, una por trozo desde la boca de entrada
		IReadOnlyList<TrackSpan> tunnels = KitTunnelSpans();
		int count = Mathf.Max(1, Mathf.RoundToInt(LapLength / RenderProfile.ProbeSpacing));
		for (int i = 0; i < count; i++)
		{
			float s = i * LapLength / count;
			if (TunnelProbeLayout.KeepsTrackProbe(s, tunnels, LapLength))
				AddProbe(probes, $"Probe{i}", s, RenderProfile.ProbeHeight, RenderProfile.ProbeSize, false, probeIntensity);
		}
		List<TunnelProbe> inside = TunnelProbeLayout.Layout(tunnels, TunnelProbeSpacing);
		for (int k = 0; k < inside.Count; k++)
		{
			var size = new Vector3(TunnelProbeBox.X, TunnelProbeBox.Y, TunnelProbeLayout.BoxLength(inside[k]));
			AddProbe(probes, $"TunnelProbe{k}", inside[k].S, TunnelProbeHeight, size, true, probeIntensity);
		}
	}

	// Una sonda alineada al marco de la pista en s, a "height" sobre el eje; no ve las naves, las estrellas y la lluvia
	// (RaceWeather.Layer) ni la escenografía (RaceScenery.Layer). Interior: sin cielo (las del túnel). Las de la pista solo
	// reflejan en las piezas (capa 1): fuera, los cascos reflejan el cielo de la ambientación. Las del túnel también en
	// los cascos (tu nave y los rivales), que dentro dejan de reflejar el cielo (spec docs/circuito-atmosfera.md, etapa 6:
	// en d3 salían naranjas con el atardecer)
	private void AddProbe(Node3D parent, string name, float s, float height, Vector3 size, bool interior, float intensity)
	{
		FramePoint f = Frame.At(s);
		Vector3 up = ToGodot(f.Normal);
		Vector3 forward = ToGodot(f.Tangent);
		parent.AddChild(new ReflectionProbe
		{
			Name = name,
			Transform = new Transform3D(new Basis(up.Cross(forward).Normalized(), up, forward), ToGodot(f.Position) + up * height),
			Size = size,
			UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
			BoxProjection = true,
			Interior = interior,
			ReflectionMask = interior
				? TrackLightPool.KitLayer | Vectory.Ship.ShipHull3D.HullLayer | Vectory.Ship.ShipHull3D.RivalLayer
				: TrackLightPool.KitLayer,
			Intensity = intensity,
			CullMask = ~(Vectory.Ship.ShipHull3D.HullLayer | Vectory.Ship.ShipHull3D.RivalLayer | RaceWeather.Layer
				| RaceScenery.Layer) & 0xFFFFFu
		});
	}

	// Pieza de la losa del kit: su canto es de donde cuelgan los haces de anclaje (spec circuito-luz-ambiente, 5.2)
	public const string SlabPieceId = "track_slab";

	// Canto exterior de la losa del kit, en m del eje: la x más lejana de su módulo (manifiesto) con el escalado del
	// anclaje Eje. Sin la losa, lo que esté más fuera de la pista y la barrera
	public float SlabEdge()
	{
		foreach (KitPlacement p in KitPlacements)
		{
			if (p.PieceId != SlabPieceId)
				continue;
			TrackPieceDef def = _kitRegistry?.Find(p.PieceId);
			if (def == null)
				break;
			KitManifest manifest = KitManifest.Parse(FileAccess.GetFileAsString(def.Manifest) ?? "");
			KitManifestObject module = manifest?.Object(def.Object) ?? manifest?.ByRole(KitManifestObject.Module);
			if (module?.Box?.Max == null || module.Box.Max.Length < 1)
				break;
			return module.Box.Max[0] * TrackBender.AxisScale(TrackWidth * 0.5f, manifest.ReferenceHalfWidth, manifest.Margin);
		}
		return Mathf.Max(TrackWidth * 0.5f, BarrierOffset);
	}

	// La pieza del túnel del kit colocada (la de tramos con KitAutoPlace.Tunnels) y sus tramos; null sin ella
	private KitPlacement KitTunnelPlacement()
	{
		foreach (KitPlacement p in KitPlacements)
		{
			TrackPieceDef def = _kitRegistry?.Find(p.PieceId);
			if (def != null && def.AutoPlace == KitAutoPlace.Tunnels && def.Kind == KitPieceKind.Spans)
				return p;
		}
		return null;
	}

	private IReadOnlyList<TrackSpan> KitTunnelSpans() => KitTunnelPlacement()?.Spans ?? (IReadOnlyList<TrackSpan>)System.Array.Empty<TrackSpan>();

	// Tramos del túnel del kit colocado (los de TunnelEnvironment); vacío sin él. Dentro no llueve (circuito-luz-ambiente, 5.4)
	public IReadOnlyList<TrackSpan> KitTunnels => KitTunnelSpans();

	// La ficha del suelo montado (el sorteado), con su ajuste de ambiente (spec circuito-suelo-pianos-barrera, 3.4)
	private TrackPieceDef FloorPiece()
	{
		foreach (KitPlacement p in KitPlacements)
		{
			TrackPieceDef def = _kitRegistry?.Find(p.PieceId);
			if (def != null && def.Floor != FloorStyle.Random)
				return def;
		}
		return null;
	}

	// Las naves para el kit (uniformes y luces): ranura 0 el jugador, 1–7 los rivales, con su contacto con el piano (las
	// juntas de luz). Sin piezas, nada
	public void SetKitShip(int slot, float s, float lateral, float speed, bool player, float kerbHit = 0f)
	{
		_kitUniforms?.SetShip(slot, s, lateral, speed, player, kerbHit);
		_hullLipLights?.SetShip(slot, s, lateral);
		if (player)
		{
			_crestBands?.SetPlayer(s);
			_kitLights?.SetPlayer(s);
			LightPostPool?.SetPlayer(s);
			_tunnelEnvironment?.SetPlayer(s);
		}
	}

	public void ClearKitShip(int slot)
	{
		_kitUniforms?.ClearShip(slot);
		_hullLipLights?.ClearShip(slot);
	}

	public bool HasKitPieces => _kitUniforms != null;

	// Piezas del kit del TrackDefinition (5.2): lo que no vale se ignora con aviso en consola. Sin piezas no se lee
	// assets/track_kit y nada cambia. El suelo se sortea aquí, una vez por carrera: solo queda el suelo sorteado. Las
	// piezas con planificador sin Spans (pianos) toman sus tramos de la curvatura y la barrera que lleva hologramas los
	// pone en los avisos de curva (spec circuito-suelo-pianos-barrera, 2 y 15.1). Va después de ValidateElements.
	// La meta, el semáforo, los pórticos de checkpoint y los emisores de parrilla se colocan solos en todos los circuitos
	// (spec circuito-meta-salida, 7): van detrás de las de Pieces. Va después de FindCheckpoints.
	private void ValidateKit()
	{
		FloorStyle = new FloorStyleResolver(Definition.FloorStyle, new System.Random()).Style;
		_kitRegistry = TrackKitRegistry.Load();
		var raw = new List<KitPlacementInput>();
		if (Definition.Pieces != null)
		{
			foreach (TrackPiecePlacement p in Definition.Pieces)
			{
				if (p != null)
					raw.Add(p.ToInput());
			}
		}
		raw = TrackKitPlanning.KeepFloor(raw, id => _kitRegistry.Find(id)?.Floor ?? FloorStyle.Random, FloorStyle);
		raw = TrackKitPlanning.ExpandPlanned(raw, id => _kitRegistry.Find(id)?.Planner ?? KitSpanPlanner.None, PlanKerbs);
		var warnings = new List<string>();
		raw.AddRange(PlanAutoPieces(raw, warnings));
		if (raw.Count == 0)
			return;
		List<KitPlacement> placements = TrackKitLayout.Validate(raw, _kitRegistry.KindOf, LapLength, warnings);
		var replaces = new List<(IReadOnlyList<string>, KitSide)>();
		foreach (KitPlacement p in placements)
			replaces.Add((_kitRegistry.Find(p.PieceId)?.Replaces, p.Side));
		ReplacedVisuals = KitVisuals.Collect(replaces, warnings);
		KitPlacements = placements;
		VisualSurface = BuildVisualSurface(placements);
		BuildCurveHolograms(placements);
		foreach (string warning in warnings)
			GD.PushWarning($"Track: '{Definition.DisplayName}': {warning}");
	}

	// Ambientación de la carrera (spec docs/circuito-luz-ambiente.md, 2.3 y 2.4): ForceAmbience, la de la carrera
	// anterior al REINTENTAR, la elegida en SELECT CIRCUIT o la sorteada (AmbienceResolver). Se guarda en GameSession
	// para que REINTENTAR repita la misma; la forzada no se guarda.
	private void ResolveAmbience()
	{
		if (!string.IsNullOrEmpty(ForceAmbience) && !AmbienceCatalog.IsKnown(ForceAmbience))
			GD.PushWarning($"Track: ForceAmbience '{ForceAmbience}' no existe; se ignora.");
		string[] circuitAmbiences = Definition.Ambiences ?? System.Array.Empty<string>();
		foreach (string id in circuitAmbiences)
		{
			if (!AmbienceCatalog.IsKnown(id))
				GD.PushWarning($"Track: '{Definition.DisplayName}': la ambientación '{id}' no existe; se ignora.");
		}

		AmbienceId = AmbienceResolver.Resolve(ForceAmbience, GameSession.Ambience, GameSession.AmbienceId,
			circuitAmbiences, new System.Random());
		if (!AmbienceCatalog.IsKnown(ForceAmbience))
			GameSession.AmbienceId = AmbienceId;

		string path = AmbienceCatalog.PathOf(AmbienceId);
		Ambience = ResourceLoader.Exists(path) ? GD.Load<TrackAmbience>(path) : null;
		if (Ambience == null)
			GD.PushError($"Track: no se encuentra la ambientación '{path}'.");
		GD.Print($"[Race] Ambience: {AmbienceId}");
	}

	// Las colocaciones de las piezas que van solas (ordenadas por Id: el mismo resultado en cada carrera) y sus avisos
	private List<KitPlacementInput> PlanAutoPieces(List<KitPlacementInput> declared, List<string> warnings)
	{
		var pieces = new List<(string Id, KitAutoPlace Auto)>();
		foreach (TrackPieceDef def in _kitRegistry.Defs.Values)
		{
			// Los postes de luz no son colocaciones del kit: BuildLightPosts
			if (def.AutoPlace is KitAutoPlace.None or KitAutoPlace.LightPosts)
				continue;
			// Puntuales y, de los túneles, también la pieza por tramos (spec circuito-tunel-wipeout, 4.2)
			if (def.Kind == KitPieceKind.Point || (def.AutoPlace == KitAutoPlace.Tunnels && def.Kind == KitPieceKind.Spans))
				pieces.Add((def.Id, def.AutoPlace));
		}
		pieces.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
		if (pieces.Count == 0)
			return new List<KitPlacementInput>();

		bool grid = pieces.Exists(p => p.Auto == KitAutoPlace.GridSlots);
		GridFields = grid
			? StartFinishLayout.GridFields(GridSlots, TrackWidth, GridSettings, LapLength, GridFieldAhead,
				GridFieldReferenceNose, TrackPlacement.NoseGap)
			: new List<GridFieldSpot>();
		bool checkpoints = pieces.Exists(p => p.Auto == KitAutoPlace.Checkpoints);
		List<KitPlacementInput> auto = StartFinishLayout.Plan(pieces, CheckpointDistances, GridFields);
		// Señal de cresta (spec circuito-cresta, 3.1): una franja en el labio de cada CrestWarnings
		bool crestBands = false;
		foreach ((string id, KitAutoPlace kind) in pieces)
		{
			if (kind != KitAutoPlace.Crests)
				continue;
			auto.AddRange(CrestBandLayout.Plan(id, CrestWarnings));
			crestBands = CrestWarnings.Count > 0;
		}
		auto.AddRange(PlanTunnelPieces(pieces, warnings));

		var others = new List<(string, float, float)>();
		foreach (KitPlacementInput p in declared)
		{
			if (_kitRegistry.Find(p.PieceId)?.Kind == KitPieceKind.Point)
				others.Add((p.PieceId, p.At, p.Lateral));
		}
		foreach (KitPlacementInput p in auto)
		{
			// Solo las puntuales (la pieza por tramos del túnel no tiene s ni lateral)
			if (_kitRegistry.Find(p.PieceId)?.Kind != KitPieceKind.Point)
				continue;
			KitAutoPlace kind = _kitRegistry.Find(p.PieceId)?.AutoPlace ?? KitAutoPlace.None;
			// La franja de cresta tiene sus propios avisos (CrestBandLayout.Check)
			if (kind != KitAutoPlace.Finish && kind != KitAutoPlace.Crests)
				others.Add((p.PieceId, p.At, p.Lateral));
			// Los emisores, verticales sobre la superficie en su lateral (con pendiente lateral no quedan en el aire)
			if (kind == KitAutoPlace.GridSlots)
			{
				FramePoint f = Frame.At(p.At);
				p.Height = Frame.PointAt(p.At, p.Lateral, 0f).Y - (f.Position.Y + f.PlanRight.Y * p.Lateral);
			}
		}
		StartFinishLayout.Check(pieces.Exists(p => p.Auto == KitAutoPlace.Finish),
			checkpoints ? CheckpointDistances : null, Tunnels, others, LapLength, TrackWidth, warnings);
		// La meta y los checkpoints cuentan aunque no sean del kit
		if (crestBands)
			CrestBandLayout.Check(CrestWarnings, CheckpointDistances, true, Tunnels, s => Frame.At(s).Slope, LapLength,
				TrackWidth, warnings);
		return auto;
	}

	// Túneles del kit (spec circuito-tunel-wipeout, 4.2 y 4.3): la pieza por tramos en la lista Tunnels (la primera por Id)
	// y, si la hay, las balizas de aproximación antes de cada boca. Sin túneles o sin la pieza, nada
	private List<KitPlacementInput> PlanTunnelPieces(List<(string Id, KitAutoPlace Auto)> pieces, List<string> warnings)
	{
		var result = new List<KitPlacementInput>();
		TrackPieceDef module = null;
		foreach ((string id, KitAutoPlace kind) in pieces)
		{
			TrackPieceDef def = _kitRegistry.Find(id);
			if (kind == KitAutoPlace.Tunnels && def?.Kind == KitPieceKind.Spans)
			{
				module = def;
				break;
			}
		}
		KitPlacementInput modules = module != null ? TrackKitPlanning.TunnelModules(module.Id, Tunnels) : null;
		if (modules == null)
			return result;
		result.Add(modules);
		KitManifest manifest = KitManifest.Parse(FileAccess.GetFileAsString(module.Manifest) ?? "");
		TunnelApex = manifest?.Section?.Apex ?? 0f;
		// Largo de la tapa de entrada (de su manifiesto): las balizas se cuentan desde su principio
		float capLength = manifest?.ByRole(KitManifestObject.CapIn)?.Length ?? 0f;

		var settings = TunnelBeaconSettings.Default;
		settings.Count = TunnelBeaconCount;
		settings.Spacing = TunnelBeaconSpacing;
		settings.MouthGap = TunnelBeaconMouthGap;
		List<float> spots = null;
		foreach ((string id, KitAutoPlace kind) in pieces)
		{
			if (kind != KitAutoPlace.Tunnels || _kitRegistry.Find(id)?.Kind != KitPieceKind.Point)
				continue;
			spots ??= TunnelBeaconLayout.Spots(Tunnels, capLength, CheckpointDistances, LapLength, settings, warnings);
			result.AddRange(TunnelBeaconLayout.Plan(id, spots, TrackWidth * 0.5f));
		}
		return result;
	}

	// Pantallas del marcador de la meta y de los pórticos (spec circuito-meta-salida, 3.3 y 6.1): sus materiales salen de
	// las fichas colocadas; el del cartel central se duplica por pórtico (cada uno enseña su checkpoint), en el orden de
	// las colocaciones, que es el de carrera
	private void BuildScreens(Node3D kit)
	{
		Material board = null, left = null, right = null, center = null;
		foreach (KitPlacement p in KitPlacements)
		{
			TrackPieceDef def = _kitRegistry.Find(p.PieceId);
			if (def?.Materials == null)
				continue;
			board ??= MaterialNamed(def, BoardScreenMaterial);
			left ??= MaterialNamed(def, GantryScreenLeft);
			right ??= MaterialNamed(def, GantryScreenRight);
			center ??= MaterialNamed(def, GantryScreenCenter);
		}
		BuildStartFinishKit(kit);
		if (board == null && left == null && right == null && center == null)
			return;
		var centers = new List<Material>();
		if (center != null)
		{
			foreach (Node child in kit.GetChildren())
			{
				if (child is not MeshInstance3D mi || mi.Mesh == null)
					continue;
				for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
				{
					if (mi.Mesh.SurfaceGetMaterial(i) != center)
						continue;
					var own = (Material)center.Duplicate();
					mi.SetSurfaceOverrideMaterial(i, own);
					centers.Add(own);
				}
			}
		}
		_screens = new KitScreens(BoardLastHighlightTime)
		{
			Name = "Screens",
			CountdownGoTime = StartLightsFlashDuration,
			PassTime = CheckpointPanelTime
		};
		AddChild(_screens);
		_screens.Build(DisplayName, board, left, right, centers);
	}

	// Destellos de la torre y los pórticos y columnas del semáforo (spec circuito-meta-salida, 3.4, 4.2 y 6.3): las mallas
	// de las piezas puntuales se llaman Kit_<pieza>_point<n> y van en el orden de las colocaciones (el de carrera)
	private void BuildStartFinishKit(Node3D kit)
	{
		var tower = new List<GeometryInstance3D>();
		var gantries = new List<GeometryInstance3D>();
		ShaderMaterial lamps = null;
		foreach (Node child in kit.GetChildren())
		{
			if (child is not MeshInstance3D mi)
				continue;
			string name = mi.Name;
			if (name.StartsWith(PointMeshPrefix(TowerPiece)))
				tower.Add(mi);
			else if (name.StartsWith(PointMeshPrefix(GantryPiece)))
				gantries.Add(mi);
		}
		TrackPieceDef lights = _kitRegistry.Find(LightsPiece);
		if (lights?.Materials != null)
			lamps = MaterialNamed(lights, LampsMaterial) as ShaderMaterial;
		if (tower.Count == 0 && gantries.Count == 0 && lamps == null)
			return;
		_startFinish = new StartFinishKit
		{
			Name = "StartFinishKit",
			FinishFlashTime = FinishFlashDuration,
			CheckpointFlashTime = CheckpointFlashDuration
		};
		AddChild(_startFinish);
		_startFinish.Build(tower, gantries, lamps);
		if (tower.Count > 0)
		{
			_cheers = new FinishCheers(FinishCheerTime) { Name = "FinishCheers" };
			AddChild(_cheers);
			_cheers.Build(Frame);
		}
	}

	private const string TowerPiece = "start_finish_tower";
	private const string GantryPiece = "checkpoint_gantry";
	private const string LightsPiece = "start_lights_f1";
	private const string EmitterPiece = "grid_force_field";
	private const string LampsMaterial = "M_LightsLamp";
	private const string EmitterLightMaterial = "M_EmitterLight";

	private static string PointMeshPrefix(string pieceId) => $"Kit_{pieceId}_point";

	// Salida (RACE): el semáforo y la cuenta del marcador siguen la secuencia; sin llamar (TIME TRIAL), apagados
	public void SetKitStartSequence(StartSequence sequence)
	{
		_startFinish?.SetStartSequence(sequence);
		_screens?.SetStartSequence(sequence);
	}

	// Cruzas tú la meta: destello naranja suave (decisión del usuario, en lugar del blanco de 3.4)
	public void FlashKitFinishPlayer() => _startFinish?.FlashFinish(Palette.FinishFlashPlayer, PlayerFinishFlashStrength);

	// Cruza un rival la meta: ánimo holográfico nuevo bajo el brazo y destello de su color
	public void CheerKitFinish()
	{
		if (_cheers == null)
			return;
		_cheers.Cross();
		_startFinish?.FlashFinish(FinishCheers.ColorOf(_cheers.LastColor), 1f);
	}

	// Una nave cruza el pórtico index (6.3): destello de la pieza

	public void FlashKitCheckpoint(int index) => _startFinish?.FlashCheckpoint(index);

	// Una nave cierra el sector del pórtico index (6.3): su paso en el cartel central
	public void ShowKitCheckpointPass(int index, bool isPlayer, string nickname, int sectorIndex, double time,
		double? previousBest) => _screens?.ShowPass(index, isPlayer, nickname, sectorIndex, time, previousBest);

	private const string BoardScreenMaterial = "M_BoardScreen";
	private const string GantryScreenLeft = "M_GantryScreenL";
	private const string GantryScreenRight = "M_GantryScreenR";
	private const string GantryScreenCenter = "M_GantryScreenC";

	private static Material MaterialNamed(TrackPieceDef def, string name) =>
		def.Materials.TryGetValue(name, out Material m) ? m : null;

	// Datos del jugador para las pantallas del kit, cada frame (sin pantallas, nada). laps ≤ 0: sin límite; position 0:
	// sin posición; lapTime: tu vuelta en curso; record: el de la pista
	public void SetKitPlayer(int lap, int laps, int position, double? last, double? best, double lapTime, double? record) =>
		_screens?.SetPlayer(lap, laps, position, last, best, lapTime, record);

	// Una nave cruza la franja de cresta "band" por "lateral" (spec circuito-cresta, 4.4)
	public void CrossKitCrest(int band, float lateral) => _crestBands?.Cross(band, lateral);

	// Campos de fuerza de la parrilla (spec circuito-meta-salida, 5.1): solo en RACE, con el puesto del jugador. Sin la
	// pieza del emisor, nada
	public void ShowGridFields(int playerPosition, StartSequence sequence)
	{
		if (GridFields.Count == 0 || _gridFields != null)
			return;
		TrackPieceDef emitter = _kitRegistry?.Find(EmitterPiece);
		_gridFields = new GridForceFields
		{
			Name = "GridForceFields",
			DissolveTime = GridFieldDissolveTime,
			EmitterFadeTime = GridEmitterFadeTime,
			EmitterLight = emitter?.Materials != null ? MaterialNamed(emitter, EmitterLightMaterial) as ShaderMaterial : null
		};
		AddChild(_gridFields);
		_gridFields.Build(Frame, GridFields, playerPosition, sequence);
	}

	// Señales de cresta (spec circuito-cresta, 3): las colocaciones de las piezas con escena propia que van en las crestas
	private void BuildCrestBands()
	{
		var bands = new List<KitPlacement>();
		TrackPieceDef def = null;
		foreach (KitPlacement p in KitPlacements)
		{
			TrackPieceDef d = _kitRegistry.Find(p.PieceId);
			if (d == null || !d.IsScenePiece || d.AutoPlace != KitAutoPlace.Crests)
				continue;
			def ??= d;
			if (d == def)
				bands.Add(p);
		}
		if (bands.Count == 0)
			return;
		var indices = new List<int>(bands.Count);
		foreach (KitPlacement p in bands)
			indices.Add(CrestBandLayout.LipIndex(_cumulative, Centerline.Count, p.At));
		CrestBandIndices = indices;
		_crestBands = new CrestBands
		{
			Name = "CrestBands", Bottom = CrestBandBottom, CellWidth = CrestBandCellWidth, RowHeight = CrestBandRowHeight,
			RowGap = CrestBandRowGap, Stroke = CrestBandStroke, PulseWidth = CrestBandPulseWidth,
			Brightness = CrestBandBrightness, RateFar = CrestBandRateFar, RateNear = CrestBandRateNear,
			NearDistance = CrestBandNearDistance, FlashDuration = CrestBandFlashTime, RippleDuration = CrestBandRippleTime,
			RippleSpeed = CrestBandRippleSpeed, RippleWidth = CrestBandRippleWidth
		};
		AddChild(_crestBands);
		_crestBands.Build(this, bands, def);
	}

	// Chevrons holográficos y tramos naranjas (15.1): en los avisos de curva, en los lados de las piezas que los llevan
	private void BuildCurveHolograms(List<KitPlacement> placements)
	{
		bool left = false, right = false;
		foreach (KitPlacement p in placements)
		{
			if (_kitRegistry.Find(p.PieceId)?.CurveHolograms != true)
				continue;
			left |= KitSides.Covers(p.Side, KitSide.Left);
			right |= KitSides.Covers(p.Side, KitSide.Right);
		}
		if (!left && !right)
			return;
		List<ChevronSpot> spots = CurveChevronLayout.Layout(CurveWarnings, span => TrackElementShapes.SignedTurn(Frame, span),
			KitChevronSpacing);
		spots.RemoveAll(c => c.Side == KitSide.Left ? !left : !right);
		HologramPanels = HologramLayout.Layout(spots, TrackWidth * 0.5f);
		CurveOrange = CurveOrangeSpans.FromWarnings(CurveWarnings, span => TrackElementShapes.SignedTurn(Frame, span), LapLength,
			CurveOrangeFade);
	}

	// Los tramos de las piezas de piano (las del planificador de pianos, con Spans o sin ellos), por lado
	private TrackVisualSurface BuildVisualSurface(List<KitPlacement> placements)
	{
		var kerbs = new List<KerbSpan>();
		foreach (KitPlacement p in placements)
		{
			if (_kitRegistry.Find(p.PieceId)?.Planner != KitSpanPlanner.Kerbs)
				continue;
			foreach (TrackSpan span in p.Spans)
				kerbs.Add(new KerbSpan(span.Start, span.End, p.Side));
		}
		return kerbs.Count == 0 ? TrackVisualSurface.Empty : new TrackVisualSurface(kerbs, TrackWidth * 0.5f, LapLength);
	}

	private IReadOnlyList<KerbSpan> PlanKerbs()
	{
		var settings = new KerbPlannerSettings
		{
			MinCurvature = 1f / Mathf.Max(1f, KerbMinRadius), MinCurveLength = KerbMinCurveLength, MergeGap = KerbMergeGap,
			MinKerb = KerbMin
		};
		return KerbPlanner.Plan(s => Frame.At(s).PlanTangent, LapLength, settings);
	}

	// Túneles, avisos de curva y crestas del TrackDefinition: lo que no vale se ignora con aviso en consola
	private void ValidateElements()
	{
		var warnings = new List<string>();
		Tunnels = TrackElementValidation.ValidateSpans(ToNumerics(Definition.Tunnels), LapLength, "Tunnels", MinTunnelLength, warnings);
		CurveWarnings = TrackElementValidation.ValidateSpans(ToNumerics(Definition.CurveWarnings), LapLength, "CurveWarnings", 0f, warnings);
		CrestWarnings = TrackElementValidation.ValidateCrests(Definition.CrestWarnings ?? System.Array.Empty<float>(), LapLength, warnings);
		TrackElementValidation.CheckCrestsNearTunnels(CrestWarnings, Tunnels, CrestTunnelMargin, warnings);
		foreach (string warning in warnings)
			GD.PushWarning($"Track: '{Definition.DisplayName}': {warning}");
	}

	// ---------------------------------------------------------------
	// Eje del circuito: punto más cercano, recolocación y barreras
	// ---------------------------------------------------------------

	// Recolocación: en el punto del eje más cercano, centrada, a la altura de vuelo sobre la superficie y
	// mirando en el sentido de la marcha
	public void GetRespawn(Vector3 position, out Vector3 shipPosition, out float yaw)
	{
		TrackPlacement.Respawn(Frame, new NVec3(position.X, position.Y, position.Z), ShipHover, out NVec3 p, out yaw);
		shipPosition = ToGodot(p);
	}

	// Brillo del tramo de barrera naranja de las crestas (latido; lo pasa TrackElements cada frame)
	public void SetCrestBarrierBrightness(float brightness)
	{
		_barrierMaterial?.SetShaderParameter(SnCrestBeat, brightness);
	}

	// Pasa el destello actual al shader de la barrera (no rehace la malla)
	// Destellos de la barrera de todas las naves (la del jugador y las de los rivales): como mucho MaxBarrierFlashes
	public const int MaxBarrierFlashes = 8;
	private readonly Vector3[] _leftFlashes = new Vector3[MaxBarrierFlashes];
	private readonly Vector3[] _rightFlashes = new Vector3[MaxBarrierFlashes];

	// count: cuántas del array valen (sin listas nuevas cada paso). La barrera de líneas pinta las de todas; la del kit, la
	// más fuerte de cada lado, con su luz real (spec circuito-suelo-pianos-barrera, 8.1)
	public void SetBarrierFlashes(BarrierFlash[] flashes, int count)
	{
		if (_kitUniforms != null || _flashLights != null)
		{
			for (int side = 0; side < 2; side++)
			{
				var bs = (BarrierSide)side;
				BarrierFlash.Strongest(flashes, count, bs, out float center, out float radius, out float peak);
				_kitUniforms?.SetFlash(bs, center, radius, peak);
				_flashLights?.Set(bs, center, peak);
			}
		}

		if (_barrierMaterial == null)
			return;

		System.Array.Clear(_leftFlashes);
		System.Array.Clear(_rightFlashes);
		int n = System.Math.Min(System.Math.Min(count, flashes?.Length ?? 0), MaxBarrierFlashes);
		for (int i = 0; i < n; i++)
		{
			_leftFlashes[i] = FlashUniform(flashes[i], BarrierSide.Left);
			_rightFlashes[i] = FlashUniform(flashes[i], BarrierSide.Right);
		}
		_barrierMaterial.SetShaderParameter(SnLeftFlash, _leftFlashes);
		_barrierMaterial.SetShaderParameter(SnRightFlash, _rightFlashes);
	}

	private static Vector3 FlashUniform(BarrierFlash flash, BarrierSide side)
	{
		if (flash == null || !flash.IsActive(side))
			return Vector3.Zero;
		return new Vector3(flash.Center(side), flash.Radius(side), flash.Peak(side));
	}

	private static Vector3 ToGodot(NVec3 v) => new(v.X, v.Y, v.Z);

	// ---------------------------------------------------------------
	// Parrilla de salida
	// ---------------------------------------------------------------

	public GridSettings GridSettings => new()
	{
		FirstDistance = GridFirstDistance,
		RowSpacing = GridRowSpacing,
		EvenOffset = GridEvenOffset,
		LateralFraction = GridLateralPercent / 100f
	};

	// Dónde colocar la nave en la marca de la posición 1..GridSlots: centrada en la marca,
	// con el morro (a noseDistance del origen de la nave) justo detrás de la línea transversal,
	// mirando en el sentido de la marcha, a la altura de vuelo sobre la superficie.
	public void GetGridStart(int position, float noseDistance, out Vector3 shipPosition, out float yaw)
	{
		TrackPlacement.GridStart(Frame, position, noseDistance, TrackWidth, GridSettings, ShipHover, out NVec3 p, out yaw);
		shipPosition = ToGodot(p);
	}

	// Salida lanzada (TIME TRIAL): sobre el eje del circuito, centrada en la pista, "distance" metros
	// antes de la meta (medidos sobre la línea central) y mirando en el sentido de la marcha.
	public void GetFlyingStart(float distance, out Vector3 shipPosition, out float yaw)
	{
		TrackPlacement.FlyingStart(Frame, distance, ShipHover, out NVec3 p, out yaw);
		shipPosition = ToGodot(p);
	}

	// Centro de la nave colocada en la marca de la posición 1..GridSlots (como GetGridStart): distancia sobre
	// el eje desde la meta y lateral sobre la superficie. Para el marco de luz de cada puesto.
	public void GetGridSlotCenter(int position, float noseDistance, out float distance, out float lateral)
	{
		const float NoseGap = 0.5f;
		GridSlot slot = GridLayout.Slot(position, TrackWidth, GridSettings);
		distance = LapLength - slot.Distance - (noseDistance + NoseGap);
		lateral = slot.Lateral;
	}

	// Eje de un circuito en coordenadas de System.Numerics, sin montar la escena (spline cerrada, empezando en la meta)
	public static List<System.Numerics.Vector3> BuildCenterline(TrackDefinition definition, float trackY)
	{
		var control = new List<System.Numerics.Vector2>(definition.ControlPoints.Length);
		foreach (Vector2 px in definition.ControlPoints)
			control.Add(new System.Numerics.Vector2(px.X, px.Y));

		var center = new System.Numerics.Vector2(definition.ImageCenter.X, definition.ImageCenter.Y);
		return CenterlineBuilder.Build(control, center, definition.MetersPerPixel, definition.Clockwise, trackY);
	}

	// Marco 3D de un circuito sin montar la escena: su eje en planta más los perfiles de altura y peralte.
	// Las claves que no valen (fuera de la vuelta o desordenadas) se ignoran con un aviso en warnings.
	public static TrackFrame BuildFrame(TrackDefinition definition, float trackY, ICollection<string> warnings = null)
	{
		List<NVec3> plan = BuildCenterline(definition, trackY);
		float lap = CenterlineBuilder.CumulativeDistances(plan)[plan.Count];
		var elevation = new TrackProfile(ToNumerics(definition.ElevationKeys), lap, warnings, "ElevationKeys");
		var bank = new TrackProfile(ToNumerics(definition.BankKeys), lap, warnings, "BankKeys");
		return new TrackFrame(plan, elevation, bank);
	}

	// Firma del trazado (fantasmas): puntos del eje con su altura, ancho y, solo si lo hay, el peralte
	public static string ComputeSignature(TrackFrame frame, float trackWidth)
	{
		return TrackSignature.Compute(frame.Points, trackWidth, frame.SampleBanks);
	}

	private static List<System.Numerics.Vector2> ToNumerics(Vector2[] keys)
	{
		var list = new List<System.Numerics.Vector2>();
		if (keys != null)
		{
			foreach (Vector2 k in keys)
				list.Add(new System.Numerics.Vector2(k.X, k.Y));
		}
		return list;
	}

	private Vector3 TangentAt(int i)
	{
		int n = Centerline.Count;
		return (Centerline[(i + 1) % n] - Centerline[(i - 1 + n) % n]).Normalized();
	}

	// Derecha en planta en una muestra de la línea central
	public Vector3 RightAt(int i)
	{
		return TangentAt(i).Cross(Vector3.Up).Normalized();
	}

	// Índice de la muestra de la línea central más cercana a una posición (en el plano XZ).
	// Supone que el nodo Track está en el origen sin rotar ni escalar.
	public int NearestIndex(Vector3 position)
	{
		return Frame.NearestIndex(position.X, position.Z);
	}

	// ---------------------------------------------------------------
	// Geometría
	// ---------------------------------------------------------------

	private void Line(Vector3 a, Vector3 b, Color c)
	{
		_verts.Add(a);
		_colors.Add(c);
		_verts.Add(b);
		_colors.Add(c);
	}

	// Punto de la superficie a "lateral" m del eje (y "height" m por encima, a lo largo de N)
	private static Vector3 Surface(in FramePoint f, float lateral, float height = 0f) => ToGodot(f.PointAt(lateral, height));

	// Suelo (spec docs/elementos-circuito.md, 2, diseño 0): bordes cian continuos, dos carriles azules discontinuos
	// a ±1/3 del medio ancho (LaneDashLength m cada LaneDashPeriod m), línea central azul continua y una transversal
	// de borde a borde cada RungSpacing m, azul más tenue. Siguen la altura y se ladean con el peralte.
	// Solo visual: la firma no cambia.
	private void BuildTrackLines()
	{
		int n = Centerline.Count;
		float hw = TrackWidth * 0.5f;
		Color lane = Dim(Palette.TrackLane, LaneOpacity);

		for (int i = 0; i < n; i++)
		{
			int j = (i + 1) % n;
			Line(Surface(_samples[i], -hw), Surface(_samples[j], -hw), Palette.TrackEdge);
			Line(Surface(_samples[i], hw), Surface(_samples[j], hw), Palette.TrackEdge);
			Line(Surface(_samples[i], 0f), Surface(_samples[j], 0f), lane);
		}

		// Carriles: cada trazo se parte en tramos de ~1 m para que siga la curva y la altura
		const float DashStep = 1f;
		float period = Mathf.Max(1f, LaneDashPeriod);
		float dash = Mathf.Clamp(LaneDashLength, 0.1f, period);
		for (float d = 0f; d < LapLength - 0.5f; d += period)
		{
			float end = Mathf.Min(d + dash, LapLength);
			int pieces = Mathf.Max(1, Mathf.CeilToInt((end - d) / DashStep));
			for (int k = 0; k < pieces; k++)
			{
				FramePoint a = Frame.At(d + (end - d) * k / pieces);
				FramePoint b = Frame.At(d + (end - d) * (k + 1) / pieces);
				Line(Surface(a, -hw / 3f), Surface(b, -hw / 3f), lane);
				Line(Surface(a, hw / 3f), Surface(b, hw / 3f), lane);
			}
		}

		Color rung = Dim(Palette.TrackRung, RungOpacity);
		float spacing = Mathf.Max(1f, RungSpacing);
		for (float d = 0f; d < LapLength - 0.5f; d += spacing)
		{
			FramePoint f = Frame.At(d);
			Line(Surface(f, -hw), Surface(f, hw), rung);
		}
	}

	// Color multiplicado por una opacidad (opaco: la "opacidad" se aplica oscureciendo el color)
	private static Color Dim(Color c, float k) => new(c.R * k, c.G * k, c.B * k, 1f);

	// Barreras: un muro a cada lado, a BarrierOffset del eje, con una franja cian arriba y otra abajo y un
	// relleno ligero entre ellas (línea media y verticales azules). Las horizontales siguen el eje con la
	// misma resolución que el borde; la base y el remate son gruesos (dos líneas a BarrierThickGap, hacia
	// dentro de la franja). Verticales y travesaños, repartidos por igual en la vuelta (BarrierGeometry).
	// Las alturas se miden a lo largo de N: el muro es perpendicular a la superficie y se ladea con el peralte.
	// Malla aparte con su shader para el destello.
	// Cresta (spec docs/elementos-circuito.md, 9.3): de CrestBarrierHalfLength m antes a otros tantos después de cada
	// cresta señalizada, la barrera se dibuja en naranja (no encima de la cian: la sustituye), con una segunda
	// línea de remate CrestBarrierRaise m más arriba y las verticales subiendo hasta ella. Esas líneas llevan
	// UV2.x = 1 para que el shader les aplique el latido.
	private ArrayMesh BuildBarrierMesh()
	{
		var verts = new List<Vector3>();
		var colors = new List<Color>();
		var uvs = new List<Vector2>();
		var uv2s = new List<Vector2>();

		void Add(Vector3 a, float da, Vector3 b, float db, float side, Color c, bool crest = false)
		{
			verts.Add(a);
			verts.Add(b);
			colors.Add(c);
			colors.Add(c);
			uvs.Add(new Vector2(da, side));
			uvs.Add(new Vector2(db, side));
			Vector2 flag = crest ? Vector2.Right : Vector2.Zero;
			uv2s.Add(flag);
			uv2s.Add(flag);
		}

		bool InCrest(float d) => TrackElementShapes.InCrestBarrier(d, CrestWarnings, CrestBarrierHalfLength, LapLength);
		Color CrestColor(Color c) => new(Palette.CrestBarrier, c.A);

		int n = Centerline.Count;
		float offset = BarrierOffset;
		BarrierLineHeights h = BarrierGeometry.LineHeights(BarrierHeight, BarrierBottomBand, BarrierTopBand, BarrierMiddleLine);
		float[] posts = BarrierGeometry.PostDistances(LapLength, BarrierPostSpacing);

		var horizontals = new (float Height, Color Color)[]
		{
			(h.Base, Palette.BarrierBand),
			(h.Base + BarrierThickGap, Palette.BarrierBand),
			(h.BottomBandTop, Palette.BarrierBandInner),
			(h.Middle, Palette.BarrierFill),
			(h.TopBandBottom, Palette.BarrierBandInner),
			(h.Top - BarrierThickGap, Palette.BarrierBand),
			(h.Top, Palette.BarrierBand)
		};
		var verticals = new (float From, float To, Color Color)[]
		{
			(h.Base, h.BottomBandTop, Palette.BarrierBandTie),
			(h.BottomBandTop, h.TopBandBottom, Palette.BarrierPost),
			(h.TopBandBottom, h.Top, Palette.BarrierBandTie)
		};

		foreach (float sign in new[] { -1f, 1f })
		{
			// El lado que sustituye una pieza del kit no se dibuja (barrier_lines_left / barrier_lines_right)
			if (ReplacedVisuals.Contains(sign > 0f ? KitVisuals.BarrierLinesRight : KitVisuals.BarrierLinesLeft))
				continue;
			float side = sign > 0f ? 1f : 0f;
			float lateral = sign * offset;

			for (int i = 0; i < n; i++)
			{
				int j = (i + 1) % n;
				// El tramo del cierre llega a la vuelta completa (no a 0) para que la distancia sea continua
				float da = _cumulative[i];
				float db = _cumulative[i + 1];
				bool crest = InCrest((da + db) * 0.5f);

				foreach (var line in horizontals)
				{
					Color c = crest ? CrestColor(line.Color) : line.Color;
					Add(Surface(_samples[i], lateral, line.Height), da, Surface(_samples[j], lateral, line.Height), db, side, c, crest);
				}
				if (crest)
				{
					float raised = h.Top + CrestBarrierRaise;
					Add(Surface(_samples[i], lateral, raised), da, Surface(_samples[j], lateral, raised), db, side, Palette.CrestBarrier, true);
				}
			}

			foreach (float d in posts)
			{
				FramePoint f = Frame.At(d);
				bool crest = InCrest(d);
				foreach (var line in verticals)
				{
					Color c = crest ? CrestColor(line.Color) : line.Color;
					Add(Surface(f, lateral, line.From), d, Surface(f, lateral, line.To), d, side, c, crest);
				}
				if (crest)
					Add(Surface(f, lateral, h.Top), d, Surface(f, lateral, h.Top + CrestBarrierRaise), d, side, CrestColor(Palette.BarrierBandTie), true);
			}
		}

		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
		arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
		arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
		arrays[(int)Mesh.ArrayType.TexUV2] = uv2s.ToArray();

		var mesh = new ArrayMesh();
		_barrierMaterial = new ShaderMaterial { Shader = new Shader { Code = BarrierShaderCode } };
		_barrierMaterial.SetShaderParameter(SnLapLength, LapLength);
		_barrierMaterial.SetShaderParameter(SnFlashColor, new Vector3(Palette.BarrierFlash.R, Palette.BarrierFlash.G, Palette.BarrierFlash.B));
		_barrierMaterial.SetShaderParameter(SnFlashGlow, FlashGlow);
		// Las dos barreras sustituidas: malla sin superficies (el material queda para el destello, sin efecto)
		if (verts.Count == 0)
			return mesh;
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arrays);
		mesh.SurfaceSetMaterial(0, _barrierMaterial);
		return mesh;
	}

	// Checkpoints repartidos a distancias iguales a lo largo del circuito (sin contar la meta, que está en
	// FinishIndex). Sus índices quedan guardados, en orden de carrera, en CheckpointIndices, y sus distancias
	// en CheckpointDistances. Sus pórticos los dibuja TrackElements.
	private void FindCheckpoints()
	{
		CheckpointIndices.Clear();
		CheckpointDistances.Clear();

		var numerics = Centerline.ConvertAll(p => new System.Numerics.Vector3(p.X, p.Y, p.Z));
		foreach (int index in CenterlineBuilder.CheckpointIndices(numerics, CheckpointCount))
		{
			CheckpointIndices.Add(index);
			CheckpointDistances.Add(_cumulative[index]);
		}
	}
}
