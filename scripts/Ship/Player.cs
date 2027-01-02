using Godot;
using Vectory.Audio;
using Vectory.Autopilot;
using Vectory.Circuit;
using Vectory.Contact;
using Vectory.Core;
using Vectory.Effects;
using Vectory.Game;
using Vectory.Settings;
using NVec2 = System.Numerics.Vector2;

namespace Vectory.Ship;

// Nave del jugador. Este nodo solo CONECTA piezas: lee el teclado, le pasa la entrada a la física de cada paso
// (ShipPhysics: boost, dinámica, barreras y capa vertical), mueve el cuerpo en Godot, actualiza la nave visual y
// las cámaras (con la sacudida de CameraShake), y le dice a la sesión de carrera (RaceSession) dónde está para
// contar vueltas. Las reglas viven en las clases puras.
// Los daños (solo RACE) le llegan desde Main como factores de punta y giro, boost permitido o no y
// nivel de parpadeo de las aristas (EdgeFlicker); la nave no conoce los puntos ni las reglas del daño.
//
// Solo acepta input con la carrera en marcha (RaceSession.CanDrive): en la cuenta atrás la nave
// está quieta y el boost no recarga; al terminar se suelta todo y la nave se para sola.
//
// El derrape (spec docs/conduccion-avanzada.md) vive en ShipDynamics; la inclinación visual en ShipBank.
// Los efectos de cámara (spec docs/camara.md: inclinación de la cabina, vibración y reacción al boost)
// viven en CockpitBank, CameraVibration y BoostCameraEffect; aquí solo se aplican a las dos cámaras.
//
// Pista 3D (spec docs/pista-3d.md): la dinámica sigue en planta, sin cambiar sus reglas; encima va la capa
// vertical (ShipVertical: en el suelo pegada a la superficie, despegue en crestas, vuelo y aterrizaje), la
// orientación con la pista (ShipAttitude: cabeceo y ladeo sobre el rumbo, en el nodo Player, así la cabina
// va con ella), el efecto de la pendiente (SlopeEffect) y el agarre por peralte (BankGrip). En el aire se
// usa ShipDynamics.StepAirborne. En pista plana todo da exactamente lo mismo que antes.
//
// W / Flecha arriba: acelerar    S / Flecha abajo: frenar (también corta el impulso del boost)
// A,D / Flechas izq.-der.: girar
// Espacio (acción "drift") + girar: derrapar    Shift (acción "boost"): gastar una carga de boost
// C: alternar cabina / tercera persona
//
// Destruida (spec docs/naves-13-destruccion.md), deja de conducirse: la mueve DestroyedBody y se ve desde fuera (Destroy).
public partial class Player : CharacterBody3D, IContactShip
{
	// Nombres de acciones y de parámetros de shader creados una vez: con un texto, cada llamada crea un StringName
	// nuevo (con finalizador), y en cada frame eso alargaba las pausas del recolector de .NET
	private static readonly StringName SnAccelerate = "accelerate";
	private static readonly StringName SnBoost = "boost";
	private static readonly StringName SnBrake = "brake";
	private static readonly StringName SnCamera = "camera";
	private static readonly StringName SnLights = "lights";
	private static readonly StringName SnDrift = "drift";
	private static readonly StringName SnSteerLeft = "steer_left";
	private static readonly StringName SnSteerRight = "steer_right";

	// Misma conversión que usa el HUD para mostrar la velocidad
	private const float KmhPerMs = 3.6f;

	// La nave en uso: su conducción y su forma salen solo de aquí (spec docs/naves-1-definicion.md)
	public ShipDefinition Definition { get; } = ShipDefinitions.Resolve(GameSession.ShipDesignId, message => GD.PushWarning(message));

	// Perfil técnico y visual que manda el panel de ajuste, en lugar de los de la definición (solo en pruebas)
	private ShipTuning? _labTuning;
	private ShipVisualProfile _labVisual;

	// Bloque GLOBAL del panel de ajuste (spec docs/circuito-amber-1-trazado.md, 4): lo pone Main en depuración; null = sin
	// él. Se lee cada vez, así que un cambio vale al momento. Solo para tu nave: ni los rivales ni el piloto lo llevan
	public GlobalTuning Global { get; set; }

	// La conducción de hoy, sin GLOBAL: la del piloto automático
	private ShipTuning TodayTechnical => _labTuning ?? Definition.Technical;

	private ShipTuning Technical => Global == null ? TodayTechnical : Global.Apply(TodayTechnical);

	// De este perfil salen el encuadre exterior y el ancho de colisión. La caja física y la colocación siguen saliendo
	// de Definition.
	private ShipVisualProfile ExteriorVisual => _labVisual ?? Definition.Visual;

	// Puede llevar ventaja de un GLOBAL recién quitado: va más rápido que la punta de hoy (con 1 % de margen) o con un
	// boost en marcha, que conserva la ganancia con la que empezó
	public bool HasGlobalAdvantage => Boost.IsImpulseActive || Speed > TodayTechnical.MaxSpeed * 1.01f;

	// Velocidad punta de la nave, sin daños (m/s)
	public float MaxSpeed => Technical.MaxSpeed;

	// --- Ajustes comunes a todas las naves: se editan en el Inspector (agrupados) ---
	[ExportGroup("Boost")]
	[Export] public int BoostMaxCharges = BoostTuning.DefaultMaxCharges;
	[Export] public int BoostInitialCharges = ShipPhysicsDefaults.BoostInitialCharges;
	[Export] public float BoostRechargeTime = ShipPhysicsDefaults.BoostRechargeTime;   // segundos para ganar una carga
	[Export] public float BoostSpeedGain = BoostTuning.DefaultSpeedGainKmh;     // km/h que suma cada carga
	[Export] public float BoostRampTime = ShipPhysicsDefaults.BoostRampTime;      // segundos de subida (en los que se reparte el impulso)
	[Export] public float BoostHoldTime = ShipPhysicsDefaults.BoostHoldTime;      // segundos que se mantiene la velocidad alcanzada
	[Export] public float BoostCooldown = ShipPhysicsDefaults.BoostCooldown;      // segundos entre usos

	[ExportGroup("Derrape")]
	[Export] public float DriftEnterSpeed = ShipPhysicsDefaults.DriftEnterSpeed;      // km/h mínimos para entrar en derrape
	[Export] public float DriftExitSpeed = ShipPhysicsDefaults.DriftExitSpeed;        // km/h por debajo de los que se sale
	[Export(PropertyHint.Range, "0,1,0.01")] public float DriftGrip = ShipPhysicsDefaults.DriftGrip;                 // agarre lateral en derrape
	[Export(PropertyHint.Range, "0,1,0.01")] public float DriftCountersteerGrip = ShipPhysicsDefaults.DriftCountersteerGrip;   // agarre contravolanteando
	[Export] public float DriftTurnMultiplier = ShipPhysicsDefaults.DriftTurnMultiplier;  // giro del rumbo en derrape
	[Export] public float DriftFixedLoss = ShipPhysicsDefaults.DriftFixedLoss;        // km/h que se pierden cada segundo derrapando
	[Export] public float DriftSlipLoss = ShipPhysicsDefaults.DriftSlipLoss;          // km/h por segundo extra al ángulo máximo
	[Export(PropertyHint.Range, "0,1,0.01")] public float DriftAcceleration = ShipPhysicsDefaults.DriftAcceleration;       // aceleración con W en derrape
	[Export] public float DriftMaxSlipAngle = ShipPhysicsDefaults.DriftMaxSlipAngle;  // grados de deslizamiento máximo
	[Export] public float DriftGripRecoveryTime = ShipPhysicsDefaults.DriftGripRecoveryTime;  // segundos para volver al agarre normal al salir

	[ExportGroup("Inclinación")]
	[Export] public float BankMaxNormal = 25f;   // grados a giro máximo y velocidad punta
	[Export] public float BankMaxDrift = 20f;    // grados en derrape
	[Export] public float BankSmoothing = 0.15f; // constante de tiempo del suavizado (s)

	[ExportGroup("Efectos de cámara")]
	[Export(PropertyHint.Range, "0,1,0.01")] public float CockpitBankFactor = 0.4f;   // inclinación de la cabina respecto a la de la nave (0 = no se inclina)
	[Export] public float CockpitBankMax = 8f;            // grados
	[Export] public float CockpitBankSmoothing = 0.35f;   // constante de tiempo del suavizado (s)
	[Export(PropertyHint.Range, "0,1,0.01")] public float VibrationThreshold = 0.85f;   // fracción de la punta desde la que vibra
	[Export] public float VibrationAmplitudeCockpit = 0.03f;    // m
	[Export] public float VibrationAmplitudeChase = 0.018f;    // m
	[Export] public float VibrationBoostMultiplier = 1.5f;
	[Export] public float VibrationFrequency = 8f;              // Hz base
	[Export] public float VibrationSmoothing = 0.2f;            // constante de tiempo de la intensidad (s)
	[Export] public float BoostFovExtra = 8f;                   // grados sobre el FOV base de cada cámara
	[Export] public float BoostPushCockpit = 0.05f;             // m hacia atrás
	[Export] public float BoostPushChase = 0.6f;                // m hacia atrás
	[Export] public float BoostEffectEnterTime = 0.25f;         // s
	[Export] public float BoostEffectExitTime = 0.5f;           // s
	[Export(PropertyHint.Range, "0,1,0.01")] public float CockpitTrackBankFactor = 1f;   // peralte de la pista que se ve en cabina (1 = completo)

	[ExportGroup("Vuelo")]
	[Export] public float Gravity = ShipPhysicsDefaults.Gravity;   // m/s², hacia abajo en el mundo (ajustado en pista; la spec proponía 6)
	[Export(PropertyHint.Range, "0,1,0.01")] public float AirTurn = ShipPhysicsDefaults.AirTurn;   // giro en el aire respecto al normal
	[Export] public float AirMaxPitch = 20f;             // grados de inclinación máxima del morro en el aire
	[Export] public float AirAttitudeSmoothing = 0.3f;   // s: suavizado de la orientación en el aire
	[Export] public float LandingAlignTime = 0.15f;      // s: suavizado para volver a la superficie al aterrizar
	[Export(PropertyHint.Range, "0,1,0.01")] public float LandingSpeedLoss = ShipPhysicsDefaults.LandingSpeedLoss;   // fracción de velocidad que se pierde al aterrizar
	[Export] public float LandingMediumSpeed = 3f;       // m/s de caída desde los que hay sacudida media
	[Export] public float LandingStrongSpeed = 8f;       // m/s de caída desde los que es fuerte
	[Export] public float LandingCompression = 0.3f;     // m que baja la nave al aterrizar (a intensidad máxima)
	[Export] public float LandingCompressionTime = 0.2f; // s en bajar y volver

	[ExportGroup("Pendiente y peralte")]
	[Export] public float GroundAttitudeSmoothing = 0.1f;   // s: suavizado de la orientación en el suelo
	[Export] public float SlopeReference = ShipPhysicsDefaults.SlopeReference;   // grados: pendiente a la que el efecto es completo
	[Export(PropertyHint.Range, "0,1,0.01")] public float SlopeEffectAmount = ShipPhysicsDefaults.SlopeEffectAmount;   // punta y aceleración: −30 % subiendo, +30 % bajando
	[Export(PropertyHint.Range, "0,1,0.01")] public float BankGripBonus = ShipPhysicsDefaults.BankGripBonus;       // agarre extra con 25° de peralte a favor
	[Export(PropertyHint.Range, "0,1,0.01")] public float BankTurnBonus = ShipPhysicsDefaults.BankTurnBonus;       // giro extra con 25° de peralte a favor

	[ExportGroup("Colisiones")]
	[Export] public float ImpactMediumSpeed = ShipPhysicsDefaults.ImpactMediumSpeed;   // km/h contra la barrera desde los que el impacto es medio
	[Export] public float ImpactStrongSpeed = ShipPhysicsDefaults.ImpactStrongSpeed;   // km/h contra la barrera desde los que el impacto es fuerte
	[Export(PropertyHint.Range, "0,1,0.01")] public float GrazeStraighten = ShipPhysicsDefaults.GrazeStraighten;   // fracción del ángulo que se quita al empezar un roce
	[Export(PropertyHint.Range, "0,1,0.01")] public float GrazeEntryLoss = ShipPhysicsDefaults.GrazeEntryLoss;     // fracción de velocidad que se pierde al empezar un roce
	[Export] public float GrazeFriction = ShipPhysicsDefaults.GrazeFriction;           // km/h que se pierden cada segundo mientras roza
	[Export(PropertyHint.Range, "0,1,0.01")] public float MediumRestitution = ShipPhysicsDefaults.MediumRestitution;
	[Export(PropertyHint.Range, "0,1,0.01")] public float StrongRestitution = ShipPhysicsDefaults.StrongRestitution;
	[Export(PropertyHint.Range, "0,1,0.01")] public float MediumSpeedLoss = ShipPhysicsDefaults.MediumSpeedLoss;
	[Export(PropertyHint.Range, "0,1,0.01")] public float StrongSpeedLoss = ShipPhysicsDefaults.StrongSpeedLoss;
	[Export] public float RecoveryDuration = ShipPhysicsDefaults.RecoveryDuration;     // segundos de control reducido tras un impacto fuerte
	[Export(PropertyHint.Range, "0,1,0.01")] public float RecoveryControl = ShipPhysicsDefaults.RecoveryControl;   // giro y aceleración al empezar la corrección
	[Export] public float ImpactCooldown = ShipPhysicsDefaults.ImpactCooldown;         // segundos sin contar otro impacto medio o fuerte en el mismo lado
	[Export(PropertyHint.Range, "0,20,0.5")] public float BarrierTailAngle = ShipPhysicsDefaults.TailAngle;   // grados del morro hacia fuera del muro desde los que un roce es de cola: aparta la nave sin frenarla
	[Export(PropertyHint.Range, "0,0.5,0.01")] public float BarrierContactTolerance = ShipPhysicsDefaults.ContactTolerance;   // s sin tocar el muro hasta que el roce se da por terminado
	[Export(PropertyHint.Range, "0,90,1")] public float FrontStartAngle = ShipPhysicsDefaults.FrontStartAngle;   // grados del morro contra el muro desde los que un golpe empieza a ser de frente
	[Export(PropertyHint.Range, "0,90,1")] public float FrontFullAngle = ShipPhysicsDefaults.FrontFullAngle;      // ídem desde los que es de frente del todo
	[Export(PropertyHint.Range, "0,1,0.01")] public float FrontRestitution = ShipPhysicsDefaults.FrontRestitution;   // rebote de frente del todo
	[Export(PropertyHint.Range, "0,1,0.01")] public float FrontMediumLoss = ShipPhysicsDefaults.FrontMediumLoss;     // velocidad que se pierde de frente del todo, medio
	[Export(PropertyHint.Range, "0,1,0.01")] public float FrontStrongLoss = ShipPhysicsDefaults.FrontStrongLoss;     // ídem, fuerte
	[Export(PropertyHint.Range, "0,180,1")] public float WallExitTurn = ShipPhysicsDefaults.WallExitTurn;            // °/s a los que el morro resbala por el muro con gas
	[Export(PropertyHint.Range, "0,10,0.1")] public float WallExitMinAngle = ShipPhysicsDefaults.WallExitMinAngle;   // con menos grados contra el muro, no actúa
	[Export(PropertyHint.Range, "0,45,0.5")] public float WallExitEaseAngle = ShipPhysicsDefaults.WallExitEaseAngle; // últimos grados, más despacio
	[Export] public float WallExitFullSpeed = ShipPhysicsDefaults.WallExitFullSpeed;       // km/h reales hasta los que actúa entera
	[Export] public float WallExitEndSpeed = ShipPhysicsDefaults.WallExitEndSpeed;         // km/h desde los que no actúa
	[Export(PropertyHint.Range, "0,45,0.5")] public float WallExitSquareAngle = ShipPhysicsDefaults.WallExitSquareAngle;   // a menos grados de la perpendicular, sale en el sentido de la marcha
	[Export] public float WallExitEngineMin = ShipPhysicsDefaults.WallExitEngineMin;       // km/h: tope mínimo del motor contra el muro, para que pueda girar
	// Choques entre naves (spec docs/rivales-3-contacto.md): umbrales, restituciones, roce y pérdidas son los de arriba
	[Export] public float ShipContactMaxHeight = ShipContactSettings.DefaultMaxHeightDifference;   // m de diferencia de altura sobre la pista desde los que no chocan
	[Export] public float ShipContactCullDistance = ShipContactSettings.DefaultCullDistance;       // m entre naves desde los que no se miran
	[Export(PropertyHint.Range, "0,1,0.01")] public float ShipContactMutualMargin = ShipContactSettings.DefaultMutualMargin;   // golpe mutuo si la aportación menor llega a esta fracción de la mayor
	[Export(PropertyHint.Range, "0,90,1")] public float ShipContactSideGrazeAngle = ShipContactSettings.DefaultSideGrazeAngle;   // grados entre la normal y la marcha: por encima, roce de lado (frena); si no, por detrás (no frena)
	[Export] public float ShipContactCooldown = ShipPhysicsDefaults.ImpactCooldown;   // segundos sin contar otro golpe medio o fuerte de la misma pareja
	[Export(PropertyHint.Range, "0,0.5,0.01")] public float ShipContactTolerance = ShipContactSettings.DefaultContactTolerance;   // s sin tocarse hasta que el roce se da por terminado
	// Desenganche: una punta trabada en el hueco de otra nave (spec docs/naves-9-colision.md, 6.3)
	[Export(PropertyHint.Range, "0,1,0.01")] public float UnhookMinAlong = ContactUnhookSettings.DefaultMinAlong;   // parte del empuje a lo largo de la marcha desde la que no es puro costado
	[Export] public float UnhookMinOffset = ContactUnhookSettings.DefaultMinOffset;     // m de lado entre las dos desde los que cuenta…
	[Export] public float UnhookFullOffset = ContactUnhookSettings.DefaultFullOffset;   // …y desde los que actúa entero
	[Export] public float UnhookMaxSpeedDifference = ContactUnhookSettings.DefaultMaxSpeedDifference;   // m/s de diferencia: con más, no están trabadas
	[Export] public float UnhookDelay = ContactUnhookSettings.DefaultDelay;             // s trabadas hasta que empiezan a resbalar
	[Export] public float UnhookBlend = ContactUnhookSettings.DefaultBlend;             // s en los que entra
	[Export] public float UnhookSpeed = ContactUnhookSettings.DefaultSpeed;             // m/s hacia fuera, cada una (0 = sin desenganche)

	// Los golpes giran la nave y el casco acusa el peso (spec docs/naves-12-choques.md): también los de los rivales
	[ExportGroup("Choques")]
	[Export(PropertyHint.Range, "0,2,0.01")] public float CrashSpinAmount = CrashSettings.DefaultSpinAmount;   // giro que deja un golpe
	[Export(PropertyHint.Range, "0,2,0.01")] public float CrashWeight = CrashSettings.DefaultWeight;           // lo que se levanta, clava y salta el casco; no depende de RideAmount
	[Export(PropertyHint.Range, "0,1,0.01")] public float WallBounce = CrashSettings.DefaultWallBounce;        // contra el muro, parte de MediumRestitution y StrongRestitution
	[Export(PropertyHint.Range, "0,2,0.01")] public float CrashCameraKick = 1f;   // golpe de cámara en los tuyos (0 = ninguno)
	[Export(PropertyHint.Range, "0,2,0.01")] public float CrashLight = 1f;        // luz de los golpes medios y fuertes, de todas las naves (0 = ninguna)
	[Export] public bool CockpitSpinOutside = false;   // en cabina, el trompo se ve desde fuera, y 0,5 s más
	[Export(PropertyHint.Range, "100,500,5")] public float WreckSpeed = CrashSettings.DefaultWreckSpeed;   // km/h de choque desde los que un fuerte acaba en siniestro, en todas las naves

	// Tu nave destruida (spec docs/naves-13-destruccion.md); la espera del aviso y el margen del nivel 3 están en Main
	[ExportGroup("Destrucción")]
	[Export(PropertyHint.Range, "0,2,0.01")] public float DestructionTumble = DestructionSettings.DefaultTumble;         // vueltas y salto de la caída
	[Export(PropertyHint.Range, "0,2,0.01")] public float DestructionCameraKick = DestructionSettings.DefaultCameraKick; // golpe de cámara de cada caída (el del choque, CrashCameraKick)

	// Rebufo de todas las naves (spec docs/rivales-4-personalidades.md, 4.1): los rivales usan estos mismos valores
	[ExportGroup("Rebufo")]
	[Export] public float SlipstreamMaxDistance = SlipstreamSettings.DefaultMaxDistance;    // m de tu morro a su cola: más lejos, nada
	[Export] public float SlipstreamFullDistance = SlipstreamSettings.DefaultFullDistance;  // m: más cerca, rebufo entero
	[Export] public float SlipstreamMinSpeed = SlipstreamSettings.DefaultMinSpeedKmh;       // km/h, las dos naves
	[Export(PropertyHint.Range, "0,0.2,0.005")] public float SlipstreamTopGain = SlipstreamSettings.DefaultTopGain;   // punta × (1 + esto × r)
	[Export(PropertyHint.Range, "0,1,0.01")] public float SlipstreamDragCut = SlipstreamSettings.DefaultDragCut;      // Drag × (1 − esto × r)
	[Export] public float SlipstreamRiseTime = SlipstreamSettings.DefaultRiseTime;          // s de 0 a 1
	[Export] public float SlipstreamFallTime = SlipstreamSettings.DefaultFallTime;          // s de 1 a 0

	[ExportGroup("Sacudida de cámara")]
	[Export] public float MediumShakeAmplitude = 0.06f;   // m (cámara exterior)
	[Export] public float MediumShakeRoll = 0.8f;         // grados
	[Export] public float MediumShakeDuration = 0.25f;
	[Export] public float StrongShakeAmplitude = 0.15f;
	[Export] public float StrongShakeRoll = 2f;
	[Export] public float StrongShakeDuration = 0.4f;
	[Export] public float ShakeFrequency = 25f;           // Hz de la vibración
	[Export(PropertyHint.Range, "0,1,0.01")] public float CockpitShakeFactor = 0.5f;   // en cabina, todo a este factor

	// Cómo se nota un choque desde la cabina (spec docs/efectos-1-choques.md, 14): luz de las chispas por el lado tocado
	// y temblor fino mientras se roza (este, con COCKPIT SHAKE)
	[ExportGroup("Cabina: choques")]
	[Export] public float CrashLightEnergy = 1.2f;       // energía de la luz de cada lado con el roce más fuerte
	[Export] public float CrashLightTint = 0.8f;         // opacidad del tinte del borde con el roce más fuerte
	[Export] public float CrashEndLightEnergy = 0.5f;    // energía de la luz de un alcance (detrás o delante), más suave
	[Export(PropertyHint.Range, "0,1,0.01")] public float CrashRearGrazeRumble = 0.5f;   // temblor con un roce por detrás
	[Export] public float CrashRumbleAmplitude = 0.012f; // m
	[Export] public float CrashRumbleFrequency = 31f;    // Hz

	[ExportGroup("Daños (parpadeo)")]
	[Export(PropertyHint.Range, "0,1,0.01")] public float FlickerFractionLevel1 = 0.10f;   // proporción de aristas que parpadean
	[Export(PropertyHint.Range, "0,1,0.01")] public float FlickerFractionLevel2 = 0.20f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float FlickerFractionLevel3 = 0.35f;
	[Export] public float FlickerMinIntervalLevel1 = 0.5f;   // segundos entre parpadeos de una arista (aleatorio entre mínimo y máximo)
	[Export] public float FlickerMaxIntervalLevel1 = 1f;
	[Export] public float FlickerMinIntervalLevel2 = 0.5f;
	[Export] public float FlickerMaxIntervalLevel2 = 1f;
	[Export] public float FlickerMinIntervalLevel3 = 0.5f;
	[Export] public float FlickerMaxIntervalLevel3 = 1f;
	[Export] public float FlickerMinDuration = 6f;           // segundos que dura un parpadeo
	[Export] public float FlickerMaxDuration = 15f;
	[Export(PropertyHint.Range, "0,1,0.01")] public float FlickerOpacity = 0.1f;   // opacidad de la arista apagada

	[ExportGroup("Cabina")]
	[Export(PropertyHint.Range, "0,2,0.01")] public float CockpitBoostTintIntensity = 1f;    // multiplica el tinte naranja del diseño (0 = apagado)
	[Export(PropertyHint.Range, "0,2,0.01")] public float CockpitDamageTintIntensity = 1f;   // multiplica el tinte rojo del diseño (0 = apagado)
	[Export(PropertyHint.Range, "0,2,0.01")] public float CockpitScreenGlowIntensity = 1f;   // multiplica el brillo de las pantallas (0 = apagado)
	[Export(PropertyHint.Range, "8,12,1")] public int AirLineCount = AirLineSettings.DefaultCount;                 // líneas de aire del rebufo
	[Export(PropertyHint.Range, "0,1,0.01")] public float AirLineIntensity = AirLineSettings.DefaultIntensity;   // su brillo con rebufo entero

	[ExportGroup("Cabina 3D")]
	[Export] public float Cockpit3DFov = 70f;                 // grados, en vertical: no cambia con los efectos del mundo
	[Export] public float Cockpit3DSway = 0.03f;              // m de balanceo lateral al girar
	[Export] public float Cockpit3DVibrationPosition = 1.6f;
	[Export] public float Cockpit3DVibrationRotation = 0.35f;
	[Export] public float Cockpit3DCounterRoll = 0.25f;       // contragiro respecto a lo que se ladea el mundo
	[Export] public float Cockpit3DBoostPush = 0.05f;         // m hacia atrás con el boost
	[Export] public float Cockpit3DKeyEnergy = 0.65f;
	[Export] public float Cockpit3DAmbientEnergy = 0.32f;
	[Export] public float Cockpit3DLampEnergy = 0.025f;
	[Export] public float Cockpit3DLargeScreenLight = 0.2f;
	[Export] public float Cockpit3DSmallScreenLight = 0.13f;
	[Export] public float Cockpit3DGlowIntensity = 0.8f;
	[Export] public float Cockpit3DGlowStrength = 0.9f;
	[Export] public float Cockpit3DGlowThreshold = 0.8f;
	[Export] public float Cockpit3DScreenBrightness = 1.35f;
	[Export] public float Cockpit3DClearcoat = 1f;            // fuerza del barniz del carbono y la pintura
	[Export] public float Cockpit3DGlowWide = 1f;             // cuánto se reparte el halo de LEDs y pantallas
	[Export] public float Cockpit3DReflections = 1f;          // fuerza del panorama en los reflejos
	[Export(PropertyHint.Range, "0,1,0.01")] public float Cockpit3DCarbonSpecular = 1f;   // brillo del carbono de salpicadero, consola y techo
	[Export] public float Cockpit3DBoostFrontLight = 0.85f;      // multiplica el valor del diseño (0 = apagada)
	[Export] public float Cockpit3DBoostRearLight = 0.85f;
	[Export] public float Cockpit3DDamageLight = 0.7f;

	// Setas del boost y balizas del larguero (spec docs/cabinas-3d-3-hammer.md, 6.5); las balizas también valen para las
	// del techo del casco 3D (spec docs/cascos-3d-3-hammer.md, 6.4)
	[ExportGroup("Cabina 3D: HAMMER")]
	[Export] public float HammerSetaFull = IndustrialLampSettings.Default.SetaFull;
	[Export] public float HammerSetaCooldown = IndustrialLampSettings.Default.SetaCooldown;
	[Export] public float HammerSetaLocked = IndustrialLampSettings.Default.SetaLocked;
	[Export] public float HammerSetaEmpty = IndustrialLampSettings.Default.SetaEmpty;
	[Export] public float HammerBoostBeaconOn = IndustrialLampSettings.Default.BoostBeaconOn;
	[Export] public float HammerBoostBeaconPulse = IndustrialLampSettings.Default.BoostBeaconPulse;   // ± sobre la encendida
	[Export] public float HammerDamageBeaconOn = IndustrialLampSettings.Default.DamageBeaconOn;
	[Export] public float HammerBeaconOff = IndustrialLampSettings.Default.BeaconOff;

	[ExportGroup("Casco 3D")]   // luces propias del casco 3D (spec docs/cascos-3d-1-vector.md, 4.3)
	[Export] public float HullKeyEnergy = Hull3DDefaults.KeyEnergy;
	[Export] public float HullRimEnergy = Hull3DDefaults.RimEnergy;
	[Export] public float HullFillEnergy = Hull3DDefaults.FillEnergy;
	[Export] public float HullAmbientEnergy = Hull3DDefaults.AmbientEnergy;
	[Export(PropertyHint.Range, "0,3,0.01")] public float HullIridescence = Hull3DDefaults.IridescenceStrength; // perla, camaleón y cúpula
	// Anticolisión de BLADE (spec docs/cascos-3d-2-blade.md, 6.4): destello de Duration s cada Period s; la de abajo, Offset s después
	[Export] public float HullStrobePeriod = Hull3DDefaults.Strobe.Period;
	[Export] public float HullStrobeDuration = Hull3DDefaults.Strobe.Duration;
	[Export] public float HullStrobeOffset = Hull3DDefaults.Strobe.Offset;
	[Export] public float HullStrobeIntensity = Hull3DDefaults.Strobe.Intensity;

	private static readonly Hull3DSettings Hull3DDefaults = new();

	// Luces propias del casco × esto y su sol o luna: los pone la carrera con su ambientación (TrackAmbience.HullLights y
	// HullSun, spec docs/circuito-luz-naves.md, 2). 1 y null sin ambientación
	public float HullLightScale { get; private set; } = 1f;

	public HullSunLight? HullSun { get; private set; }

	// Antes de crear los rivales (toman las luces de aquí)
	public void SetHullAmbience(float scale, HullSunLight sun)
	{
		HullLightScale = scale;
		HullSun = sun;
		_ship?.SetHull3DSettings(BuildHull3DSettings());
	}

	// El sol del casco dentro del túnel (Track.TunnelSunFactor), cada frame
	public void SetHullSunFactor(float factor) => _ship?.SetHullSunFactor(factor);

	// Luces, brillo de levitación, iridiscencia y anticolisión del casco 3D (grupo Casco 3D): también los de los rivales
	public Hull3DSettings BuildHull3DSettings()
	{
		return new Hull3DSettings
		{
			KeyEnergy = HullKeyEnergy,
			RimEnergy = HullRimEnergy,
			FillEnergy = HullFillEnergy,
			LightScale = HullLightScale,
			Sun = HullSun,
			AmbientEnergy = HullAmbientEnergy,
			IridescenceStrength = HullIridescence,
			Strobe = new StrobeSettings
			{
				Period = HullStrobePeriod,
				Duration = HullStrobeDuration,
				Offset = HullStrobeOffset,
				Intensity = HullStrobeIntensity
			}
		};
	}

	[ExportGroup("Idle")]   // nave parada o casi parada (spec docs/naves-7-idle.md, 4); también la de los rivales
	[Export] public float IdleFadeStart = IdleSettings.Default.FadeStart;   // km/h: el movimiento, entero hasta aquí...
	[Export] public float IdleFadeEnd = IdleSettings.Default.FadeEnd;       // ...y apagado desde aquí
	[Export(PropertyHint.Range, "0,1,0.01")] public float IdleAmount = IdleSettings.Default.Amount;   // 0 = naves quietas; vale en plena carrera
	[Export(PropertyHint.Range, "0,1,0.01")] public float IdleCockpitShare = 0.35f;   // parte que se nota en cabina (× COCKPIT SHAKE)
	[Export] public float FxFadeStart = IdleSettings.Default.FxFadeStart;   // km/h: lo que sale de las bocas, entero hasta aquí...
	[Export] public float FxFadeEnd = IdleSettings.Default.FxFadeEnd;       // ...y apagado desde aquí
	[Export(PropertyHint.Range, "0,2,0.01")] public float IdleFlame = IdleSettings.Default.Flame;   // thrusters: llama y garganta (1 = 100 %, 0 = apagado)
	[Export(PropertyHint.Range, "0,2,0.01")] public float IdleLight = IdleSettings.Default.Light;   // su luz en la pista y la panza
	[Export(PropertyHint.Range, "0,2,0.01")] public float IdleHeat = IdleSettings.Default.Heat;     // su calor
	[Export(PropertyHint.Range, "0,2,0.01")] public float IdleVapor = IdleSettings.Default.Vapor;   // opacidad del vapor; con 0 no sale

	public IdleSettings BuildIdleSettings()
	{
		IdleSettings settings = IdleSettings.Default;
		settings.FadeStart = IdleFadeStart;
		settings.FadeEnd = IdleFadeEnd;
		settings.Amount = IdleAmount;
		settings.FxFadeStart = FxFadeStart;
		settings.FxFadeEnd = FxFadeEnd;
		settings.Flame = IdleFlame;
		settings.Light = IdleLight;
		settings.Heat = IdleHeat;
		settings.Vapor = IdleVapor;
		return settings;
	}

	[ExportGroup("Ride")]   // movimiento del casco en marcha (spec docs/naves-8-movimiento.md, 3)
	[Export(PropertyHint.Range, "0,1,0.01")] public float RideAmount = 1f;   // 0 = el casco como antes; vale en plena carrera
	[Export] public float RideBankNormal = RideSettings.Default.BankNormal;  // grados al girar a fondo
	[Export] public float RideBankDrift = RideSettings.Default.BankDrift;    // grados en derrape
	[Export(PropertyHint.Range, "0,2,0.01")] public float RideRebound = RideSettings.Default.Rebound;   // rebote (el del morro no) y latigazo

	[Export(PropertyHint.Range, "0,2,0.01")] public float RidePitch = RideSettings.Default.Pitch;       // cabeceo y avance con gas y freno
	[Export(PropertyHint.Range, "0,2,0.01")] public float RideBoost = RideSettings.Default.Boost;       // tirón y temblor del boost
	[Export(PropertyHint.Range, "0,2,0.01")] public float RideLife = RideSettings.Default.Life;         // vida a tope
	[Export(PropertyHint.Range, "0,2,0.01")] public float RideSuspension = RideSettings.Default.Suspension;   // crestas, valles y aterrizajes

	// Cámara de persecución en marcha (spec docs/naves-8-movimiento.md, 4.1); con RideAmount a 0 tampoco se ve
	[Export(PropertyHint.Range, "0,2,0.01")] public float ChaseLife = ChaseLifeSettings.Default.Life;   // general; 0 = la cámara de antes
	[Export] public float ChaseThrottleBack = ChaseLifeSettings.Default.ThrottleBack;   // m que se retrasa con gas
	[Export] public float ChaseBrakeIn = ChaseLifeSettings.Default.BrakeIn;             // m que se acerca al frenar
	[Export] public float ChaseOpen = ChaseLifeSettings.Default.Open;                   // m hacia fuera en la curva
	[Export] public float ChaseLookIn = ChaseLifeSettings.Default.LookIn;               // m que mira hacia dentro
	[Export] public float ChaseBoostPush = ChaseLifeSettings.Default.BoostPush;         // m más con el boost
	[Export] public float ChaseBoostFov = ChaseLifeSettings.Default.BoostFov;           // grados más con el boost
	[Export(PropertyHint.Range, "0,1,0.01")] public float ChaseFlightFollow = ChaseLifeSettings.Default.FlightFollow;   // parte del vuelo que sigue

	private ChaseLifeSettings BuildChaseLifeSettings() => new()
	{
		Life = ChaseLife * RideAmount,
		ThrottleBack = ChaseThrottleBack,
		BrakeIn = ChaseBrakeIn,
		Open = ChaseOpen,
		LookIn = ChaseLookIn,
		BoostPush = ChaseBoostPush,
		BoostFov = ChaseBoostFov * ActiveSettings.SpeedFov,   // como el FOV del boost de siempre
		FlightFollow = ChaseFlightFollow
	};

	public RideSettings BuildRideSettings() => new()
	{
		BankNormal = RideBankNormal,
		BankDrift = RideBankDrift,
		Rebound = RideRebound,
		Pitch = RidePitch,
		Boost = RideBoost,
		Life = RideLife,
		Suspension = RideSuspension,
		CrashWeight = CrashWeight
	};

	[ExportGroup("Toberas")]   // llama de las toberas (spec docs/efectos-6-toberas.md, 10); también la de los rivales
	[Export] public float ThrusterBrightness = ThrusterDefaults.Brightness;       // ajuste a ojo con el glow
	[Export] public float ThrusterPowerRise = ThrusterDefaults.PowerRise;         // s
	[Export] public float ThrusterPowerFall = ThrusterDefaults.PowerFall;         // s, sin gas
	[Export] public float ThrusterPowerBrakeFall = ThrusterDefaults.PowerBrakeFall; // s, frenando
	[Export] public float ThrusterBoostRise = ThrusterDefaults.BoostRise;         // s
	[Export] public float ThrusterBoostFall = ThrusterDefaults.BoostFall;         // s
	[Export] public float ThrusterKickGain = ThrusterDefaults.KickGain;           // largo extra al empezar un boost
	[Export] public float ThrusterKickTau = ThrusterDefaults.KickTau;             // s
	[Export] public float ThrusterLengthBase = ThrusterDefaults.LengthBase;       // m
	[Export] public float ThrusterLengthPower = ThrusterDefaults.LengthPower;     // m × potencia
	[Export] public float ThrusterLengthBoost = ThrusterDefaults.LengthBoost;     // m × boost
	[Export] public float ThrusterOuterPush = ThrusterDefaults.OuterPush;         // la de fuera, más larga al girar
	[Export] public float ThrusterBendDrift = ThrusterDefaults.BendDrift;         // doblado de la punta al derrapar, × largo
	[Export] public float ThrusterMaxSlip = ThrusterDefaults.MaxSlipDegrees;      // grados: doblada del todo desde aquí
	[Export] public float ThrusterRingSize = ThrusterDefaults.RingEnd;            // m, tamaño final del anillo del boost
	[Export] public float ThrusterRingDuration = ThrusterDefaults.RingDuration;   // s
	[Export] public float ThrusterDiamonds = ThrusterDefaults.DiamondGlow;        // brillo de los diamantes de choque
	[Export] public float ThrusterHeat = ThrusterDefaults.HeatDisplacement;       // desplazamiento del calor (pantalla)
	[Export] public float ThrusterHeatReference = ThrusterDefaults.HeatReferenceDistance; // m: más lejos, el calor baja con la distancia
	[Export] public float ThrusterHeatFadeStart = ThrusterDefaults.HeatFadeStart;  // m: desde aquí se apaga
	[Export] public float ThrusterHeatFadeEnd = ThrusterDefaults.HeatFadeEnd;      // m: aquí ya no hay calor
	[Export] public float ThrusterLightEnergy = ThrusterDefaults.LightEnergy;     // E0 de la luz de las toberas en el casco

	private static readonly ThrusterFxSettings ThrusterDefaults = new();

	[ExportGroup("Luces")]   // luces de la nave (spec docs/efectos-8-luces.md, 12); también las de los rivales
	[Export] public float LightProfileBoost = LightDefaults.ProfileBoost;     // realce de las bandas de perfil (VECTOR)
	[Export] public float LightNoseBoost = LightDefaults.NoseBoost;           // luces del morro (VECTOR)
	[Export] public float LightFinBoost = LightDefaults.FinBoost;             // luces de las aletas (VECTOR)
	[Export] public float LightBrakeBoost = LightDefaults.BrakeBoost;         // pilotos y luces de freno
	[Export] public float LightNavBoost = LightDefaults.NavBoost;             // luces de posición (BLADE)
	[Export] public float LightFormBoost = LightDefaults.FormBoost;           // tiras de formación (BLADE)
	[Export] public float LightTailWhiteBoost = LightDefaults.TailWhiteBoost; // cola blanca (BLADE)
	[Export] public float LightAmberBoost = LightDefaults.AmberBoost;         // balizas ámbar (HAMMER)
	[Export] public float LightWorkBoost = LightDefaults.WorkBoost;           // focos de trabajo (HAMMER)
	[Export] public float LightHeadBoost = LightDefaults.HeadBoost;           // faros
	[Export] public float LightNoseHalo = LightDefaults.NoseHalo;             // m, tamaño de los halos por tipo
	[Export] public float LightFinHalo = LightDefaults.FinHalo;
	[Export] public float LightBrakeHalo = LightDefaults.BrakeHalo;
	[Export] public float LightNavHalo = LightDefaults.NavHalo;
	[Export] public float LightTailWhiteHalo = LightDefaults.TailWhiteHalo;
	[Export] public float LightAmberHalo = LightDefaults.AmberHalo;
	[Export] public float LightWorkHalo = LightDefaults.WorkHalo;
	[Export] public float LightHeadHalo = LightDefaults.HeadHalo;
	[Export] public float LightStrobeHalo = LightDefaults.StrobeHalo;
	[Export] public float LightBeaconHalo = LightDefaults.BeaconHalo;
	[Export] public float LightHaloScale = LightDefaults.HaloScale;           // k: opacidad del halo = 0,32 × k × I
	[Export] public float LightHaloOffset = LightDefaults.HaloOffset;         // m, hacia fuera de la pieza
	[Export] public float LightBulbHalo = LightDefaults.BulbHalo;             // halo de las bombillas de posición, × su diámetro
	[Export] public float LightBrakeRise = LightDefaults.BrakeRise;           // s
	[Export] public float LightBrakeFall = LightDefaults.BrakeFall;           // s
	[Export] public float LightBrakeGain = LightDefaults.BrakeGain;           // a tope, × (1 + esto)
	[Export] public float LightBoostGain = LightDefaults.BoostGain;           // con boost, × (1 + esto)
	[Export] public float LightNewBrakeRest = LightDefaults.NewBrakeRest;     // freno nuevo de BLADE y HAMMER en reposo
	[Export] public float LightTurnTau = LightDefaults.TurnTau;               // s
	[Export] public float LightTurnInner = LightDefaults.TurnInner;           // luces de dentro, × (1 + esto × G)
	[Export] public float LightHullBrakeEnergy = LightDefaults.HullBrakeEnergy; // EB: luz de freno sobre el casco
	[Export] public float LightTrackEnergyScale = LightDefaults.TrackEnergyScale; // luz en pista: unidades de la maqueta → Godot
	[Export] public float LightSpotEnergyScale = LightDefaults.SpotEnergyScale;   // focos: unidades de la maqueta → Godot
	[Export] public float LightPoolEnergy = LightDefaults.PoolEnergy;             // mancha de los faros en el suelo
	[Export] public float LightPoolDayGain = LightDefaults.PoolDayGain;           // …de día, × esto
	[Export] public float LightHighPoolEnergy = LightDefaults.HighPoolEnergy;     // mancha de las largas
	[Export] public float LightBeamOpacity = LightDefaults.BeamOpacity;         // haz visible de los faros
	[Export] public float LightWorkBeamOpacity = LightDefaults.WorkBeamOpacity; // haz de los focos de trabajo (HAMMER)
	[Export] public float LightRetroEnergy = LightDefaults.RetroLightEnergy;    // ER: luz del retro sobre el morro

	private static readonly ShipLightSettings LightDefaults = new();

	// Ajustes de las luces de la nave (grupo Luces): también los de los rivales
	public ShipLightSettings BuildLightSettings()
	{
		return new ShipLightSettings
		{
			ProfileBoost = LightProfileBoost,
			NoseBoost = LightNoseBoost,
			FinBoost = LightFinBoost,
			BrakeBoost = LightBrakeBoost,
			NavBoost = LightNavBoost,
			FormBoost = LightFormBoost,
			TailWhiteBoost = LightTailWhiteBoost,
			AmberBoost = LightAmberBoost,
			WorkBoost = LightWorkBoost,
			HeadBoost = LightHeadBoost,
			NoseHalo = LightNoseHalo,
			FinHalo = LightFinHalo,
			BrakeHalo = LightBrakeHalo,
			NavHalo = LightNavHalo,
			TailWhiteHalo = LightTailWhiteHalo,
			AmberHalo = LightAmberHalo,
			WorkHalo = LightWorkHalo,
			HeadHalo = LightHeadHalo,
			StrobeHalo = LightStrobeHalo,
			BeaconHalo = LightBeaconHalo,
			HaloScale = LightHaloScale,
			HaloOffset = LightHaloOffset,
			BulbHalo = LightBulbHalo,
			BrakeRise = LightBrakeRise,
			BrakeFall = LightBrakeFall,
			BrakeGain = LightBrakeGain,
			BoostGain = LightBoostGain,
			NewBrakeRest = LightNewBrakeRest,
			TurnTau = LightTurnTau,
			TurnInner = LightTurnInner,
			HullBrakeEnergy = LightHullBrakeEnergy,
			TrackEnergyScale = LightTrackEnergyScale,
			SpotEnergyScale = LightSpotEnergyScale,
			PoolEnergy = LightPoolEnergy,
			PoolDayGain = LightPoolDayGain,
			HighPoolEnergy = LightHighPoolEnergy,
			BeamOpacity = LightBeamOpacity,
			WorkBeamOpacity = LightWorkBeamOpacity,
			RetroLightEnergy = LightRetroEnergy
		};
	}

	// Ajustes de las toberas (grupo Toberas): también los de los rivales
	public ThrusterFxSettings BuildThrusterSettings()
	{
		return new ThrusterFxSettings
		{
			Brightness = ThrusterBrightness,
			PowerRise = ThrusterPowerRise,
			PowerFall = ThrusterPowerFall,
			PowerBrakeFall = ThrusterPowerBrakeFall,
			BoostRise = ThrusterBoostRise,
			BoostFall = ThrusterBoostFall,
			KickGain = ThrusterKickGain,
			KickTau = ThrusterKickTau,
			LengthBase = ThrusterLengthBase,
			LengthPower = ThrusterLengthPower,
			LengthBoost = ThrusterLengthBoost,
			OuterPush = ThrusterOuterPush,
			BendDrift = ThrusterBendDrift,
			MaxSlipDegrees = ThrusterMaxSlip,
			RingEnd = ThrusterRingSize,
			RingDuration = ThrusterRingDuration,
			DiamondGlow = ThrusterDiamonds,
			HeatDisplacement = ThrusterHeat,
			HeatReferenceDistance = ThrusterHeatReference,
			HeatFadeStart = ThrusterHeatFadeStart,
			HeatFadeEnd = ThrusterHeatFadeEnd,
			LightEnergy = ThrusterLightEnergy
		};
	}

	[ExportGroup("Estelas")]   // estelas de las puntas de las alas (spec docs/efectos-7-estelas.md, 8); también las de los rivales
	[Export] public float TrailBrightness = TrailDefaults.Brightness;                 // ajuste a ojo con el glow
	[Export] public float TrailLoadAcceleration = TrailDefaults.LoadFullAcceleration; // m/s²: carga completa al girar
	[Export] public float TrailLoadDrift = TrailDefaults.LoadDrift;                   // carga derrapando con β = βmáx
	[Export] public float TrailLoadTau = TrailDefaults.LoadTau;                       // s
	[Export] public float TrailVisibleFrom = TrailDefaults.VisibleFrom;               // fracción de la punta
	[Export] public float TrailVisibleFull = TrailDefaults.VisibleFull;               // fracción de la punta
	[Export] public float TrailLifeMax = TrailDefaults.LifeMax;                       // s
	[Export] public float TrailLength = TrailDefaults.LifeScale;                      // largo: la vida × esto
	[Export] public float TrailWidth = TrailDefaults.WidthScale;                      // el ancho × esto
	[Export] public float TrailBoostMix = TrailDefaults.BoostMix;                     // mezcla al color de boost
	[Export(PropertyHint.Range, "0,1,0.01")] public float TrailColorEvenness = TrailDefaults.ColorEvenness;   // brillo igualado entre colores

	private static readonly WingTrailSettings TrailDefaults = new();
	private WingTrailSettings _trailSettings;   // los puestos al montar la nave

	// Ajustes de las estelas (grupo Estelas): también los de los rivales
	public WingTrailSettings BuildTrailSettings()
	{
		return new WingTrailSettings
		{
			Brightness = TrailBrightness,
			LoadFullAcceleration = TrailLoadAcceleration,
			LoadDrift = TrailLoadDrift,
			LoadTau = TrailLoadTau,
			MaxSlipDegrees = ThrusterMaxSlip,
			VisibleFrom = TrailVisibleFrom,
			VisibleFull = TrailVisibleFull,
			LifeMax = TrailLifeMax,
			LifeScale = TrailLength,
			WidthScale = TrailWidth,
			BoostMix = TrailBoostMix,
			ColorEvenness = TrailColorEvenness
		};
	}

	[ExportGroup("Rastro")]   // agua o polvo que levanta la nave (spec docs/naves-10-rastro.md, 3); también el de los rivales
	[Export(PropertyHint.Range, "0,3,0.01")] public float WakeAmount = WakeDefaults.Amount;             // cantidad de nube, gotas y granos
	[Export(PropertyHint.Range, "0,2,0.01")] public float WakeOpacity = WakeDefaults.Opacity;           // opacidad de la nube
	[Export(PropertyHint.Range, "1,3,0.01")] public float WakeCloudSplit = WakeDefaults.CloudSplit;     // nubes × esto y opacidad ÷ esto
	[Export(PropertyHint.Range, "0,3,0.01")] public float WakeMarkOpacity = WakeDefaults.MarkOpacity;   // marca en la pista

	// Explosiones (4)
	[Export(PropertyHint.Range, "0,30,0.5")] public float BurstZonesPerKm = BurstDefaults.ZonesPerKm;   // zonas ocultas por km
	[Export(PropertyHint.Range, "0,1,0.01")] public float BurstChance = BurstDefaults.Chance;   // veces que saltan al pasar
	[Export(PropertyHint.Range, "0,3,0.01")] public float BurstAmount = BurstDefaults.Amount;   // cantidad
	[Export(PropertyHint.Range, "0,2,0.01")] public float BurstOpacity = BurstDefaults.Opacity;   // opacidad de sus nubes
	[Export(PropertyHint.Range, "0,2,0.01")] public float BurstTouch = BurstDefaults.Touch;   // toque del casco con las chispas
	[Export(PropertyHint.Range, "0,3,0.01")] public float BurstLight = BurstDefaults.Light;   // luz de las chispas de tu nave
	[Export(PropertyHint.Range, "0,1.3,0.01")] public float BurstLandingMedium = BurstDefaults.LandingMedium;   // fuerza al aterrizar, media…
	[Export(PropertyHint.Range, "0,1.3,0.01")] public float BurstLandingStrong = BurstDefaults.LandingStrong;   // …y fuerte

	// Sonido (8.3), también el de los rivales. Los de cabina compensan su filtro: lo de fuera, × esto oído desde dentro
	[Export(PropertyHint.Range, "0,3,0.01")] public float WakeVolume = RecipeDefaults.Wake.WakeVolume;     // rastro
	[Export(PropertyHint.Range, "0,3,0.01")] public float BurstVolume = RecipeDefaults.Wake.BurstVolume;   // explosiones
	[Export(PropertyHint.Range, "0,4,0.01")] public float WakeCabin = RecipeDefaults.Wake.WakeCabin;
	[Export(PropertyHint.Range, "0,4,0.01")] public float BurstCabin = RecipeDefaults.Wake.BurstCabin;

	private static readonly WakeSettings WakeDefaults = new();
	private static readonly BurstSettings BurstDefaults = new();

	// Se leen al montar la carrera
	public WakeSettings BuildWakeSettings() => new()
	{
		Amount = WakeAmount,
		Opacity = WakeOpacity,
		CloudSplit = WakeCloudSplit,
		MarkOpacity = WakeMarkOpacity
	};

	public BurstSettings BuildBurstSettings() => new()
	{
		ZonesPerKm = BurstZonesPerKm,
		Chance = BurstChance,
		Amount = BurstAmount,
		Opacity = BurstOpacity,
		Touch = BurstTouch,
		Light = BurstLight,
		LandingMedium = BurstLandingMedium,
		LandingStrong = BurstLandingStrong
	};

	// El casco toca el suelo en una explosión de chispas
	public void TouchGround(in BurstTouch touch) => _ride.Touch(touch.Height, touch.Pitch, touch.Roll);

	[ExportGroup("Visión túnel")]   // spec docs/efectos-9-vision-tunel.md, 9
	[Export(PropertyHint.Range, "0,1,0.01")] public float TunnelSpeedStart = TunnelDefaults.SpeedStart;   // fracción de la punta base desde la que entra
	[Export] public float TunnelSpeedWeight = TunnelDefaults.SpeedWeight;
	[Export] public float TunnelBoostWeight = TunnelDefaults.BoostWeight;
	[Export] public float TunnelMax = TunnelDefaults.Max;
	[Export] public float TunnelSmoothing = TunnelDefaults.SmoothTime;              // s
	[Export] public float TunnelBlur = TunnelDefaults.Blur;
	[Export(PropertyHint.Range, "0,1,0.01")] public float TunnelDarken = TunnelDefaults.Darken;
	[Export] public float TunnelHalo = TunnelDefaults.Halo;                         // halo ámbar con boost
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float TunnelMaskStart = TunnelDefaults.MaskStart;   // fracción del centro a la esquina
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float TunnelMaskFull = TunnelDefaults.MaskFull;
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float TunnelVignetteStart = TunnelDefaults.VignetteStart;
	[Export(PropertyHint.Range, "1,32,1")] public int TunnelSamples = TunnelDefaults.Samples;
	[Export(PropertyHint.Range, "1,32,1")] public int TunnelSamplesLow = TunnelDefaults.SamplesLow;     // con PARTICLES en LOW
	[Export] public float TunnelAberrationMax = TunnelDefaults.AberrationMax;      // desdoble con boost completo
	[Export(PropertyHint.Range, "0,1,0.01")] public float TunnelAberrationBase = TunnelDefaults.AberrationBase;   // parte sin boost
	[Export(PropertyHint.Range, "0,1,0.01")] public float TunnelCockpitFactor = TunnelDefaults.CockpitFactor;
	[Export(PropertyHint.Range, "0,1,0.01")] public float TunnelChaseFactor = TunnelDefaults.ChaseFactor;

	private static readonly TunnelVisionSettings TunnelDefaults = new();
	private readonly TunnelVisionSettings _tunnelSettings = new();

	// Rivales (spec docs/sonido-3-motores-naves.md, 9): volumen general de su sintetizador, nivel y alcance. Suenan con el
	// núcleo de su nave y la receta de la tuya (subgrupo Núcleo); tu nave, con las capas y el núcleo de los subgrupos
	[ExportGroup("Sintetizador")]
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthMaster = MixDefaults.Master;                     // rivales
	[Export(PropertyHint.Range, "0.015,0.15,0.005")] public float SynthAudioLead = MixDefaults.AudioLead;   // s de sonido adelantado: lo que tarda en oírse un golpe (poco: cortes)
	[Export(PropertyHint.Range, "0,8,0.01")] public float SynthRivalVolume = MixDefaults.RivalVolume;   // bus EngineRivals, el mismo para todos
	[Export(PropertyHint.Range, "1,50,0.5")] public float SynthRivalReach = MixDefaults.RivalReach;     // m hasta los que un rival suena entero
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthRivalIdleLevel = MixDefaults.RivalIdleLevel;   // rival parado (1 = como en marcha)
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthRivalIdleSpeed = MixDefaults.RivalIdleSpeed;   // fracción de su punta a la que llega a 1
	[Export] public bool SynthRivalGroup = MixDefaults.RivalGroup;   // el grupo suena como el más fuerte, no como la suma
	// Capas de tu nave (spec docs/sonido-3-motores-naves.md, 11): encendido y volumen (1 = 100 %)
	[ExportSubgroup("Capas")]
	[Export] public bool SynthCoreOn = RecipeDefaults.Layers[EngineLayer.Core];
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthCoreVolume = RecipeDefaults.Volumes[EngineLayer.Core];
	[Export] public bool SynthRumbleOn = RecipeDefaults.Layers[EngineLayer.Rumble];                          // rugido grave
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthRumbleVolume = RecipeDefaults.Volumes[EngineLayer.Rumble];
	[Export] public bool SynthThrustOn = RecipeDefaults.Layers[EngineLayer.Thrust];                          // empuje
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthThrustVolume = RecipeDefaults.Volumes[EngineLayer.Thrust];
	[Export] public bool SynthAirOn = RecipeDefaults.Layers[EngineLayer.Air];                                // aire de velocidad
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthAirVolume = RecipeDefaults.Volumes[EngineLayer.Air];
	[Export] public bool SynthBoostOn = RecipeDefaults.Layers[EngineLayer.Boost];                            // rugido y soplido del boost
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthBoostVolume = RecipeDefaults.Volumes[EngineLayer.Boost];
	[Export] public bool SynthTurbineOn = RecipeDefaults.Layers[EngineLayer.Turbine];                        // turbina alta (> 300 km/h)
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthTurbineVolume = RecipeDefaults.Volumes[EngineLayer.Turbine];
	[Export] public bool SynthJetOn = RecipeDefaults.Layers[EngineLayer.Jet];                                // propulsor de caza (> 290 km/h)
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthJetVolume = RecipeDefaults.Volumes[EngineLayer.Jet];
	[Export] public bool SynthAntiGravOn = RecipeDefaults.Layers[EngineLayer.AntiGrav];                      // núcleo 2 antigravedad (sonido-4, 2)
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthAntiGravVolume = RecipeDefaults.Volumes[EngineLayer.AntiGrav];
	[Export] public bool SynthSignatureOn = RecipeDefaults.Layers[EngineLayer.Signature];                    // firma de la nave (sonido-4, 4)
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthSignatureVolume = RecipeDefaults.Volumes[EngineLayer.Signature];
	// Núcleo de tu nave (11): receta; velocidades en km/h de VECTOR (punta 396)
	[ExportSubgroup("Núcleo")]
	[Export(PropertyHint.Range, "0,0.4,0.01")] public float SynthCoreRise = RecipeDefaults.Rise;             // subida de tono con la velocidad
	[Export(PropertyHint.Range, "60,300,1")] public float SynthCoreSaturation = RecipeDefaults.Saturation;   // km/h a los que llega el tono
	[Export(PropertyHint.Range, "0,0.12,0.005")] public float SynthCorePush = RecipeDefaults.Push;           // empujón de tono por gas
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthCoreBright = RecipeDefaults.Bright;           // brillo por gas
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthCoreWobble = RecipeDefaults.Wobble;           // bamboleo antigravedad
	[Export(PropertyHint.Range, "2.2,6,0.1")] public float SynthCoreWobbleFast = RecipeDefaults.WobbleFast;  // Hz a 0 km/h
	[Export(PropertyHint.Range, "1,2.5,0.05")] public float SynthCoreWobbleDeep = RecipeDefaults.WobbleDeep; // × en punta
	[Export(PropertyHint.Range, "200,396,1")] public float SynthCoreFadeFrom = RecipeDefaults.CoreFadeFrom;  // km/h: difuminado del núcleo hasta la punta (el boost no lo quita)…
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthCoreFadeLevel = RecipeDefaults.CoreFadeLevel; // …hasta este volumen
	[Export(PropertyHint.Range, "200,396,1")] public float SynthRivalFadeFrom = RecipeDefaults.FadeFrom;     // rivales: km/h desde los que difuminan todo lo continuo (el boost lo quita)…
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthRivalFadeLevel = RecipeDefaults.FadeLevel;    // …hasta este volumen
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthCoreMaster = RecipeDefaults.Master;           // salida de tu nave
	// Núcleo 2 antigravedad de tu nave (spec docs/sonido-4-nucleo2-firma.md, 2 y 10); km/h de VECTOR (punta 396)
	[ExportSubgroup("Núcleo 2")]
	[Export(PropertyHint.Range, "5,80,1")] public float SynthAgIn = RecipeDefaults.AgIn;                       // parado: entra con la velocidad hasta (km/h)
	[Export(PropertyHint.Range, "0,0.6,0.01")] public float SynthAgBrake = RecipeDefaults.AgBrake;             // al frenar: bajada de vueltas extra
	[Export(PropertyHint.Range, "0.2,3,0.1")] public float SynthAgStop = RecipeDefaults.AgStop;                // al parar: se apaga en (s)
	[Export(PropertyHint.Range, "0,0.6,0.01")] public float SynthAgPast = RecipeDefaults.AgPast;               // al parar: sigue bajando de tono
	[Export(PropertyHint.Range, "0,0.6,0.01")] public float SynthAgBackground = RecipeDefaults.AgBackground;   // sin gas: en segundo plano
	[Export(PropertyHint.Range, "0,0.6,0.01")] public float SynthAgLiftVolume = RecipeDefaults.AgLiftVolume;   // sin gas: volumen extra
	[Export(PropertyHint.Range, "0,0.6,0.01")] public float SynthAgDrop = RecipeDefaults.AgDrop;               // sin gas: bajada de vueltas, tono
	[Export(PropertyHint.Range, "0,0.8,0.01")] public float SynthAgDropRate = RecipeDefaults.AgDropRate;       // sin gas: frenada de los ciclos
	[Export(PropertyHint.Range, "0.3,3,0.1")] public float SynthAgDropTime = RecipeDefaults.AgDropTime;        // sin gas: tiempo de la bajada (s)
	[Export(PropertyHint.Range, "0.5,6,0.1")] public float SynthAgLow = RecipeDefaults.AgLow;                  // ciclos por s a 0 km/h
	[Export(PropertyHint.Range, "2,15,0.1")] public float SynthAgMid = RecipeDefaults.AgMid;                   // …a 200 km/h
	[Export(PropertyHint.Range, "6,30,0.1")] public float SynthAgHigh = RecipeDefaults.AgHigh;                 // …al empezar el difuminado
	[Export(PropertyHint.Range, "20,80,1")] public float SynthAgFade = RecipeDefaults.AgFade;                  // se difumina en los últimos (km/h)
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthAgDepth = RecipeDefaults.AgDepth;               // profundidad de la oscilación
	[Export(PropertyHint.Range, "1,8,1")] public int SynthAgSharp = RecipeDefaults.AgSharp;                     // forma (suave → seca)
	[Export(PropertyHint.Range, "0,80,1")] public float SynthAgWow = RecipeDefaults.AgWow;                     // vaivén de tono (cents)
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthAgBright = RecipeDefaults.AgBright;             // brillo con gas
	[Export(PropertyHint.Range, "0.25,2,0.01")] public float SynthAgOctave = RecipeDefaults.AgOctave;          // nota respecto al núcleo
	// Firma de tu nave (spec docs/sonido-4-nucleo2-firma.md, 4 y 10): VECTOR brillo de flujo, BLADE campo con tsik y HAMMER
	// subgrave con quejido al frenar
	[ExportSubgroup("Firma")]
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthSigGas = RecipeDefaults.SigGas;                // sube con el gas
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthSigMotion = RecipeDefaults.SigMotion;          // vibrato, temblor e irregularidad
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthSigEvents = RecipeDefaults.SigEvents;          // tsik y quejido
	// Soltar gas y frenar (spec docs/sonido-2-gas-freno.md, 8): solo tu nave
	[ExportSubgroup("Gas y freno")]
	[Export] public LiftSound SynthLiftSound = GasBrakeDefaults.Lift;                // al soltar: nada, petardeo, soplido o los dos
	[Export] public bool SynthRevDip = GasBrakeDefaults.RevDip;                      // bajón de vueltas
	[Export(PropertyHint.Range, "0,0.3,0.005")] public float SynthRevDipAmount = GasBrakeDefaults.RevDipAmount;
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthLiftVolume = GasBrakeDefaults.LiftVolume;
	[Export] public BrakeSound SynthBrakeSound = GasBrakeDefaults.Brake;             // al frenar: nada, aire, magnético o los dos
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthBrakeVolume = GasBrakeDefaults.BrakeVolume;
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthAirBrakeGain = GasBrakeDefaults.AirGain;       // aerofreno
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthMagneticGain = GasBrakeDefaults.MagneticGain;  // freno magnético
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthLiftMinSpeed = GasBrakeDefaults.LiftMinSpeed; // s (velocidad / punta base)
	[Export(PropertyHint.Range, "0.05,3,0.01")] public float SynthPopWindow = GasBrakeDefaults.PopWindow;     // s: τ de la ventana
	[Export(PropertyHint.Range, "0,60,0.5")] public float SynthPopRate = GasBrakeDefaults.PopRate;           // golpes por s
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthPopStrengthMin = GasBrakeDefaults.PopStrengthMin;
	[Export(PropertyHint.Range, "0.05,2,0.01")] public float SynthBlowDecay = GasBrakeDefaults.BlowDecay;      // s
	[Export(PropertyHint.Range, "50,4000,10")] public float SynthBlowBandBase = GasBrakeDefaults.BlowBandBase;  // Hz
	[Export(PropertyHint.Range, "0,6000,10")] public float SynthBlowBandRange = GasBrakeDefaults.BlowBandRange; // Hz
	[Export(PropertyHint.Range, "0.01,2,0.01")] public float SynthBrakeRise = GasBrakeDefaults.BrakeRise;      // s
	[Export(PropertyHint.Range, "0.01,2,0.01")] public float SynthBrakeFall = GasBrakeDefaults.BrakeFall;      // s
	[Export(PropertyHint.Range, "0,40,0.5")] public float SynthBeatBase = GasBrakeDefaults.BeatBase;          // latido: vueltas por s
	[Export(PropertyHint.Range, "0,40,0.5")] public float SynthBeatSpeed = GasBrakeDefaults.BeatSpeed;        // …+ esto · u
	// Válvula de descarga y golpe al retomar el gas (spec docs/sonido-3-motores-naves.md, 6.3, 7 y 11)
	[ExportSubgroup("Válvula y golpe")]
	[Export] public bool SynthValve = GasBrakeDefaults.Valve;
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthValveVolume = GasBrakeDefaults.ValveVolume;   // ov
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthBlowGain = GasBrakeDefaults.BlowGain;         // × del soplido al soltar
	[Export] public bool SynthKick = GasBrakeDefaults.Kick;
	[Export(PropertyHint.Range, "0,4,0.05")] public float SynthPopVolume = GasBrakeDefaults.PopVolume;       // × del petardeo («pujj»)
	[Export(PropertyHint.Range, "0.3,1.5,0.01")] public float SynthPopPitch = GasBrakeDefaults.PopPitch;      // × de sus frecuencias (menos = más grave)
	[Export(PropertyHint.Range, "0,6,0.05")] public float SynthKickVolume = GasBrakeDefaults.KickVolume;     // kv
	[Export(PropertyHint.Range, "0.25,1,0.01")] public float SynthKickLow = GasBrakeDefaults.KickLow;         // tono respecto al núcleo
	[Export(PropertyHint.Range, "0.1,1.2,0.01")] public float SynthKickRev = GasBrakeDefaults.KickRev;        // subida de tono
	[Export(PropertyHint.Range, "0.5,2,0.01")] public float SynthKickDuration = GasBrakeDefaults.KickDuration; // s
	[Export(PropertyHint.Range, "3,14,0.5")] public float SynthKickBoo = GasBrakeDefaults.KickBoo;           // Hz al empezar
	[Export(PropertyHint.Range, "2,12,0.5")] public float SynthKickAccel = GasBrakeDefaults.KickAccel;       // × al final
	[Export(PropertyHint.Range, "0.1,1.5,0.01")] public float SynthKickFade = GasBrakeDefaults.KickFade;      // s
	[Export(PropertyHint.Range, "0,0.5,0.01")] public float SynthKickGasThreshold = GasBrakeDefaults.KickGasThreshold;
	[Export(PropertyHint.Range, "0,30,0.5")] public float SynthKickStopSpeed = GasBrakeDefaults.KickStopSpeed;       // km/h
	[Export(PropertyHint.Range, "0,300,1")] public float SynthKickBoostMinSpeed = GasBrakeDefaults.KickBoostMinSpeed; // km/h
	[Export(PropertyHint.Range, "1,3,0.05")] public float SynthKickBoostDuration = GasBrakeDefaults.KickBoostDuration;
	[Export(PropertyHint.Range, "1,3,0.05")] public float SynthKickBoostPitch = GasBrakeDefaults.KickBoostPitch;
	[Export(PropertyHint.Range, "0,0.6,0.01")] public float SynthKickEnd = GasBrakeDefaults.KickEnd;       // subida de tono al final
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthKickEcho = GasBrakeDefaults.KickEcho;       // eco agudo al final
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthKickDuck = GasBrakeDefaults.KickDuck;       // el núcleo 2 espera al golpe
	// Cola del boost (spec docs/sonido-6-cola-boost.md, 7): VECTOR V3 estela de aire, BLADE B1 postquemador y HAMMER H3
	// turbina pesada. Para subirlas o bajarlas todas, el volumen, no los niveles (los niveles las igualan entre sí)
	[ExportSubgroup("Cola del boost")]
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthTailVolume = RecipeDefaults.TailVolume;
	[Export] public bool SynthTailShortOnCancel = RecipeDefaults.TailShortOnCancel;                              // al cancelar frenando, la cola corta (si no, nada)
	[Export(PropertyHint.Range, "0.1,1,0.01")] public float SynthTailShortDuration = RecipeDefaults.TailShortDuration; // cola corta: × duración
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthTailShortDepth = RecipeDefaults.TailShortDepth;    // cola corta: profundidad de la caída
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthTailShortVolume = RecipeDefaults.TailShortVolume;  // cola corta: × volumen
	[Export(PropertyHint.Range, "0.3,4,0.05")] public float SynthTailDurVector = RecipeDefaults.TailDur[(int)BoostTailVoice.AirWake];        // s
	[Export(PropertyHint.Range, "0.3,4,0.05")] public float SynthTailDurBlade = RecipeDefaults.TailDur[(int)BoostTailVoice.Afterburner];     // s
	[Export(PropertyHint.Range, "0.3,4,0.05")] public float SynthTailDurHammer = RecipeDefaults.TailDur[(int)BoostTailVoice.HeavyTurbine];   // s
	[Export(PropertyHint.Range, "0,5,0.01")] public float SynthTailLevelVector = RecipeDefaults.TailLevel[(int)BoostTailVoice.AirWake];
	[Export(PropertyHint.Range, "0,5,0.01")] public float SynthTailLevelBlade = RecipeDefaults.TailLevel[(int)BoostTailVoice.Afterburner];
	[Export(PropertyHint.Range, "0,5,0.01")] public float SynthTailLevelHammer = RecipeDefaults.TailLevel[(int)BoostTailVoice.HeavyTurbine];
	// Aterrizaje (spec docs/sonido-7-aterrizaje.md v3.0, 6): el golpe medio entre naves de la sonido-8 con G y k de cada nivel
	// (el suave, sin roce ni chispas); uno para todas las naves. Los umbrales suave → medio → fuerte son los del grupo Vuelo. Para subirlo o
	// bajarlo, el volumen, no los niveles
	[ExportSubgroup("Aterrizaje")]
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthLandingVolume = RecipeDefaults.LandingVolume;
	[Export(PropertyHint.Range, "0,5,0.1")] public float SynthLandingMinSpeed = RecipeDefaults.LandingMinSpeed;   // m/s de caída: por debajo, nada
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthLandingSoftG = RecipeDefaults.LandingG[0];       // volumen G por nivel
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthLandingMediumG = RecipeDefaults.LandingG[1];
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthLandingStrongG = RecipeDefaults.LandingG[2];
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthLandingSoftK = RecipeDefaults.LandingK[0];         // brillo k por nivel
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthLandingMediumK = RecipeDefaults.LandingK[1];
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthLandingStrongK = RecipeDefaults.LandingK[2];
	// Golpes de choque (spec docs/sonido-8-choques.md, 9): barrera (B · pesado) y entre naves (A · dos cascos), medio y
	// fuerte; uno para todas las naves. Para subirlos o bajarlos, el volumen, no los niveles. Ventana y tope: sección 5
	[ExportSubgroup("Choques")]
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthCollisionVolume = RecipeDefaults.CollisionVolume;
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthHitMediumG = RecipeDefaults.HitG[0];   // volumen G por nivel
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthHitStrongG = RecipeDefaults.HitG[1];
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthHitMediumK = RecipeDefaults.HitK[0];     // brillo k por nivel
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthHitStrongK = RecipeDefaults.HitK[1];
	[Export(PropertyHint.Range, "0,3,0.05")] public float SynthHitSoundCooldown = (float)CollisionSoundGate.DefaultHitCooldown;   // s: un golpe por nave y tipo
	[Export(PropertyHint.Range, "1,16,1")] public int SynthMaxHitVoices = CollisionSoundGate.DefaultMaxVoices;   // golpes sonando a la vez entre todas
	// Roce continuo (sonido-8, 4): volumen, G de cada tipo y espera antes de apagarse si el contacto parpadea
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthScrapeVolume = RecipeDefaults.ScrapeVolume;
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthScrapeWallG = RecipeDefaults.ScrapeG[0];   // barrera
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthScrapeSideG = RecipeDefaults.ScrapeG[1];   // naves, de lado
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthScrapeRearG = RecipeDefaults.ScrapeG[2];   // naves, por detrás
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthScrapeHold = (float)CollisionSoundGate.DefaultScrapeHold;   // s
	// Lo de fuera de la nave oído desde cabina (sonido-7, decisión del usuario): paso bajo y realce de graves
	[ExportSubgroup("Cabina (exterior)")]
	[Export(PropertyHint.Range, "500,18000,10")] public float SynthCabinCutoff = RecipeDefaults.CabinCutoff;   // Hz
	[Export(PropertyHint.Range, "0,12,0.1")] public float SynthCabinShelf = RecipeDefaults.CabinShelfDb;        // dB a 120 Hz
	// Túneles (spec docs/sonido-9-tuneles.md, 8): eco y graves dentro y golpe de aire en las bocas. Si queda fuerte o flojo,
	// esto, no los valores del efecto
	[ExportSubgroup("Túneles")]
	[Export(PropertyHint.Range, "0,5,0.01")] public float SynthTunnelWet = RecipeDefaults.TunnelWet;
	[Export(PropertyHint.Range, "0,20,0.1")] public float SynthTunnelBass = RecipeDefaults.TunnelBass;            // dB
	[Export(PropertyHint.Range, "40,400,1")] public float SynthTunnelBassFreq = RecipeDefaults.TunnelBassFreq;    // Hz
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthTunnelCabin = RecipeDefaults.TunnelCabin;          // envío en cabina
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthMouthVolume = RecipeDefaults.MouthVolume;
	// Soplido de muros (spec docs/sonido-10-muros.md, 9): pegado a la barrera y rápido. Si queda fuerte o flojo, los dos
	// volúmenes, no los valores de la voz
	[ExportSubgroup("Muros")]
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthWallVolumeChase = RecipeDefaults.Wall.VolumeChase;
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthWallVolumeCabin = RecipeDefaults.Wall.VolumeCabin;
	[Export(PropertyHint.Range, "0.5,20,0.1")] public float SynthWallRange = RecipeDefaults.Wall.Range;        // m: empieza a sonar
	[Export(PropertyHint.Range, "0,5,0.05")] public float SynthWallFull = RecipeDefaults.Wall.Full;           // m: a tope
	[Export(PropertyHint.Range, "0,400,1")] public float SynthWallMinSpeed = RecipeDefaults.Wall.MinKmh;      // km/h de VECTOR
	[Export(PropertyHint.Range, "0,500,1")] public float SynthWallFullSpeed = RecipeDefaults.Wall.FullKmh;    // km/h de VECTOR
	// Aire al ir de lado en un trompo, un siniestro o cruzada tras un golpe (spec docs/naves-12-choques.md, 10.2), en todas las naves
	[ExportSubgroup("Trompo")]
	[Export(PropertyHint.Range, "0,3,0.01")] public float SpinAirVolume = RecipeDefaults.SpinAirVolume;
	// Tu nave destruida (spec docs/naves-13-destruccion.md, 9): × los volúmenes de la spec
	[ExportSubgroup("Destrucción (sonido)")]
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthBreakVolume = RecipeDefaults.BreakVolume;              // rotura
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthFallVolume = RecipeDefaults.FallVolume;                // golpes de la caída
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthDragVolume = RecipeDefaults.DragVolume;                // arrastre de chapa
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthDyingEngineVolume = RecipeDefaults.DyingEngineVolume;  // motor que se muere
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthScrapFireVolume = RecipeDefaults.ScrapFireVolume;      // fuego de la chatarra
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthCoolingVolume = RecipeDefaults.CoolingVolume;          // metal enfriándose
	// Pianos (spec docs/circuito-suelo-pianos-barrera.md, 15.2): el «brrrr» al pisarlos. Si queda fuerte o flojo, los dos
	// volúmenes
	[ExportSubgroup("Pianos")]
	[Export(PropertyHint.Range, "0,5,0.01")] public float SynthKerbVolumeChase = RecipeDefaults.Kerb.VolumeChase;
	[Export(PropertyHint.Range, "0,5,0.01")] public float SynthKerbVolumeCabin = RecipeDefaults.Kerb.VolumeCabin;
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthKerbStereo = RecipeDefaults.Kerb.Stereo;         // lado del piano
	[Export(PropertyHint.Range, "0,12,0.1")] public float SynthKerbCabinBody = RecipeDefaults.Kerb.CabinBodyDb;  // dB por debajo de 90 Hz en cabina
	[Export(PropertyHint.Range, "0,200,1")] public float SynthKerbMinSpeed = RecipeDefaults.Kerb.MinKmh;        // km/h de VECTOR
	[Export(PropertyHint.Range, "0,500,1")] public float SynthKerbFullSpeed = RecipeDefaults.Kerb.FullKmh;      // km/h de VECTOR
	// Rivales (spec docs/sonido-5-rivales-completos.md, 11; bloque «Rivales» de la maqueta): volumen de cada capa (1 = 100 %;
	// a 0 no se calcula), Doppler (1 = el real) y gas y freno retenidos para su sonido (la IA los pisa a pulsos)
	[ExportSubgroup("Idle")]   // nave parada (spec docs/naves-7-idle.md, 6): × los volúmenes de la maqueta
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthIdleHum = RecipeDefaults.Idle.Hum;       // zumbido de flotar
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthIdleJet = RecipeDefaults.Idle.Jet;       // thrusters
	[Export(PropertyHint.Range, "0,3,0.01")] public float SynthIdleVapor = RecipeDefaults.Idle.Vapor;   // vapor
	[Export(PropertyHint.Range, "0,1.5,0.01")] public float SynthIdleCore = RecipeDefaults.IdleCore;    // núcleo parado y sin gas

	[ExportSubgroup("Rivales")]
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalCoreLayer = MixDefaults.RivalCoreLayer;         // núcleo (soplo)
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalThrustLayer = MixDefaults.RivalThrustLayer;     // empuje
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalAntiGravLayer = MixDefaults.RivalAntiGravLayer; // núcleo 2 antigravedad
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalPassLayer = MixDefaults.RivalPassLayer;         // soplido al pasar
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalKickLayer = MixDefaults.RivalKickLayer;         // golpe al retomar el gas
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalSignatureLayer = MixDefaults.RivalSignatureLayer; // firma de la nave
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalEventsLayer = MixDefaults.RivalEventsLayer;   // tsik de BLADE y quejido de HAMMER
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalTail = MixDefaults.RivalTail;                   // cola del boost: × sobre la de tu nave
	[Export(PropertyHint.Range, "0,10,0.01")] public float SynthRivalLanding = MixDefaults.RivalLanding;             // aterrizaje: × sobre el de tu nave
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthRivalLandingFar = MixDefaults.RivalLandingFar;       // aterrizaje de lejos: 0 atenúa como el motor, 1 igual a cualquier distancia
	[Export(PropertyHint.Range, "0,10,0.01")] public float SynthRivalCollision = MixDefaults.RivalCollision;         // golpes de choque y roce: × sobre los de tu nave
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalWall = MixDefaults.RivalWall;                   // soplido de muros (rwall)
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalKerb = MixDefaults.RivalKerb;                   // pianos (rkerb)
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalHover = MixDefaults.RivalHover;                 // idle: × sobre el de tu nave
	[Export(PropertyHint.Range, "0,2,0.01")] public float SynthRivalDoppler = MixDefaults.RivalDoppler;             // Doppler
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthRivalGasHold = MixDefaults.RivalGasHold;             // s sin pisar para contar como suelto
	[Export(PropertyHint.Range, "0,1,0.01")] public float SynthRivalBrakeHold = MixDefaults.RivalBrakeHold;         // s que sigue frenando tras un pulso
	private static readonly EngineRecipe RecipeDefaults = new();
	private readonly EngineRecipe _engineRecipe = new();

	// Copia el subgrupo Núcleo (siempre el mismo objeto: sin basura)
	private void BuildEngineRecipe()
	{
		EngineRecipe r = _engineRecipe;
		r.Layers[EngineLayer.Core] = SynthCoreOn;
		r.Volumes[EngineLayer.Core] = SynthCoreVolume;
		r.Layers[EngineLayer.Rumble] = SynthRumbleOn;
		r.Volumes[EngineLayer.Rumble] = SynthRumbleVolume;
		r.Layers[EngineLayer.Thrust] = SynthThrustOn;
		r.Volumes[EngineLayer.Thrust] = SynthThrustVolume;
		r.Layers[EngineLayer.Air] = SynthAirOn;
		r.Volumes[EngineLayer.Air] = SynthAirVolume;
		r.Layers[EngineLayer.Boost] = SynthBoostOn;
		r.Volumes[EngineLayer.Boost] = SynthBoostVolume;
		r.Layers[EngineLayer.Turbine] = SynthTurbineOn;
		r.Volumes[EngineLayer.Turbine] = SynthTurbineVolume;
		r.Layers[EngineLayer.Jet] = SynthJetOn;
		r.Volumes[EngineLayer.Jet] = SynthJetVolume;
		r.Layers[EngineLayer.AntiGrav] = SynthAntiGravOn;
		r.Volumes[EngineLayer.AntiGrav] = SynthAntiGravVolume;
		r.Layers[EngineLayer.Signature] = SynthSignatureOn;
		r.Volumes[EngineLayer.Signature] = SynthSignatureVolume;
		r.Rise = SynthCoreRise;
		r.Saturation = SynthCoreSaturation;
		r.Push = SynthCorePush;
		r.Bright = SynthCoreBright;
		r.Wobble = SynthCoreWobble;
		r.WobbleFast = SynthCoreWobbleFast;
		r.WobbleDeep = SynthCoreWobbleDeep;
		r.CoreFadeFrom = SynthCoreFadeFrom;
		r.CoreFadeLevel = SynthCoreFadeLevel;
		r.FadeFrom = SynthRivalFadeFrom;
		r.FadeLevel = SynthRivalFadeLevel;
		r.Master = SynthCoreMaster;
		r.AgIn = SynthAgIn;
		r.AgBrake = SynthAgBrake;
		r.AgStop = SynthAgStop;
		r.AgPast = SynthAgPast;
		r.AgBackground = SynthAgBackground;
		r.AgLiftVolume = SynthAgLiftVolume;
		r.AgDrop = SynthAgDrop;
		r.AgDropRate = SynthAgDropRate;
		r.AgDropTime = SynthAgDropTime;
		r.AgLow = SynthAgLow;
		r.AgMid = SynthAgMid;
		r.AgHigh = SynthAgHigh;
		r.AgFade = SynthAgFade;
		r.AgDepth = SynthAgDepth;
		r.AgSharp = SynthAgSharp;
		r.AgWow = SynthAgWow;
		r.AgBright = SynthAgBright;
		r.AgOctave = SynthAgOctave;
		r.SigGas = SynthSigGas;
		r.SigMotion = SynthSigMotion;
		r.SigEvents = SynthSigEvents;
		r.TailVolume = SynthTailVolume;
		r.TailShortOnCancel = SynthTailShortOnCancel;
		r.TailShortDuration = SynthTailShortDuration;
		r.TailShortDepth = SynthTailShortDepth;
		r.TailShortVolume = SynthTailShortVolume;
		r.TailDur[(int)BoostTailVoice.AirWake] = SynthTailDurVector;
		r.TailDur[(int)BoostTailVoice.Afterburner] = SynthTailDurBlade;
		r.TailDur[(int)BoostTailVoice.HeavyTurbine] = SynthTailDurHammer;
		r.TailLevel[(int)BoostTailVoice.AirWake] = SynthTailLevelVector;
		r.TailLevel[(int)BoostTailVoice.Afterburner] = SynthTailLevelBlade;
		r.TailLevel[(int)BoostTailVoice.HeavyTurbine] = SynthTailLevelHammer;
		r.LandingVolume = SynthLandingVolume;
		r.LandingMinSpeed = SynthLandingMinSpeed;
		r.LandingG[0] = SynthLandingSoftG;
		r.LandingG[1] = SynthLandingMediumG;
		r.LandingG[2] = SynthLandingStrongG;
		r.LandingK[0] = SynthLandingSoftK;
		r.LandingK[1] = SynthLandingMediumK;
		r.LandingK[2] = SynthLandingStrongK;
		r.CollisionVolume = SynthCollisionVolume;
		r.HitG[0] = SynthHitMediumG;
		r.HitG[1] = SynthHitStrongG;
		r.HitK[0] = SynthHitMediumK;
		r.HitK[1] = SynthHitStrongK;
		r.ScrapeVolume = SynthScrapeVolume;
		r.ScrapeG[0] = SynthScrapeWallG;
		r.ScrapeG[1] = SynthScrapeSideG;
		r.ScrapeG[2] = SynthScrapeRearG;
		r.CabinCutoff = SynthCabinCutoff;
		r.CabinShelfDb = SynthCabinShelf;
		r.TunnelWet = SynthTunnelWet;
		r.TunnelBass = SynthTunnelBass;
		r.TunnelBassFreq = SynthTunnelBassFreq;
		r.TunnelCabin = SynthTunnelCabin;
		r.MouthVolume = SynthMouthVolume;
		r.SpinAirVolume = SpinAirVolume;
		r.BreakVolume = SynthBreakVolume;
		r.FallVolume = SynthFallVolume;
		r.DragVolume = SynthDragVolume;
		r.DyingEngineVolume = SynthDyingEngineVolume;
		r.ScrapFireVolume = SynthScrapFireVolume;
		r.CoolingVolume = SynthCoolingVolume;
		WallAirSettings w = r.Wall;
		w.VolumeChase = SynthWallVolumeChase;
		w.VolumeCabin = SynthWallVolumeCabin;
		w.Range = SynthWallRange;
		w.Full = SynthWallFull;
		w.MinKmh = SynthWallMinSpeed;
		w.FullKmh = SynthWallFullSpeed;
		KerbRumbleSettings k = r.Kerb;
		k.VolumeChase = SynthKerbVolumeChase;
		k.VolumeCabin = SynthKerbVolumeCabin;
		k.Stereo = SynthKerbStereo;
		k.CabinBodyDb = SynthKerbCabinBody;
		k.MinKmh = SynthKerbMinSpeed;
		k.FullKmh = SynthKerbFullSpeed;
		r.Wake.WakeVolume = WakeVolume;
		r.Wake.BurstVolume = BurstVolume;
		r.Wake.WakeCabin = WakeCabin;
		r.Wake.BurstCabin = BurstCabin;
		r.Idle.Hum = SynthIdleHum;
		r.Idle.Jet = SynthIdleJet;
		r.Idle.Vapor = SynthIdleVapor;
		r.IdleCore = SynthIdleCore;
	}

	private static readonly SynthMix MixDefaults = new();
	private readonly SynthMix _synthMix = new();
	private static readonly GasBrakeSettings GasBrakeDefaults = new();
	private readonly GasBrakeSettings _gasBrakeSettings = new();
	private readonly GasBrakeEvents _gasBrake = new();
	private readonly GasKick _gasKick = new();   // golpe al retomar el gas (sonido-3, 7)
	private SynthRandom _gasBrakeRng;
	private GasBrakeInput _gasBrakeInput;

	// Eventos de soltar gas y frenar de tu nave (para los efectos visuales y las pruebas)
	public GasBrakeEvents GasBrake => _gasBrake;
	// Los ajustes de gas y freno de tu nave: los rivales toman de aquí su bajón de vueltas (sonido-5, 2.4)
	public GasBrakeSettings SoundGasBrake => _gasBrakeSettings;

	// Copia el subgrupo Gas y freno al objeto de ajustes (siempre el mismo: sin basura)
	private void BuildGasBrakeSettings()
	{
		GasBrakeSettings g = _gasBrakeSettings;
		g.Lift = SynthLiftSound;
		g.Brake = SynthBrakeSound;
		g.RevDip = SynthRevDip;
		g.RevDipAmount = SynthRevDipAmount;
		g.LiftVolume = SynthLiftVolume;
		g.BrakeVolume = SynthBrakeVolume;
		g.AirGain = SynthAirBrakeGain;
		g.MagneticGain = SynthMagneticGain;
		g.BlowDecay = SynthBlowDecay;
		g.BlowBandBase = SynthBlowBandBase;
		g.BlowBandRange = SynthBlowBandRange;
		g.LiftMinSpeed = SynthLiftMinSpeed;
		g.PopWindow = SynthPopWindow;
		g.PopRate = SynthPopRate;
		g.PopStrengthMin = SynthPopStrengthMin;
		g.BrakeRise = SynthBrakeRise;
		g.BrakeFall = SynthBrakeFall;
		g.BeatBase = SynthBeatBase;
		g.BeatSpeed = SynthBeatSpeed;
		g.Valve = SynthValve;
		g.ValveVolume = SynthValveVolume;
		g.BlowGain = SynthBlowGain;
		g.Kick = SynthKick;
		g.PopVolume = SynthPopVolume;
		g.PopPitch = SynthPopPitch;
		g.KickVolume = SynthKickVolume;
		g.KickLow = SynthKickLow;
		g.KickRev = SynthKickRev;
		g.KickDuration = SynthKickDuration;
		g.KickBoo = SynthKickBoo;
		g.KickAccel = SynthKickAccel;
		g.KickFade = SynthKickFade;
		g.KickGasThreshold = SynthKickGasThreshold;
		g.KickStopSpeed = SynthKickStopSpeed;
		g.KickBoostMinSpeed = SynthKickBoostMinSpeed;
		g.KickBoostDuration = SynthKickBoostDuration;
		g.KickBoostPitch = SynthKickBoostPitch;
		g.KickEnd = SynthKickEnd;
		g.KickEcho = SynthKickEcho;
		g.KickDuck = SynthKickDuck;
	}

	// Soltar gas y frenar (sonido-2, 3): cada frame, con las entradas del último paso; los golpes y el soplido van al
	// sintetizador en este mismo frame (su _Process, el del hijo, viene después), y a la vez nace la bola de fuego de cada
	// golpe (sonido-2b). Con la pausa no corre.
	private void UpdateGasBrake(float dt)
	{
		if (_gasBrakeRng == null)
			return;
		BuildGasBrakeSettings();
		BuildEngineRecipe();
		_gasBrake.Update(dt, _gasBrakeInput, _gasBrakeSettings, _gasBrakeRng);
		GasBrakeInput gi = _gasBrakeInput;
		_gasKick.Update(dt, gi.Gas, gi.Boost, gi.SpeedKmh, _gasBrakeSettings);
		_engineSound?.Feed(_gasBrake, _gasKick, AutopilotActive);   // con el piloto (F7), sin petardeos ni válvula

		BuildAfterfireSettings();
		bool low = ActiveSettings.ParticlesLevel == 0;
		_afterfire.Update(dt, _gasBrake, low);
		// Pop del golpe al retomar (sonido-3, 7.4): una bola en cada boca, con a = 1 y 0,9 (con una sola boca, una)
		if (_gasKick.HasPop && gi.Nozzles > 0)
		{
			_afterfire.Spawn(1f, 0, low);
			if (gi.Nozzles > 1)
				_afterfire.Spawn(0.9f, 1, low);
		}
		_afterfireView?.Show(_afterfire, View == CameraView.Chase && !_ship.Destroyed, AfterfireFloor(), _ship.IdleTransform);
	}

	// La pista bajo la nave en los ejes del cuerpo: a la altura de vuelo, o más abajo en las crestas
	private float AfterfireFloor() =>
		Physics.HasSurface ? Mathf.Min(-Track.ShipHover, Physics.Surface.Height - GlobalPosition.Y) : -Track.ShipHover;

	[ExportGroup("Petardeo")]   // bola de fuego de cada golpe del petardeo (spec docs/sonido-2b-petardeo-bola-fuego.md, 5); solo tu nave
	[Export(PropertyHint.Range, "0,3,0.05")] public float AfterfireSize = AfterfireDefaults.Size;
	[Export(PropertyHint.Range, "0,4,0.05")] public float AfterfireBrightness = AfterfireDefaults.Brightness;
	[Export] public bool AfterfireReflection = AfterfireDefaults.Reflection;                                  // reflejo en la pista
	[Export(PropertyHint.Range, "0.05,1,0.01")] public float AfterfireBallLife = AfterfireDefaults.BallLife;   // s
	[Export(PropertyHint.Range, "0,2,0.01")] public float AfterfireBallBehind = AfterfireDefaults.BallBehind; // m tras la boca
	[Export(PropertyHint.Range, "0,2,0.01")] public float AfterfireBallRadiusStart = AfterfireDefaults.BallRadiusStart; // m
	[Export(PropertyHint.Range, "0,3,0.01")] public float AfterfireBallRadiusGrow = AfterfireDefaults.BallRadiusGrow;   // m
	[Export(PropertyHint.Range, "0,2,0.01")] public float AfterfireBallDeform = AfterfireDefaults.BallDeform;
	[Export(PropertyHint.Range, "0,6,0.05")] public float AfterfireBallGlow = AfterfireDefaults.BallGlow;       // × (1 − k)
	[Export(PropertyHint.Range, "0,2,0.05")] public float AfterfireBallGlowBase = AfterfireDefaults.BallGlowBase;
	[Export(PropertyHint.Range, "0.02,1,0.01")] public float AfterfireFlashLife = AfterfireDefaults.FlashLife;  // s
	[Export(PropertyHint.Range, "0,2,0.01")] public float AfterfireFlashBehind = AfterfireDefaults.FlashBehind; // m
	[Export(PropertyHint.Range, "0,5,0.05")] public float AfterfireFlashSize = AfterfireDefaults.FlashSize;     // m
	[Export(PropertyHint.Range, "0,5,0.05")] public float AfterfireFlashGain = AfterfireDefaults.FlashGain;
	[Export(PropertyHint.Range, "0.02,1,0.01")] public float AfterfireReflectionLife = AfterfireDefaults.ReflectionLife;     // s
	[Export(PropertyHint.Range, "0,3,0.05")] public float AfterfireReflectionBehind = AfterfireDefaults.ReflectionBehind;   // m
	[Export(PropertyHint.Range, "0,10,0.1")] public float AfterfireReflectionWidth = AfterfireDefaults.ReflectionWidth;     // m
	[Export(PropertyHint.Range, "0,12,0.1")] public float AfterfireReflectionLength = AfterfireDefaults.ReflectionLength;   // m
	[Export(PropertyHint.Range, "0,5,0.05")] public float AfterfireReflectionGain = AfterfireDefaults.ReflectionGain;

	private static readonly AfterfireSettings AfterfireDefaults = new();
	private readonly AfterfireFx _afterfire = new(System.Random.Shared.Next());
	private AfterfireView _afterfireView;

	// Bolas de fuego del petardeo (para las pruebas)
	public AfterfireFx Afterfire => _afterfire;

	// Copia el grupo Petardeo a los ajustes de la bola de fuego (siempre el mismo objeto: sin basura)
	private void BuildAfterfireSettings()
	{
		AfterfireSettings s = _afterfire.Settings;
		s.Size = AfterfireSize;
		s.Brightness = AfterfireBrightness;
		s.Reflection = AfterfireReflection;
		s.BallLife = AfterfireBallLife;
		s.BallBehind = AfterfireBallBehind;
		s.BallRadiusStart = AfterfireBallRadiusStart;
		s.BallRadiusGrow = AfterfireBallRadiusGrow;
		s.BallDeform = AfterfireBallDeform;
		s.BallGlow = AfterfireBallGlow;
		s.BallGlowBase = AfterfireBallGlowBase;
		s.FlashLife = AfterfireFlashLife;
		s.FlashBehind = AfterfireFlashBehind;
		s.FlashSize = AfterfireFlashSize;
		s.FlashGain = AfterfireFlashGain;
		s.ReflectionLife = AfterfireReflectionLife;
		s.ReflectionBehind = AfterfireReflectionBehind;
		s.ReflectionWidth = AfterfireReflectionWidth;
		s.ReflectionLength = AfterfireReflectionLength;
		s.ReflectionGain = AfterfireReflectionGain;
	}

	// La mezcla del sonido del motor de los rivales y la receta del núcleo (la de tu nave, que también usan ellos): se
	// copian del Inspector cada paso, así un cambio se oye al momento (siempre el mismo objeto: sin basura)
	public SynthMix SoundMix => _synthMix;
	public EngineRecipe SoundRecipe => _engineRecipe;
	public RivalVoiceGroup RivalVoices { get; } = new();   // volumen de conjunto de los rivales, uno por carrera
	// Cálculo del aterrizaje de los rivales (sonido-7, 5): un hilo para todos, una plaza por rival (RivalSynthView), uno por carrera
	public LandingRenderer RivalLandings => _rivalLandings ??= new LandingRenderer(AudioServer.GetMixRate(), 0);
	private LandingRenderer _rivalLandings;
	// Cálculo de los golpes de choque de los rivales (sonido-8, 6): un hilo para todos, dos plazas por rival, uno por carrera
	public CollisionRenderer RivalHits => _rivalHits ??= new CollisionRenderer(AudioServer.GetMixRate(), 0);
	private CollisionRenderer _rivalHits;
	// Túneles (sonido-9): el búfer de los envíos de los rivales al eco y el cálculo de sus golpes de boca (un hilo para todos,
	// una plaza por rival); null sin túneles
	public TunnelSendBus TunnelBus { get; private set; }
	public MouthRenderer RivalMouths => TunnelBus == null ? null : _rivalMouths ??= new MouthRenderer(AudioServer.GetMixRate(), 0);
	private MouthRenderer _rivalMouths;

	private void BuildSynthMix()
	{
		SynthMix m = _synthMix;
		m.Master = SynthMaster;
		m.AudioLead = SynthAudioLead;
		if (_engineSound != null)
			_engineSound.Lead = SynthAudioLead;
		m.RivalVolume = SynthRivalVolume;
		m.RivalReach = SynthRivalReach;
		m.RivalIdleLevel = SynthRivalIdleLevel;
		m.RivalIdleSpeed = SynthRivalIdleSpeed;
		m.RivalGroup = SynthRivalGroup;
		m.RivalCoreLayer = SynthRivalCoreLayer;
		m.RivalThrustLayer = SynthRivalThrustLayer;
		m.RivalAntiGravLayer = SynthRivalAntiGravLayer;
		m.RivalPassLayer = SynthRivalPassLayer;
		m.RivalKickLayer = SynthRivalKickLayer;
		m.RivalSignatureLayer = SynthRivalSignatureLayer;
		m.RivalEventsLayer = SynthRivalEventsLayer;
		m.RivalTail = SynthRivalTail;
		m.RivalLanding = SynthRivalLanding;
		m.RivalLandingFar = SynthRivalLandingFar;
		m.RivalCollision = SynthRivalCollision;
		m.RivalWall = SynthRivalWall;
		m.RivalKerb = SynthRivalKerb;
		m.RivalHover = SynthRivalHover;
		m.RivalDoppler = SynthRivalDoppler;
		m.RivalGasHold = SynthRivalGasHold;
		m.RivalBrakeHold = SynthRivalBrakeHold;
	}

	// Copia el grupo Visión túnel al objeto de ajustes (siempre el mismo: sin basura por paso)
	private TunnelVisionSettings BuildTunnelSettings()
	{
		TunnelVisionSettings s = _tunnelSettings;
		s.SpeedStart = TunnelSpeedStart;
		s.SpeedWeight = TunnelSpeedWeight;
		s.BoostWeight = TunnelBoostWeight;
		s.Max = TunnelMax;
		s.SmoothTime = TunnelSmoothing;
		s.Blur = TunnelBlur;
		s.Darken = TunnelDarken;
		s.Halo = TunnelHalo;
		s.MaskStart = TunnelMaskStart;
		s.MaskFull = TunnelMaskFull;
		s.VignetteStart = TunnelVignetteStart;
		s.Samples = TunnelSamples;
		s.SamplesLow = TunnelSamplesLow;
		s.AberrationMax = TunnelAberrationMax;
		s.AberrationBase = TunnelAberrationBase;
		s.CockpitFactor = TunnelCockpitFactor;
		s.ChaseFactor = TunnelChaseFactor;
		return s;
	}

	[ExportGroup("Cámara de tercera persona")]
	[Export] public float CameraFollow = 6f;     // más alto = cámara más pegada, menos efecto dron
	[Export] public float BaseFov = 75f;
	[Export] public float MaxFov = 95f;
	[Export] public float CameraUpSmoothing = 0.3f;   // s: el "arriba" de la cámara sigue al de la superficie (y al del mundo en el aire)

	// La física de cada paso (boost, dinámica, barreras y capa vertical)
	private readonly ShipPhysics _physics = new();
	private readonly ShipBank _bank = new();
	private readonly CockpitBank _cockpitBank = new();
	private readonly CameraVibration _vibration = new();
	private readonly BoostCameraEffect _boostCamera = new();
	private readonly CameraEffectSettings _cameraEffects = new();
	private readonly ShipAttitude _attitude = new();
	private readonly LandingCompression _compression = new();
	private readonly TunnelVisionState _tunnel = new();
	private TunnelVisionView _tunnelView;
	private EngineSynthView _engineSound;
	private CameraShake _shake;
	private CockpitCrashFeel _crashFeel;
	// Piano (spec docs/circuito-suelo-pianos-barrera.md, 8.3): contacto de este paso (lo pone Main), amplitud y reloj
	private float _kerbHit;
	private float _kerbAmplitude;
	private float _kerbTime;
	private Spaceship _ship;
	// Idle (spec docs/naves-7-idle.md): se calcula en cada frame y mueve el casco dentro de la nave, que coloca la física
	private IdleMotion _idle;
	private LiftState _lift;
	// Movimiento en marcha (spec docs/naves-8-movimiento.md): va en el paso de física, que ya mueve la nave
	private RideMotion _ride;
	private IdlePose _shownIdle;
	private Cockpit _cockpit;
	private ChaseCamera _chaseCam;
	private readonly ChaseCameraLife _chaseLife = new();
	private readonly CockpitRide _cockpitRide = new();
	private readonly CrashCamera _crashCamera = new();
	private bool _forcedOutside;   // CrashCamera.Outside, o destruida: la vista exterior, sea cual sea la elegida
	private DestroyedBody _destroyedBody;   // null sin preparar (TIME TRIAL)
	private float _destroyedBarrier;        // m del eje a la barrera
	private CameraKick _destroyedKick;      // el del choque que la destruyó, hasta el paso siguiente
	private RaceSession _race;

	private bool _chaseView = true;
	private bool _inputBlocked;

	private AutopilotDriver _autopilot;
	private TrackFrame _trackFrame;
	private float _trackWidth;

	public bool AutopilotActive => _autopilot != null;
	public bool AutopilotUsed { get; private set; }

	// Choque con las otras naves (IContactShip): el jugador es el 0
	public int Id => 0;
	public ShipShape Shape => ShipShape.From(ExteriorVisual);
	public HullShape ContactHull => Physics.UseHull ? ExteriorVisual.CollisionShape : null;
	public ShipPhysics Physics => _physics;
	// Node3D ya tiene Position (la local): esta es la del contacto, en el mundo
	System.Numerics.Vector3 IContactShip.Position => ToNumerics(GlobalPosition);
	public System.Numerics.Vector3 PreviousPosition { get; private set; }
	public PassableState Passable { get; } = new();

	// Su nave dibujada (las chispas de sus luces las suelta Main)
	public Spaceship ShipView => _ship;

	// Rebufo (spec docs/rivales-4-personalidades.md, 4.1): lo actualiza RivalField con las demás naves; lo usa el paso
	// siguiente al montar ShipTuning. En TIME TRIAL no hay nadie: siempre 0.
	public Slipstream Slipstream { get; } = new();
	private float _airLineTime;
	public bool CanCollide => _race != null && _race.CanDrive;

	// Separación de otra nave: la barrera otra vez, sin que pase tiempo
	public void MoveBy(NVec2 delta)
	{
		System.Numerics.Vector3 position = ToNumerics(GlobalPosition);
		position.X += delta.X;
		position.Z += delta.Y;
		_physics.AfterContactMove(ref position);
		GlobalPosition = new Vector3(position.X, position.Y, position.Z);
	}

	private ShipDynamics Dynamics => _physics.Dynamics;
	private ShipBoost Boost => _physics.Boost;
	private int _boostEndsHeard;   // finales del impulso que ya han dado su cola (sonido-6)
	private ShipVertical Vertical => _physics.Vertical;

	// Parpadeo de las aristas dañadas de la nave y de la cabina (null hasta que hay daño)
	private EdgeFlicker _shipFlicker;
	private EdgeFlicker _cockpitFlicker;
	private readonly System.Random _flickerRandom = new();
	private readonly int _glassSeed = System.Random.Shared.Next();   // sitio de las grietas del cristal, una vez por carrera
	private int _damageLevel;

	// Factores de la velocidad punta y del giro (los daños los bajan; 1 = sin efecto).
	// Se aplican sobre MaxSpeed y TurnRate al pasar los parámetros al modelo, sin cambiarlos.
	public float TopSpeedFactor { get; set; } = 1f;
	public float TurnRateFactor { get; set; } = 1f;

	// Si se puede activar el boost (los daños de nivel 3 lo bloquean): las cargas se siguen ganando
	// y un impulso en curso no se corta
	public bool BoostAllowed
	{
		get => Boost.ActivationAllowed;
		set => Boost.ActivationAllowed = value;
	}

	// Velocidad real actual en m/s (la usa el HUD)
	public float Speed => Dynamics.RealSpeed;

	// Contacto con la barrera en el último paso de física (lo lee Main para el destello)
	public BarrierTouch LastBarrierTouch => _physics.LastBarrierTouch;

	// Velocidad máxima con un boost desde la punta (m/s): tope de la barra de velocidad del HUD
	public float BoostedTopSpeed => MaxSpeed + OwnBoostGain;

	// Cargas de boost disponibles y si el cooldown está activo (las lee el HUD junto con BoostMaxCharges)
	public int BoostCharges => Boost.Charges;
	public bool BoostCooldownActive => Boost.IsCooldownActive;
	public bool BoostBlocked => !Boost.ActivationAllowed;

	// La nave va por el aire (tras despegar en una cresta): el atasco no cuenta
	public bool IsAirborne => Vertical.Airborne;
	// En el último paso de física: si aterrizó y con qué velocidad de caída contra la superficie (m/s)
	public bool JustLanded => Vertical.Landed;
	public float LandingSpeed => Vertical.LandingSpeed;
	// m/s, positiva hacia arriba (con la planta, la velocidad en el mundo)
	public float VerticalSpeed => Destroyed ? _destroyedBody.Velocity.Y : Vertical.VerticalSpeed;
	// Umbrales del aterrizaje (spec docs/pista-3d.md, 3.4), también para los efectos de los rivales
	public LandingSettings LandingThresholds => BuildLandingSettings();

	// El cuadro de mando enseña el daño (RACE). En TIME TRIAL no hay daños: se queda apagado.
	public bool CockpitDamageEnabled { get; set; }

	// Tus faros (spec docs/luces-faros.md, 3): la noche y el túnel los pone Main; el botón, aquí
	public Headlights Headlights { get; } = new();

	// Vista de cámara actual y su cambio con la tecla C
	public CameraView View => _chaseView || _forcedOutside ? CameraView.Chase : CameraView.Cockpit;
	public event System.Action<CameraView> ViewChanged;

	// Qué se enseña en la vista actual, según la cabina de la nave que se conduce
	public CockpitViewRules ViewRules => CockpitViewRules.For(View, _cockpit.Screens3DShowHud);

	// Entorno de la cabina 3D de la nave que se conduce (cambia con el panel de ajuste, que avisa con ViewChanged)
	public Godot.Environment CockpitEnvironment => _cockpit?.Environment3D;

	// Visión túnel en pantalla (capa 1), que lleva también la viñeta y el grano de la atmósfera
	public TunnelVisionView TunnelView => _tunnelView;

	// Rotación de la nave en el mundo (rumbo + movimiento en marcha), sin el idle, que va dentro de ella, ni lo que vibra a más
	// de 10 Hz: la graba el fantasma, a 20 Hz (spec docs/naves-8-movimiento.md, 5.2)
	public Quaternion ShipRotation => (GlobalBasis * Basis.FromEuler(_steadyRotation)).GetRotationQuaternion();
	private Vector3 _steadyRotation;

	// Hacia dónde apunta el morro, en planta (X, Z del mundo): el frente del radar y el minimapa
	public System.Numerics.Vector2 PlanForward => Dynamics.Forward;

	// Rozaduras del casco (spec docs/efectos-5-danos-casco.md): las pone Main con los golpes de la carrera (solo RACE)
	private readonly HullWear _hullWear = new(HullWearSettings.Default);
	private int _hullWearVersion;

	public void WearBarrier(in BarrierTouch touch, float dt)
	{
		if (!touch.Contact)
			return;
		_hullWear.Barrier(touch.Side, touch.Level, touch.IsNewImpact, dt);
		PushHullWear();
	}

	public void WearShip(NVec2 point, ImpactLevel level, bool isNewImpact, float dt)
	{
		ShipVisualProfile visual = ExteriorVisual;
		_hullWear.ContactAt(point, new NVec2(GlobalPosition.X, GlobalPosition.Z), Dynamics.Yaw, visual.CollisionFront,
			visual.CollisionBack, level, isNewImpact, dt);
		PushHullWear();
	}

	private void PushHullWear()
	{
		if (_hullWear.Version == _hullWearVersion)
			return;
		_hullWearVersion = _hullWear.Version;
		_ship.SetHullWear(_hullWear.Zones);
	}

	// Velocidad real en planta (X, Z del mundo): la que heredan las chispas de los choques
	public System.Numerics.Vector2 PlanVelocity => Dynamics.Velocity;

	// Derrape, para sus efectos: si derrapa y su ángulo de deslizamiento (radianes; positivo = desliza a la derecha)
	public bool Drifting => Dynamics.Drifting;
	public float SlipAngle => Dynamics.SlipAngle;

	// La nave que se ve (con F10, la del panel): su semiancho y dónde roza al derrapar
	public float CollisionHalfWidth => ExteriorVisual.CollisionHalfWidth;
	// Perfil visual de la nave que se ve (F10 lo cambia)
	public ShipVisualProfile ExteriorProfile => ExteriorVisual;
	public DriftContactShape DriftContact => ExteriorVisual.DriftContact;

	// La nave que se ve en el mundo, con su inclinación y su cabeceo (de ahí nacen las chispas del derrape)
	public Transform3D HullTransform => _ship.DrawnTransform;
	public Spaceship Hull => _ship;
	// Sus bocas de sustentación (con F10, otras), para su vapor
	public LiftState Lift => _lift;

	// Distancia sobre el eje de la pista desde la meta (m), la de la superficie bajo la nave
	public float TrackDistance => _physics.HasSurface ? _physics.Surface.Frame.Distance : 0f;

	// Vuelta para las pantallas de la cabina: el texto del HUD y lo recorrido (0–1). Los pone Main.
	private string _cockpitLapText = "";
	private float _cockpitLapFraction;

	public void SetCockpitLap(string text, float fraction)
	{
		_cockpitLapText = text;
		_cockpitLapFraction = fraction;
	}

	// Los hilos del aterrizaje, de los golpes y de los golpes de boca de los rivales se paran con la carrera
	public override void _ExitTree()
	{
		_rivalLandings?.Dispose();
		_rivalHits?.Dispose();
		_rivalMouths?.Dispose();
	}

	public override void _Ready()
	{
		MotionMode = MotionModeEnum.Floating;

		AddChild(new CollisionShape3D
		{
			Name = "CollisionShape3D",
			Shape = new BoxShape3D { Size = ShipLineMesh.ToGodot(Definition.Visual.PhysicsBoxSize) },
			Position = ShipLineMesh.ToGodot(Definition.Visual.PhysicsBoxCenter)
		});

		_ship = new Spaceship { Name = "Spaceship", Visual = Definition.Visual, Use3DHull = true };
		_ship.SetHull3DSettings(BuildHull3DSettings());
		_ship.EnableThrusters(BuildThrusterSettings(), 0f);
		_ship.EnableLift(0f);
		_ship.EnableLights(BuildLightSettings(), highBeams: true);
		// Con la pintura por defecto; la guardada llega después (SetHullPaint)
		_trailSettings = BuildTrailSettings();
		_ship.EnableTrails(_trailSettings, WingTrailPalette.For(Definition.Id, -1, _trailSettings));
		// Los faros alumbran como si el casco no se moviera
		var lightMount = new Node3D { Name = "LightMount" };
		_ship.LightMount = lightMount;
		AddChild(_ship);
		AddChild(lightMount);
		_idle = new IdleMotion(Definition.Visual.Idle, Id, new System.Random(IdleMotion.SeedFor(Id)));
		_lift = BuildLift();
		_ride = new RideMotion(Definition.Visual.Ride, Definition.Visual.RideExtremes, Id, Definition.Visual.RolledExtremes);

		_cockpit = new Cockpit { Name = "Cockpit", Visual = Definition.Visual, Settings3D = BuildCockpit3DSettings() };
		AddChild(_cockpit);
		_ship.SetNoseCopy(_cockpit.NoseCopy);

		_chaseCam = new ChaseCamera { Name = "ChaseCamera" };
		_chaseCam.SetLife(_chaseLife);
		_chaseCam.SetCrash(_crashCamera);
		AddChild(_chaseCam);

		_tunnelView = new TunnelVisionView { Name = "TunnelVision" };
		_tunnelView.SetSettings(BuildTunnelSettings());
		AddChild(_tunnelView);

		// Bola de fuego del petardeo (spec docs/sonido-2b-petardeo-bola-fuego.md)
		_afterfireView = new AfterfireView { Name = "Afterfire" };
		_afterfireView.Setup(_ship, this);
		_afterfireView.SetShip(ExteriorVisual);
		AddChild(_afterfireView);

		// Sonido del motor sintetizado: el núcleo de la nave (spec docs/sonido-3-motores-naves.md)
		BuildSynthMix();
		BuildEngineRecipe();
		_engineSound = new EngineSynthView { Name = "EngineSound" };
		_engineSound.Setup(_engineRecipe, CoreCatalog.For(Definition.Id), System.Random.Shared.Next(), KerbRumbleVoice.SeedFor(Definition.Id, 1));
		BuildGasBrakeSettings();
		_engineSound.SetGasBrake(_gasBrakeSettings);
		_engineSound.SetIdleProfile(Definition.Visual.Idle);
		_engineSound.SetTrackSfx(_trackSfx);
		_gasBrakeRng = new SynthRandom(System.Random.Shared.Next());
		AddChild(_engineSound);

		_physics.Place(ToNumerics(GlobalPosition), 0f, 0f, BuildOwnBoostTuning());
		_shake = new CameraShake(BuildShakeSettings());
		_chaseCam.Snap(GlobalPosition, Dynamics.Yaw, SpeedFactor(), CameraSettings(), Vector3.Up);
		ApplyView();
	}

	// Radar y minimapa para las pantallas de la cabina 3D: los lleva Main; aquí solo se pasan
	public void SetCockpitRadar(Vectory.Radar.RadarSweep sweep, Vectory.Radar.MinimapPath path, float windowRadius, System.Collections.Generic.IReadOnlyList<Vectory.Radar.RaceShip> ships)
	{
		_cockpit.SetRadar(sweep, path, windowRadius, ships);
	}

	public void SetCockpitMinimapPose(NVec2 self, NVec2 planForward)
	{
		_cockpit.SetMinimapPose(self, planForward);
	}

	// Le dice al jugador sobre qué circuito conducir (sin circuito no hay límites)
	public void SetTrack(Track track)
	{
		if (track != null && track.IsBuilt)
		{
			_physics.SetTrack(track.Frame, track.BarrierOffset);
			_chaseCam.SetTrack(track.Frame, track.BarrierOffset);
			_trackFrame = track.Frame;
			_trackWidth = track.TrackWidth;
		}
		else
		{
			_physics.SetTrack(null, 0f);
			_chaseCam.SetTrack(null, 0f);
			_trackFrame = null;
		}
	}

	// Piloto automático (solo depuración, spec docs/naves-6-equilibrio.md, 4.7): conduce en lugar del teclado, sin boost.
	// Una vez usado, esta carrera no guarda récord ni fantasma, aunque se quite.
	public void SetAutopilot(bool active)
	{
		_autopilot = active && _trackFrame != null ? BuildAutopilot() : null;
		AutopilotUsed |= _autopilot != null;
	}

	// Con los valores de hoy: el bloque GLOBAL no le llega
	private AutopilotDriver BuildAutopilot()
	{
		return AutopilotDriver.Create(_trackFrame, _trackWidth, ExteriorVisual.CollisionHalfWidth, TodayTechnical,
			BuildPhysicsSettings(), AutopilotSettings.Default);
	}

	private ShipInput AutopilotInput()
	{
		Vector3 p = GlobalPosition;
		_autopilot.CanTurnAround = _physics.UseCrash;
		return _autopilot.Drive(new PilotState(new NVec2(p.X, p.Z), Dynamics.Velocity, Dynamics.Yaw, Dynamics.Steer,
			Dynamics.Speed, _physics.Surface.Distance, _physics.Surface.Frame.Bank, _physics.Spin.Spinning));
	}

	// Carrera en la que participa: la nave le pasa su posición cada paso y le pregunta si puede conducir
	public void SetRaceSession(RaceSession race)
	{
		_race = race;
	}

	// Panel de ajuste: conducción, ancho, casco, cabina y encuadres de otra nave o con otros valores, en plena carrera.
	// Conserva posición, dirección, velocidad, boost y daño; si la velocidad pasa de la nueva punta, se pierde con la
	// regla de siempre. La caja física y la posición no cambian.
	public void ApplyTuningLab(ShipTuning technical, ShipVisualProfile visual)
	{
		if (Destroyed)
			return;   // ya es chatarra
		_labTuning = technical;
		_labVisual = visual;
		if (AutopilotActive)
			_autopilot = BuildAutopilot();

		if (visual == _ship.Visual)
			return;
		_ship.SetVisual(visual);
		RefreshTrailColors();
		RebuildDestroyedBody();
		_physics.ClearCrash();
		_crashCamera.ResetKick();
		_idle.SetProfile(visual.Idle);
		_lift = BuildLift();
		_ride.SetShip(visual.Ride, visual.RideExtremes, visual.RolledExtremes);
		_cockpit.SetVisual(visual);
		_ship.SetNoseCopy(_cockpit.NoseCopy);
		_afterfireView.SetShip(visual);
		_engineSound?.SetCore(CoreCatalog.For(LabShipId(visual)), KerbRumbleVoice.SeedFor(LabShipId(visual), 1));
		_engineSound?.SetIdleProfile(visual.Idle);
		RebuildFlicker();
		ApplyView();
		ViewChanged?.Invoke(View);
	}

	// El id de la nave a la que pertenece un perfil visual del panel (la tuya si no es de ninguna)
	private string LabShipId(ShipVisualProfile visual)
	{
		foreach (ShipDefinition d in ShipDefinitions.All)
		{
			if (d.Visual == visual)
				return d.Id;
		}
		return Definition.Id;
	}

	// El casco y la cabina nuevos tienen otro número de aristas: mismo nivel de daño, con las aristas sorteadas de nuevo
	private void RebuildFlicker()
	{
		if (_shipFlicker == null)
			return;

		int level = _shipFlicker.Level;
		EdgeFlickerSettings settings = BuildFlickerSettings();
		_shipFlicker = new EdgeFlicker(_ship.EdgeCount, settings, _flickerRandom);
		_cockpitFlicker = new EdgeFlicker(_cockpit.EdgeCount, settings, _flickerRandom);
		_shipFlicker.SetLevel(level);
		_cockpitFlicker.SetLevel(level);
		_ship.ShowEdgeFlicker(_shipFlicker, FlickerOpacity);
		_cockpit.ShowEdgeFlicker(_cockpitFlicker);
	}

	// Salida lanzada (GO! de TIME TRIAL): la nave pasa de golpe a "speed" m/s hacia donde apunta
	// (a lo largo de la superficie: sigue en el suelo)
	public void Launch(float speed)
	{
		Dynamics.Reset(Dynamics.Yaw, speed);
		_idle.CarryOver();
	}

	// Coloca la nave en una posición y orientación (yaw en radianes), parada o avanzando ya a initialSpeed m/s.
	// Queda en el suelo, alineada con la superficie.
	public void PlaceAt(Vector3 position, float yaw, float initialSpeed = 0f)
	{
		GlobalPosition = position;
		_physics.Place(ToNumerics(GlobalPosition), yaw, initialSpeed, BuildOwnBoostTuning());
		Slipstream.Reset();
		PreviousPosition = ToNumerics(GlobalPosition);
		_bank.Reset();
		_ship.ResetThrusters();
		_ship.ResetTrails();
		_engineSound?.ResetDrive();
		_gasBrake.Reset();
		_gasKick.Reset();
		_afterfire.Reset();
		ResetCameraEffects();
		SettleOnSurface();
		_chaseCam.Snap(GlobalPosition, Dynamics.Yaw, SpeedFactor(), CameraSettings(), SurfaceUp());
	}

	// Las bocas del casco actual, con su propio azar
	private LiftState BuildLift() => new(_ship.LiftMouths, new System.Random(IdleMotion.SeedFor(Id, 1)));

	// Con la nave ya en el suelo (ShipPhysics): sin compresión y con la orientación de la superficie al momento
	private void SettleOnSurface()
	{
		_compression.Reset();
		_idle.Reset();
		_lift.Reset();
		_ride.Reset();
		if (_physics.HasSurface)
		{
			ShipAttitude.SurfaceAngles(_physics.Surface.Frame.Normal, Dynamics.Yaw, out float pitch, out float roll);
			_attitude.Reset(pitch, roll);
		}
		else
		{
			_attitude.Reset();
		}
		ApplyBodyRotation();
		ApplyShipVisual(_bank.Angle);
	}

	// Sacude la cámara por un impacto (el roce no sacude; uno más débil que el que esté en curso se ignora)
	public void ShakeCamera(ImpactLevel level)
	{
		_shake.Settings = BuildShakeSettings();
		_shake.Trigger(level);
	}

	// Un golpe de los tuyos. Con el giro de los golpes, la cámara ya recibe el suyo (UpdateCameraEffects). onHull: se sabe en qué
	// punto del casco ha sido; sin él, o con CRASH de F9 apagado, la sacudida de siempre
	public void ShakeFromHit(ImpactLevel level, bool onHull)
	{
		if (!_physics.UseCrash || !onHull)
			ShakeCamera(level);
	}

	// Nivel de daño visible (0–3): algunas aristas de la nave y de la cabina parpadean. Solo sube.
	public void SetFlickerLevel(int level)
	{
		_damageLevel = level;
		_ship.SetHullDamage(level, !CockpitDamageEnabled);
		_cockpit.SetGlassDamage(CockpitDamageEnabled ? level : 0, _glassSeed);
		if (level <= 0 && _shipFlicker == null)
			return;

		if (_shipFlicker == null)
		{
			_shipFlicker = new EdgeFlicker(_ship.EdgeCount, BuildFlickerSettings(), _flickerRandom);
			_cockpitFlicker = new EdgeFlicker(_cockpit.EdgeCount, BuildFlickerSettings(), _flickerRandom);
		}
		_shipFlicker.SetLevel(level);
		_cockpitFlicker.SetLevel(level);
		_ship.ShowEdgeFlicker(_shipFlicker, FlickerOpacity);
		_cockpit.ShowEdgeFlicker(_cockpitFlicker);
	}

	// Ignora el input de conducción (y el boost) hasta que se suelten todas sus teclas.
	// Se usa al salir de la pausa: las teclas pulsadas en ella no deben llegar a la nave.
	public void BlockInputUntilReleased()
	{
		_inputBlocked = true;
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (Destroyed)
			return;
		if (@event.IsActionPressed(SnCamera))
		{
			_chaseView = !_chaseView;
			ApplyView();
			ViewChanged?.Invoke(View);
		}
		else if (@event.IsActionPressed(SnLights))
		{
			Headlights.Next();
		}
	}

	// takeCamera: con false, la cámara activa no se toca
	private void ApplyView(bool takeCamera = true)
	{
		bool chase = View == CameraView.Chase;
		_ship.SetExteriorVisible(chase);
		if (chase)
			_ship.SetThrusterOffset(Transform3D.Identity);   // sin esperar al paso de física: las llamas saldrían sueltas
		_cockpit.ApplyRules(ViewRules);
		if (takeCamera)
			MakeViewCurrent();
		PushTunnel();   // el factor de cámara cambia al momento
	}

	// La cámara de la vista de ahora (también al quitar la orbital de depuración)
	public void MakeViewCurrent()
	{
		if (View == CameraView.Chase)
			_chaseCam.MakeCurrent();
		else
			_cockpit.Camera.MakeCurrent();
	}

	// Siniestro, o trompo con CockpitSpinOutside, visto desde fuera: no cambia la vista elegida ni le quita la cámara a la orbital
	private void UpdateForcedOutside()
	{
		if (_forcedOutside == _crashCamera.Outside)
			return;
		_forcedOutside = _crashCamera.Outside;
		if (_chaseView)
			return;
		ApplyView(_chaseCam.Current || _cockpit.Camera.Current);
		ViewChanged?.Invoke(View);
	}

	// Depuración (F3; con Mayúsculas, un siniestro): un trompo hacia side (+1 izquierda, −1 derecha), por el camino de un golpe de verdad
	public bool ForceSpin(float side, bool wreck)
	{
		if (!_physics.UseCrash || (_race != null && !_race.CanDrive))
			return false;
		_physics.Hit(wreck ? CrashSpin.ForcedWreck(side, _physics.Crash) : CrashSpin.Forced(side));
		return true;
	}

	// ---------------------------------------------------------------
	// Destruida (spec docs/naves-13-destruccion.md, 5, 6 y 8)
	// ---------------------------------------------------------------

	private DestroyedTrack _destroyedTrack;

	public bool Destroyed => _destroyedBody?.Active ?? false;

	// La caída y los focos del fuego de la chatarra, para sus efectos
	public DestroyedBody Wreckage => _destroyedBody;
	public System.Numerics.Vector3[] DestroyedFire { get; private set; }

	// s que lleva parada la chatarra; 0 si se mueve o si la nave está entera
	public float DestroyedStoppedTime => _destroyedBody?.StoppedTime ?? 0f;

	// Al montar la carrera (solo RACE), con el casco roto ya cargado: en el golpe no se crea nada
	public void PrepareDestruction(Track track)
	{
		_ship.EnableDestroyedHull();
		_destroyedTrack = new DestroyedTrack(track.Frame, track.BarrierOffset, track.VisualSurface);
		_destroyedBarrier = track.BarrierOffset;
		RebuildDestroyedBody();
		_engineSound?.PrepareDestroyed();
		// Lo que se llama por primera vez en el golpe, ya compilado
		foreach (System.Type type in new[] { typeof(DestroyedBody), typeof(DestroyedTrack), typeof(DestroyedCamera), typeof(CrashSpin),
			typeof(CameraKick), typeof(DestroyedHull), typeof(DestroyedLaunch) })
			JitWarmup.Prepare(type);
		JitWarmup.Prepare(typeof(Player), nameof(Destroy), nameof(StepDestroyed), nameof(PoseDestroyed),
			nameof(DestroyedCameraView));
		JitWarmup.Prepare(typeof(ChaseCamera), nameof(ChaseCamera.StartDestroyed), nameof(ChaseCamera.UpdateDestroyed));
		JitWarmup.Prepare(typeof(Spaceship), nameof(Spaceship.SetDestroyed));
		JitWarmup.Prepare(typeof(ShipPhysics), nameof(ShipPhysics.Destroy), nameof(ShipPhysics.FollowDestroyed));
	}

	private void RebuildDestroyedBody()
	{
		if (_destroyedTrack == null)
			return;
		_destroyedBody = new DestroyedBody(_destroyedTrack, _ship.DestroyedExtremes);
		DestroyedFire = _ship.DestroyedFire();
	}

	// La nave queda destruida por el golpe fuerte de este paso, desde donde está dibujada y con la velocidad que le ha dejado.
	// simulated (depuración): por uno contra el muro más cercano, según su velocidad. Una sola vez
	public void Destroy(bool simulated)
	{
		if (_destroyedBody == null || Destroyed)
			return;
		Transform3D drawn = _ship.DrawnTransform.Orthonormalized();
		bool cockpit = View == CameraView.Cockpit;
		CrashSettings crash = _physics.Crash;
		// Con CRASH o HULL apagados (F9) el golpe no dice dónde ha sido: el mismo simulado, sin tocar la velocidad
		CrashImpulse hit = !simulated && _physics.LastStrongHit is CrashImpulse real ? real
			: DestroyedLaunch.Simulated(_physics, CollisionHalfWidth, ExteriorVisual.CollisionFront, simulated);
		bool wreck = CrashSpin.IsWreck(hit, crash);
		_destroyedKick = _physics.TakeCameraKick();
		if (simulated)
			_destroyedKick = _destroyedKick.With(CameraKick.From(hit, Dynamics.Right, Dynamics.Forward, wreck));

		Quaternion q = drawn.Basis.GetRotationQuaternion();
		DestructionSettings settings = DestructionSettings.Default;
		settings.Tumble = DestructionTumble;
		var pose = new DrawnPose(ToNumerics(drawn.Origin), new System.Numerics.Quaternion(q.X, q.Y, q.Z, q.W));
		_destroyedBody.Start(DestroyedLaunch.From(_physics, pose, hit, wreck), settings);

		// Todo lo que hacía la nave se apaga; al motor lo sustituye el que se muere
		_physics.Destroy();
		_shownIdle = default;
		_ship.SetIdle(_shownIdle);
		_ship.SetDestroyed(true);
		_gasBrake.Reset();
		_gasKick.Reset();
		_afterfire.Reset();
		_afterfireView?.Show(_afterfire, false, AfterfireFloor(), _ship.IdleTransform);
		_engineSound?.SetSource(0f, MaxSpeed * KmhPerMs, false, false, false, false);
		_engineSound?.SetIdle(default);
		_engineSound?.StopEngine();
		_engineSound?.TriggerBreak();
		PoseDestroyed();

		// La cámara: fuera ya, desde donde estaba la de persecución
		_forcedOutside = true;
		_chaseCam.StartDestroyed(DestroyedCameraView(), new Vector3(Dynamics.Forward.X, 0f, Dynamics.Forward.Y), cockpit);
		_chaseCam.SetEffects(Vector2.Zero, 0f, 0f);   // sin la vibración ni el empuje del boost, que se quedarían fijos
		if (!cockpit)
			return;
		_chaseCam.UpdateDestroyed(DestroyedCameraView(), 0f);
		ApplyView(_chaseCam.Current || _cockpit.Camera.Current);
		ViewChanged?.Invoke(View);
	}

	// La chatarra donde está dibujada. Este nodo va con ella pero no da vueltas: de él cuelgan las luces de los cascos rivales
	private void PoseDestroyed()
	{
		System.Numerics.Vector3 p = _destroyedBody.Position;
		System.Numerics.Quaternion q = _destroyedBody.Rotation;
		var position = new Vector3(p.X, p.Y, p.Z);
		GlobalPosition = position;
		_ship.GlobalTransform = new Transform3D(new Basis(new Quaternion(q.X, q.Y, q.Z, q.W)), position);
	}

	private DestroyedCameraInput DestroyedCameraView()
	{
		ChaseCameraSettings camera = CameraSettings();
		return new DestroyedCameraInput
		{
			Target = _destroyedBody.Position,
			Velocity = _destroyedBody.Velocity,
			Track = _physics.Surface.Frame,
			Lateral = _destroyedBody.Ground.Lateral,
			BarrierOffset = _destroyedBarrier,
			Stopped = _destroyedBody.Stopped,
			Notice = DestroyedNoticeShown,
			Distance = ChaseCamera.FullDistance(camera),
			BaseFov = camera.BaseFov
		};
	}

	// El aviso está puesto: la cámara baja la vista (lo pone Main)
	public bool DestroyedNoticeShown { get; set; }

	// Un paso de la nave destruida: ni teclas, ni motor, ni barreras; la caída, la cámara y la visión túnel, que se va
	private void StepDestroyed(float dt)
	{
		_destroyedBody.Step(dt);
		_physics.FollowDestroyed(_destroyedBody.Position, _destroyedBody.Velocity);
		UpdateAttitude(dt);
		PoseDestroyed();
		for (int i = 0; i < _destroyedBody.HitCount; i++)
			_engineSound?.TriggerFall(_destroyedBody.Hit(i).Wall, _destroyedBody.Hit(i).Strength);
		_engineSound?.SetDestroyed(_destroyedBody.DragSpeed, _destroyedBody.StoppedTime, _chaseCam.GlobalPosition.DistanceTo(GlobalPosition));

		_boostCamera.Update(false, BuildCameraEffects(), dt);
		TunnelVisionSettings tunnel = BuildTunnelSettings();
		_tunnel.Update(0f, MaxSpeed, _boostCamera.Amount, tunnel, dt);
		_tunnelView.SetSettings(tunnel);
		PushTunnel();

		CameraKick hit = _destroyedKick, fall = _destroyedBody.TakeKick();
		_destroyedKick = default;
		_crashCamera.Update(new CrashCameraInput
		{
			Kick = new CameraKick(hit.Velocity * CrashCameraKick + fall.Velocity * DestructionCameraKick,
				hit.Roll * CrashCameraKick + fall.Roll * DestructionCameraKick),
			Velocity = Dynamics.Velocity,
			CockpitShake = ActiveSettings.CockpitShake
		}, dt);
		UpdateShake(dt);
		_chaseCam.UpdateDestroyed(DestroyedCameraView(), dt);
		_race?.Update(GlobalPosition, dt);
	}

	// HUD de cabina y parpadeo de las aristas dañadas (con la pausa no avanzan: quedan congelados)
	public override void _Process(double delta)
	{
		if (Destroyed)
			return;
		float dt = (float)delta;
		UpdateIdle(dt);
		_cockpit.UpdateHud(BuildCockpitHudInput(), new CockpitLightSettings
		{
			BoostTint = CockpitBoostTintIntensity,
			DamageTint = CockpitDamageTintIntensity,
			ScreenGlow = CockpitScreenGlowIntensity
		}, dt);
		UpdateHullEffects(dt);
		UpdateGasBrake(dt);

		if (_shipFlicker == null)
			return;

		EdgeFlickerSettings settings = BuildFlickerSettings();
		_shipFlicker.Settings = settings;
		_cockpitFlicker.Settings = settings;
		if (_shipFlicker.Update(dt))
			_ship.ShowEdgeFlicker(_shipFlicker, FlickerOpacity);
		if (_cockpitFlicker.Update(dt))
			_cockpit.ShowEdgeFlicker(_cockpitFlicker);
	}

	public AirLineSettings BuildAirLineSettings()
	{
		AirLineSettings settings = AirLineSettings.Default;
		settings.Count = ActiveSettings.SpeedLines ? AirLineCount : 0;   // SPEED LINES de SETTINGS
		settings.Intensity = AirLineIntensity;
		return settings;
	}

	public SlipstreamSettings BuildSlipstreamSettings() => new()
	{
		MaxDistance = SlipstreamMaxDistance,
		FullDistance = SlipstreamFullDistance,
		MinSpeed = SlipstreamMinSpeed / KmhPerMs,
		TopGain = SlipstreamTopGain,
		DragCut = SlipstreamDragCut,
		RiseTime = SlipstreamRiseTime,
		FallTime = SlipstreamFallTime
	};

	public override void _PhysicsProcess(double delta)
	{
		float dt = (float)delta;
		PreviousPosition = ToNumerics(GlobalPosition);
		if (Destroyed)
		{
			StepDestroyed(dt);
			return;
		}

		// Con los golpes del paso anterior ya aplicados se sabe si está en trompo: lo miran el piloto y, sin gas, las toberas,
		// el sonido y el casco
		_physics.TakeHits();

		// 1. Boost por cargas y reglas de conducción (lógica pura).
		// Sin carrera en marcha no hay input ni boost (ni recarga): en la previa la nave está
		// quieta y, al terminar, se cancela el impulso y se para sola con el Drag.
		bool canDrive = _race == null || _race.CanDrive;
		ShipInput input = !canDrive ? default : AutopilotActive ? AutopilotInput() : ReadInput();

		// Tras la pausa, nada cuenta hasta que se suelten las teclas que siguieran pulsadas
		if (AutopilotActive)
		{
			_inputBlocked = false;
		}
		else if (_inputBlocked)
		{
			if (input.Accelerate || input.Brake || input.SteerLeft || input.SteerRight || input.Drift || Input.IsActionPressed(SnBoost))
				input = default;
			else
				_inputBlocked = false;
		}

		input = _physics.Spin.Filter(input);   // en trompo, solo A y D

		ShipTuning baseTuning = BuildTuning();
		ShipPhysicsSettings physics = BuildPhysicsSettings();
		physics.Boost = BuildOwnBoostTuning();
		bool boostPressed = !AutopilotActive && !_inputBlocked && Input.IsActionJustPressed(SnBoost);
		_physics.BeginStep(input, boostPressed, canDrive, baseTuning, physics, dt);
		ApplyBodyRotation();
		FeedThrusters(input, canDrive);
		_ship.FeedTrails(dt, new WingTrailMotion
		{
			Velocity = Dynamics.Velocity,
			Drifting = Dynamics.Drifting,
			SlipAngle = Dynamics.SlipAngle
		});

		// 2. Mover el cuerpo en Godot con la velocidad real (en planta; la altura la pone la capa vertical)
		Velocity = new Vector3(Dynamics.Velocity.X, 0f, Dynamics.Velocity.Y);
		MoveAndSlide();

		// 3. Barreras (contacto, roce o rebote) y capa vertical (pegada a la superficie, despegue en crestas,
		// vuelo y aterrizaje), con la nave ya movida
		System.Numerics.Vector3 position = ToNumerics(GlobalPosition);
		_physics.AfterMove(ref position, new NVec2(Velocity.X, Velocity.Z), GetSlideCollisionCount() > 0,
			ExteriorVisual.CollisionHalfWidth, physics, dt, ExteriorVisual.CollisionShape);
		GlobalPosition = new Vector3(position.X, position.Y, position.Z);
		ApplyBodyRotation();

		// 4. Al aterrizar: sacudida y compresión según la velocidad de caída
		if (Vertical.Landed)
		{
			LandingSettings landing = BuildLandingSettings();
			LandingLevel level = LandingImpact.Level(Vertical.LandingSpeed, landing);
			if (level != LandingLevel.None)
				ShakeCamera(level == LandingLevel.Strong ? ImpactLevel.Strong : ImpactLevel.Medium);
			_compression.Trigger(LandingImpact.Intensity(Vertical.LandingSpeed, landing));
			// …y su sonido (spec docs/sonido-7-aterrizaje.md, 4), con los mismos umbrales y el mínimo de su subgrupo
			_engineSound?.TriggerLanding(LandingSound.Level(Vertical.LandingSpeed, SynthLandingMinSpeed, landing));
		}
		// La caída de un siniestro solo suena: su golpe en la cámara lo da ShipPhysics
		if (Vertical.Crashed)
			_engineSound?.TriggerWreckLanding();

		// 5. Orientación con la pista e inclinación visual de la nave al girar (solo la geometría exterior)
		float speedRatio = baseTuning.MaxSpeed > 0f ? Dynamics.RealSpeed / baseTuning.MaxSpeed : 0f;
		BankSettings bankSettings = BuildBankSettings();
		_bank.Update(Dynamics.Steer, speedRatio, Dynamics.Drifting, bankSettings, dt);
		UpdateAttitude(dt);
		_compression.Update(dt);
		UpdateRide(input, baseTuning.MaxSpeed, dt);
		ApplyShipVisual(_bank.Angle);

		// 6. Efectos de cámara, sacudida (más suave en cabina) y cámara de tercera persona
		float shipBankTarget = ShipBank.Target(Dynamics.Steer, speedRatio, Dynamics.Drifting, bankSettings);
		UpdateCameraEffects(shipBankTarget, baseTuning.MaxSpeed, dt);
		_airLineTime += dt;
		_cockpit.UpdateAirLines(Slipstream.Strength, Dynamics.RealSpeed, _airLineTime, BuildAirLineSettings());
		UpdateShake(dt);
		_chaseCam.UpdateFollow(dt, GlobalPosition, Dynamics.Yaw, SpeedFactor(), CameraSettings(), SurfaceUp());

		// 7. Carrera: cronómetro, checkpoints, meta y vueltas
		_race?.Update(GlobalPosition, dt);
	}

	// ---------------------------------------------------------------
	// Pista 3D
	// ---------------------------------------------------------------

	// Cabeceo y ladeo con la superficie (en el suelo) o hacia el movimiento (en el aire), suavizados
	private void UpdateAttitude(float dt)
	{
		if (!_physics.HasSurface)
			return;

		// En un siniestro sigue la pista también en el aire: el casco gira respecto a ella
		_attitude.Update(Vertical.Grounded || _physics.Spin.Wreck.Active, Vertical.Landed, _physics.Surface.Frame.Normal, Dynamics.Yaw,
			Vertical.VerticalSpeed, Dynamics.RealSpeed, BuildAttitudeSettings(), dt);
		ApplyBodyRotation();
	}

	// Orientación con la pista y en el aire (grupos Vuelo y Pendiente y peralte): también la de los rivales
	public AttitudeSettings BuildAttitudeSettings()
	{
		return new AttitudeSettings
		{
			GroundSmoothTime = GroundAttitudeSmoothing,
			AirSmoothTime = AirAttitudeSmoothing,
			LandingSmoothTime = LandingAlignTime,
			AirMaxPitch = Mathf.DegToRad(AirMaxPitch)
		};
	}

	// Rumbo, cabeceo y ladeo del cuerpo (orden YXZ de Godot): la nave visible y la cabina van con él
	private void ApplyBodyRotation()
	{
		Rotation = new Vector3(_attitude.Pitch, Dynamics.Yaw, _attitude.Roll);
	}

	// Movimiento del casco en marcha, con lo que ha hecho la nave en este paso
	private void UpdateRide(in ShipInput input, float topSpeed, float dt)
	{
		RideSettings settings = BuildRideSettings();
		_ride.TakeCrash(_physics, settings.CrashWeight);
		_ride.Update(RideInput.From(_physics, RideInput.OrderOf(input), topSpeed, GlobalPosition.Y, ExteriorVisual.CollisionHalfWidth,
			Track.ShipHover, Gravity), settings, dt);
	}

	private float SurfaceHeight() => RideInput.HeightOver(_physics, GlobalPosition.Y);

	// Movimiento en marcha (solo visual). bank: la inclinación de antes, que con la compresión del aterrizaje es lo que se ve
	// con RideAmount a 0. La cabina lleva una parte de la altura y el lateral del casco (CockpitRide), con COCKPIT SHAKE. Al pisar el piano, el casco vibra arriba y abajo (la
	// cabina no: en ella vibra la cámara)
	private void ApplyShipVisual(float bank)
	{
		float drop = _compression.Offset(BuildLandingSettings());
		float kerb = KerbShake.Hull(_kerbHit, _kerbTime, _kerbAmplitude);
		RidePose pose = _ride.Blend(new RidePose(0f, -drop, 0f, bank, 0f, 0f), RideAmount);
		_steadyRotation = new Vector3(pose.Pitch, pose.Yaw, _ride.BlendSteadyRoll(bank, RideAmount));
		// De una vez: mover el casco cuesta
		_ship.Transform = new Transform3D(Basis.FromEuler(new Vector3(pose.Pitch, pose.Yaw, pose.Roll)),
			new Vector3(pose.Lateral, kerb + pose.Rise, pose.Back));
		Vector3 cockpit = new Vector3(_ride.CabinPose.Lateral, _ride.CabinPose.Rise, 0f) * (CockpitRide.BodyShare * ActiveSettings.CockpitShake);
		_cockpit.Position = new Vector3(0f, -drop, 0f).Lerp(cockpit, RideAmount);
		// En cabina, los chorros del retro van con ella y no con el casco
		_ship.SetThrusterOffset(View == CameraView.Chase ? Transform3D.Identity
			: _ship.Transform.AffineInverse() * new Transform3D(Basis.FromEuler(new Vector3(0f, 0f, bank)), _cockpit.Position + new Vector3(0f, kerb, 0f)));
	}

	// Idle en cada frame, para que se vea suave a más de 60 Hz. Con la pausa no avanza. En marcha, a 0, no escribe nada.
	private void UpdateIdle(float dt)
	{
		IdleSettings settings = BuildIdleSettings();
		float kmh = Dynamics.RealSpeed * KmhPerMs;
		int damage = CockpitDamageEnabled ? _damageLevel : 0;
		_idle.Update(kmh, damage, settings, dt);
		_lift.Update(_idle, kmh, damage, settings, dt, _physics.HasSurface && Vertical.Airborne);
		_engineSound?.SetIdle(IdleSoundFrame.From(_idle, _lift));
		Camera3D camera = GetViewport().GetCamera3D();
		float distance = camera != null ? camera.GlobalPosition.DistanceTo(GlobalPosition) : 0f;
		_ship.ShowLift(_lift, new LiftView(settings, distance, true, Headlights.Night), dt);
		if (_idle.Pose == _shownIdle)
			return;
		_shownIdle = _idle.Pose;
		_ship.SetIdle(_shownIdle);
		IdlePose cockpit = _shownIdle * (IdleCockpitShare * ActiveSettings.CockpitShake);
		_cockpit.SetIdle(new Vector3(cockpit.Lateral, cockpit.Rise, 0f), new Vector3(cockpit.Pitch, cockpit.Yaw, cockpit.Roll));
	}

	// Contacto con el piano de este paso (0–1) y la amplitud de su vibración en m (Track.KerbShakeAmplitude)
	// side: el del último piano pisado (±1), para el lado del sonido (15.2.3)
	public void SetKerbHit(float hit, float amplitude, int side)
	{
		_kerbHit = hit;
		_kerbAmplitude = amplitude;
		_engineSound?.SetKerb(hit, side);
	}

	// Sonidos de la meta, el semáforo, la parrilla y los checkpoints (spec circuito-meta-salida, 2.4): con los de fuera
	public void SetTrackSfx(TrackSfxPlayer player)
	{
		_trackSfx = player;
		_engineSound?.SetTrackSfx(player);
	}

	private TrackSfxPlayer _trackSfx;

	// Pintura del casco 3D de un estilo: la guardada al montar la carrera y, en depuración, F5 del panel de ajuste
	public void SetHullPaint(HullStyle style, int combination)
	{
		_ship.SetHullPaint(style, combination);
		if (_ship.Visual.Hull3D?.Style == style)
			RefreshTrailColors();
	}

	// La estela, del color de la pintura que lleva la nave que se ve (spec docs/naves-11-estela-color.md, 4.3)
	private void RefreshTrailColors()
	{
		if (_ship.Visual.Hull3D?.Style is HullStyle style)
			_ship.SetTrailColors(WingTrailPalette.For(style, _ship.HullPaint(style), _trailSettings));
	}

	// Combinación de pintura que lleva el casco 3D de un estilo
	public int HullPaint(HullStyle style) => _ship.HullPaint(style);

	// El tiempo de la nave para la anticolisión. Con la pausa no avanza: queda congelado.
	private void UpdateHullEffects(float dt)
	{
		if (!_ship.HasHull3D || !_physics.HasSurface)
			return;
		_hoverTime += dt;
		_ship.UpdateHullEffects(_hoverTime);
		// Balizas del techo (HAMMER): las mismas reglas y ajustes que las de su cabina 3D
		(float boostBeacon, float damageBeacon) = IndustrialHullBeacons.Intensities(Boost.IsImpulseActive, _damageLevel,
			CockpitDamageEnabled, _hoverTime, BuildIndustrialLampSettings());
		_ship.SetHullBeacons(boostBeacon, damageBeacon);
	}

	private float _hoverTime;

	// "Arriba" para la cámara exterior: el de la superficie en el suelo, el del mundo en el aire
	private Vector3 SurfaceUp()
	{
		if (!_physics.HasSurface || !Vertical.Grounded)
			return Vector3.Up;
		System.Numerics.Vector3 n = _physics.Surface.Frame.Normal;
		return new Vector3(n.X, n.Y, n.Z);
	}

	private LandingSettings BuildLandingSettings()
	{
		return new LandingSettings
		{
			MediumSpeed = LandingMediumSpeed,
			StrongSpeed = LandingStrongSpeed,
			CompressionDepth = LandingCompression,
			CompressionTime = LandingCompressionTime
		};
	}

	private static System.Numerics.Vector3 ToNumerics(Vector3 v) => new(v.X, v.Y, v.Z);

	// Lo que hace la nave, para la llama de sus toberas (spec docs/efectos-6-toberas.md, 3 y 8). En la cuenta atrás la
	// nave no recibe input, pero la llama sí ruge con W (solo visual); terminada, sin gas.
	private void FeedThrusters(in ShipInput input, bool canDrive)
	{
		ShipInput shown = input;
		if (!canDrive && _race != null && _race.State == RaceState.PreStart && !AutopilotActive)
			shown = ReadInput();
		_ship.FeedThrusters(new ThrusterInput
		{
			Accelerate = shown.Accelerate,
			Brake = shown.Brake,
			Steer = ThrusterInput.SteerOf(shown),
			Drifting = Dynamics.Drifting,
			SlipAngle = Dynamics.SlipAngle,
			Boosting = Boost.IsImpulseActive,
			Speed = Dynamics.RealSpeed,
			TopSpeed = MaxSpeed,
			DamageLevel = CockpitDamageEnabled ? _damageLevel : 0
		});
		// Sonido del motor: el mismo gas que los propulsores (en la cuenta atrás, la tecla aunque la nave no se mueva)
		BuildSynthMix();
		float speedRatio = MaxSpeed > 0f ? Dynamics.RealSpeed / MaxSpeed : 0f;
		_engineSound?.SetSource(speedRatio, MaxSpeed * KmhPerMs, shown.Accelerate, Boost.IsImpulseActive, View == CameraView.Cockpit,
			shown.Brake);
		// Cola del boost (spec docs/sonido-6-cola-boost.md, 4): al acabar el impulso; corta si se canceló frenando, entera si
		// acabó solo o lo cortó la meta
		if (Boost.ImpulseEnds != _boostEndsHeard)
		{
			_boostEndsHeard = Boost.ImpulseEnds;
			_engineSound?.TriggerBoostTail(Boost.LastImpulseEnd != BoostEnd.Braked);
		}
		// …y las mismas entradas para soltar gas y frenar (sonido-2, 3.1), que avanzan en _Process
		_gasBrakeInput = new GasBrakeInput
		{
			Gas = shown.Accelerate || Boost.IsImpulseActive,
			Brake = shown.Brake,
			SpeedRatio = speedRatio,
			Nozzles = HullPieces.Exhausts.Length,
			Boost = Boost.IsImpulseActive,
			SpeedKmh = Dynamics.RealSpeed * KmhPerMs
		};
		Headlights.Update((float)GetPhysicsProcessDeltaTime());
		_ship.FeedLightContext(new ShipLightContext
		{
			Altitude = Physics.HasSurface ? Physics.Surface.Height - Circuit.Track.ShipHover : 0f,
			OnGrid = _race != null && _race.State == RaceState.PreStart,
			TimeTrial = _race != null && _race.IsFlyingStart,
			HeadlightsOut = 1f - Headlights.On,
			HighBeam = Headlights.High,
			Day = !Headlights.Night
		});
	}

	// Traduce el teclado a intenciones de conducción (acciones del mapa de entrada; SETTINGS cambia sus teclas)
	private static ShipInput ReadInput()
	{
		return new ShipInput
		{
			Accelerate = Input.IsActionPressed(SnAccelerate),
			Brake = Input.IsActionPressed(SnBrake),
			SteerLeft = Input.IsActionPressed(SnSteerLeft),
			SteerRight = Input.IsActionPressed(SnSteerRight),
			Drift = Input.IsActionPressed(SnDrift)
		};
	}

	private CockpitHudInput BuildCockpitHudInput()
	{
		return new CockpitHudInput
		{
			SpeedKmh = Speed * KmhPerMs,
			TopKmh = MaxSpeed * KmhPerMs,
			MaxKmh = BoostedTopSpeed * KmhPerMs,
			BoostActive = Boost.IsImpulseActive,
			Charges = BoostCharges,
			Cooldown = BoostCooldownActive,
			DamageLevel = _damageLevel,
			DamageEnabled = CockpitDamageEnabled,
			HeadingDegrees = CockpitInstruments.HeadingDegrees(PlanForward),
			Turn = -Dynamics.Steer,   // la dinámica gira positivo a la izquierda; la pantalla, a la derecha
			LapText = _cockpitLapText,
			LapFraction = _cockpitLapFraction
		};
	}

	// El perfil técnico de la nave con los factores de los daños y del rebufo (la punta del rebufo sale de la ya reducida)
	private ShipTuning BuildTuning()
	{
		ShipTuning tuning = Technical;
		tuning.MaxSpeed *= TopSpeedFactor * Slipstream.TopFactor;
		tuning.Drag *= Slipstream.DragFactor;
		tuning.TurnRate *= TurnRateFactor;
		return tuning;
	}

	// Parámetros del derrape del Inspector, con las velocidades en m/s y los ángulos en radianes
	private DriftTuning BuildDriftTuning()
	{
		return new DriftTuning
		{
			Enabled = true,
			EnterSpeed = DriftEnterSpeed / KmhPerMs,
			ExitSpeed = DriftExitSpeed / KmhPerMs,
			Grip = DriftGrip,
			CountersteerGrip = DriftCountersteerGrip,
			TurnMultiplier = DriftTurnMultiplier,
			FixedLoss = DriftFixedLoss / KmhPerMs,
			SlipLoss = DriftSlipLoss / KmhPerMs,
			AccelerationFactor = DriftAcceleration,
			MaxSlipAngle = Mathf.DegToRad(DriftMaxSlipAngle),
			GripRecoveryTime = DriftGripRecoveryTime
		};
	}

	public BankSettings BuildBankSettings()
	{
		return new BankSettings
		{
			MaxNormal = Mathf.DegToRad(BankMaxNormal),
			MaxDrift = Mathf.DegToRad(BankMaxDrift),
			SmoothTime = BankSmoothing
		};
	}

	// Parámetros de la física de un paso, con los valores del Inspector (m/s y radianes): también los de los rivales
	public ShipPhysicsSettings BuildPhysicsSettings()
	{
		return new ShipPhysicsSettings
		{
			Boost = BuildBoostTuning(),
			Drift = BuildDriftTuning(),
			Slope = new SlopeSettings
			{
				ReferenceAngle = Mathf.DegToRad(SlopeReference),
				Effect = SlopeEffectAmount
			},
			BankGrip = new BankGripSettings
			{
				GripBonus = BankGripBonus,
				TurnBonus = BankTurnBonus,
				ReferenceBank = Mathf.DegToRad(ShipPhysicsDefaults.BankReference),
				MaxBank = Mathf.DegToRad(ShipPhysicsDefaults.BankMax)
			},
			Collision = BuildCollisionSettings(),
			WallExit = BuildWallExitSettings(),
			Crash = BuildCrashSettings(),
			Vertical = new VerticalSettings
			{
				Gravity = Gravity,
				Hover = Track.ShipHover
			},
			AirTurn = AirTurn,
			LandingSpeedLoss = LandingSpeedLoss,
			RecoveryDuration = RecoveryDuration,
			RecoveryControl = RecoveryControl
		};
	}

	// Lo que suma cada carga en tu nave, en m/s, con el bloque GLOBAL
	private float OwnBoostGain => Global == null ? BoostSpeedGain / KmhPerMs : Global.ApplyBoost(BoostSpeedGain / KmhPerMs);

	// El boost de tu nave: el de todas, con el bloque GLOBAL
	private BoostTuning BuildOwnBoostTuning()
	{
		BoostTuning tuning = BuildBoostTuning();
		tuning.SpeedGain = OwnBoostGain;
		return tuning;
	}

	// Parámetros del boost del Inspector, con las velocidades pasadas de km/h a m/s
	private BoostTuning BuildBoostTuning()
	{
		return new BoostTuning
		{
			MaxCharges = BoostMaxCharges,
			InitialCharges = BoostInitialCharges,
			RechargeTime = BoostRechargeTime,
			SpeedGain = BoostSpeedGain / KmhPerMs,
			RampDuration = BoostRampTime,
			HoldDuration = BoostHoldTime,
			Cooldown = BoostCooldown
		};
	}

	public EdgeFlickerSettings BuildFlickerSettings()
	{
		return new EdgeFlickerSettings
		{
			Level1 = new FlickerLevelSettings { Fraction = FlickerFractionLevel1, MinInterval = FlickerMinIntervalLevel1, MaxInterval = FlickerMaxIntervalLevel1 },
			Level2 = new FlickerLevelSettings { Fraction = FlickerFractionLevel2, MinInterval = FlickerMinIntervalLevel2, MaxInterval = FlickerMaxIntervalLevel2 },
			Level3 = new FlickerLevelSettings { Fraction = FlickerFractionLevel3, MinInterval = FlickerMinIntervalLevel3, MaxInterval = FlickerMaxIntervalLevel3 },
			MinDuration = FlickerMinDuration,
			MaxDuration = FlickerMaxDuration
		};
	}

	private ChaseCameraSettings CameraSettings()
	{
		ChaseFraming chase = ExteriorVisual.Chase;
		return new ChaseCameraSettings
		{
			FollowRate = CameraFollow,
			Height = chase.Height,
			Distance = chase.Distance,
			ExtraDistance = chase.ExtraDistance,
			LookTarget = ShipLineMesh.ToGodot(chase.LookTarget),
			BaseFov = BaseFov,
			MaxFov = ActiveSettings.ScaledMaxFov(BaseFov, MaxFov),   // SPEED FOV de SETTINGS
			UpSmoothTime = CameraUpSmoothing
		};
	}

	// 0 parada ... 1 a velocidad máxima con boost (para alejar la cámara y abrir el FOV)
	private float SpeedFactor()
	{
		float speed = Mathf.Lerp(Dynamics.Speed, Dynamics.RealSpeed, _crashCamera.RealSpeedShare);
		return Mathf.Clamp(speed / BoostedTopSpeed, 0f, 1f);
	}

	private BarrierCollisionSettings BuildCollisionSettings()
	{
		return new BarrierCollisionSettings
		{
			MediumSpeed = ImpactMediumSpeed / KmhPerMs,
			StrongSpeed = ImpactStrongSpeed / KmhPerMs,
			GrazeStraighten = GrazeStraighten,
			GrazeEntryLoss = GrazeEntryLoss,
			GrazeFriction = GrazeFriction / KmhPerMs,
			MediumRestitution = MediumRestitution,
			StrongRestitution = StrongRestitution,
			MediumSpeedLoss = MediumSpeedLoss,
			StrongSpeedLoss = StrongSpeedLoss,
			ImpactCooldown = ImpactCooldown,
			TailAngle = Mathf.DegToRad(BarrierTailAngle),
			ContactTolerance = BarrierContactTolerance,
			FrontStart = Mathf.DegToRad(FrontStartAngle),
			FrontFull = Mathf.DegToRad(FrontFullAngle),
			FrontRestitution = FrontRestitution,
			FrontMediumLoss = FrontMediumLoss,
			FrontStrongLoss = FrontStrongLoss
		};
	}

	private CrashSettings BuildCrashSettings()
	{
		CrashSettings settings = CrashSettings.Default;
		settings.SpinAmount = CrashSpinAmount;
		settings.WallBounce = WallBounce;
		settings.WreckSpeed = WreckSpeed / KmhPerMs;
		return settings;
	}

	private WallExitSettings BuildWallExitSettings()
	{
		return new WallExitSettings
		{
			TurnRate = Mathf.DegToRad(WallExitTurn),
			MinAngle = Mathf.DegToRad(WallExitMinAngle),
			EaseAngle = Mathf.DegToRad(WallExitEaseAngle),
			FullSpeed = WallExitFullSpeed / KmhPerMs,
			EndSpeed = WallExitEndSpeed / KmhPerMs,
			SquareAngle = Mathf.DegToRad(WallExitSquareAngle),
			EngineAngle = Mathf.DegToRad(FrontStartAngle),
			EngineMinSpeed = WallExitEngineMin / KmhPerMs
		};
	}

	// Choques entre naves: los umbrales, restituciones, roce, pérdidas y corrección de la barrera, más lo propio
	public ShipContactSettings BuildShipContactSettings()
	{
		return new ShipContactSettings
		{
			MaxHeightDifference = ShipContactMaxHeight,
			CullDistance = ShipContactCullDistance,
			MediumSpeed = ImpactMediumSpeed / KmhPerMs,
			StrongSpeed = ImpactStrongSpeed / KmhPerMs,
			MediumRestitution = MediumRestitution,
			StrongRestitution = StrongRestitution,
			GrazeEntryLoss = GrazeEntryLoss,
			GrazeFriction = GrazeFriction / KmhPerMs,
			MediumSpeedLoss = MediumSpeedLoss,
			StrongSpeedLoss = StrongSpeedLoss,
			MutualMargin = ShipContactMutualMargin,
			SideGrazeAngle = Mathf.DegToRad(ShipContactSideGrazeAngle),
			PairCooldown = ShipContactCooldown,
			RecoveryDuration = RecoveryDuration,
			RecoveryControl = RecoveryControl,
			ContactTolerance = ShipContactTolerance,
			Unhook = new ContactUnhookSettings
			{
				MinAlong = UnhookMinAlong,
				MinOffset = UnhookMinOffset,
				FullOffset = UnhookFullOffset,
				MaxSpeedDifference = UnhookMaxSpeedDifference,
				Delay = UnhookDelay,
				Blend = UnhookBlend,
				Speed = UnhookSpeed
			}
		};
	}

	private CameraShakeSettings BuildShakeSettings()
	{
		return new CameraShakeSettings
		{
			Medium = new ShakeLevelSettings
			{
				Amplitude = MediumShakeAmplitude,
				Roll = Mathf.DegToRad(MediumShakeRoll),
				Duration = MediumShakeDuration
			},
			Strong = new ShakeLevelSettings
			{
				Amplitude = StrongShakeAmplitude,
				Roll = Mathf.DegToRad(StrongShakeRoll),
				Duration = StrongShakeDuration
			},
			Frequency = ShakeFrequency
		};
	}

	// Copia los parámetros del Inspector al objeto de ajustes (ángulos a radianes), con los multiplicadores de SETTINGS:
	// COCKPIT SHAKE en la vibración de las dos cámaras y SPEED FOV en el FOV extra del boost
	private CameraEffectSettings BuildCameraEffects()
	{
		CameraEffectSettings s = _cameraEffects;
		s.CockpitBankFactor = CockpitBankFactor;
		s.CockpitBankMax = Mathf.DegToRad(CockpitBankMax);
		s.CockpitBankSmoothTime = CockpitBankSmoothing;
		s.VibrationThreshold = VibrationThreshold;
		s.VibrationAmplitudeCockpit = VibrationAmplitudeCockpit * ActiveSettings.CockpitShake;
		s.VibrationAmplitudeChase = VibrationAmplitudeChase * ActiveSettings.CockpitShake;
		s.VibrationBoostMultiplier = VibrationBoostMultiplier;
		s.VibrationFrequency = VibrationFrequency;
		s.VibrationSmoothTime = VibrationSmoothing;
		s.BoostFovExtra = BoostFovExtra * ActiveSettings.SpeedFov;
		s.BoostPushCockpit = BoostPushCockpit;
		s.BoostPushChase = BoostPushChase;
		s.BoostEnterTime = BoostEffectEnterTime;
		s.BoostExitTime = BoostEffectExitTime;
		s.CockpitTrackBankFactor = CockpitTrackBankFactor;
		return s;
	}

	// Efectos de cámara (spec docs/camara.md), solo visuales. Se calculan siempre para las dos cámaras,
	// así cambiar de vista con C no da saltos. La vibración usa la punta actual (con daño, reducida).
	private void UpdateCameraEffects(float shipBankTarget, float topSpeed, float dt)
	{
		CameraEffectSettings s = BuildCameraEffects();
		bool boosting = Boost.IsImpulseActive;
		_cockpitBank.Update(shipBankTarget, s, dt);
		_vibration.Update(Dynamics.RealSpeed, topSpeed, boosting, s, dt);
		_boostCamera.Update(boosting, s, dt);
		_chaseLife.Update(new ChaseLifeInput
		{
			Acceleration = _ride.Acceleration,
			Steer = Dynamics.Steer,
			Speed = Dynamics.RealSpeed,
			Drift = _ride.Drift,
			BoostAmount = _boostCamera.Eased,
			FlightHeight = _physics.HasSurface && Vertical.Airborne ? SurfaceHeight() - Track.ShipHover : 0f
		}, BuildChaseLifeSettings(), dt);
		_cockpitRide.Update(_ride.CabinPose, ActiveSettings.CockpitShake * RideAmount, dt);
		CameraKick kick = _physics.TakeCameraKick();
		_crashCamera.Update(new CrashCameraInput
		{
			Kick = new CameraKick(kick.Velocity * CrashCameraKick, kick.Roll * CrashCameraKick),
			Spinning = _physics.Spin.Spinning,
			Hits = _physics.Spin.Hits,
			Rate = _physics.Spin.Rate,
			Velocity = Dynamics.Velocity,
			HullPitch = _ride.CrashPitch,
			HullRoll = _ride.CrashRoll,
			CockpitShake = ActiveSettings.CockpitShake,
			ShowOutside = CockpitSpinOutside,
			Wreck = _physics.Spin.Wreck.Active
		}, dt);
		ApplyCameraEffects(s);
		UpdateForcedOutside();

		// Visión túnel (spec docs/efectos-9-vision-tunel.md): f con la punta base, b el de la cámara (0,25 s / 0,5 s)
		TunnelVisionSettings tunnel = BuildTunnelSettings();
		_tunnel.Update(Speed, MaxSpeed, _boostCamera.Amount, tunnel, dt);
		_tunnelView.SetSettings(tunnel);
		PushTunnel();
	}

	// Visión túnel: lo de este paso y la cámara activa
	private void PushTunnel()
	{
		_tunnelView?.SetSource(_tunnel.Intensity, _boostCamera.Amount, View);
	}

	// Colocación: todos los efectos a su valor base al momento
	private void ResetCameraEffects()
	{
		_cockpitBank.Reset();
		_vibration.Reset();
		_boostCamera.Reset();
		_tunnel.Reset();
		_chaseLife.Reset();
		_cockpitRide.Reset();
		_crashCamera.Reset();
		ApplyCameraEffects(BuildCameraEffects());
		UpdateForcedOutside();
		PushTunnel();
	}

	private void ApplyCameraEffects(CameraEffectSettings s)
	{
		float fovExtra = _boostCamera.FovExtra(s);
		System.Numerics.Vector2 chase = _vibration.Offset(CameraView.Chase, s);
		System.Numerics.Vector2 cockpit = _vibration.Offset(CameraView.Cockpit, s);
		_chaseCam.SetEffects(new Vector2(chase.X, chase.Y), _boostCamera.Push(CameraView.Chase, s), fovExtra);
		// La cabina hereda el ladeo de la pista del cuerpo; con un factor menor que 1 se quita esa parte
		float trackBank = (1f - s.CockpitTrackBankFactor) * _attitude.Roll;
		_cockpit.SetRide(_cockpitRide.Pitch, _cockpitRide.Back);
		System.Numerics.Vector3 world = _crashCamera.CockpitShift;
		Vector3 shift = GlobalBasis.Inverse() * new Vector3(world.X, world.Y, world.Z);
		_cockpit.SetCrash(_crashCamera.HeadPitch, _crashCamera.HeadTurn, _crashCamera.HeadRoll + _crashCamera.CockpitShiftRoll, shift);
		_cockpit.SetEffects(_cockpitBank.Angle - trackBank, new Vector2(cockpit.X, cockpit.Y), _boostCamera.Push(CameraView.Cockpit, s), fovExtra);

		// La cabina 3D se mueve por su cuenta a partir de los mismos datos, sin sus metros
		var input = new CockpitCameraInput(Dynamics.Steer, Mathf.Clamp(Speed / BoostedTopSpeed, 0f, 1f), _cockpitBank.Angle,
			_vibration.Intensity, _boostCamera.Eased, _vibration.Time);
		float shake = ActiveSettings.CockpitShake;
		var settings = new CockpitCameraSettings(Cockpit3DSway, Cockpit3DVibrationPosition * shake, Cockpit3DVibrationRotation * shake,
			Cockpit3DCounterRoll, Cockpit3DBoostPush);
		CockpitCameraPose pose = CockpitCameraMotion.Compute(input, settings);
		// El temblor del roce también mueve la cabina por dentro, a la mitad (el mundo ya se mueve con SetShake)
		System.Numerics.Vector2 rumble = CrashFeel.RumbleOffset(ActiveSettings.CockpitShake * 0.5f);
		pose = _cockpitRide.Apply(pose with { Position = pose.Position + new System.Numerics.Vector3(rumble.X, rumble.Y, 0f) });
		// La cabeza gira también dentro de la cabina, y del golpe llega una parte
		pose = new CockpitCameraPose(pose.Position + ToNumerics(shift) * CrashCamera.CabinShare,
			pose.Rotation + new System.Numerics.Vector3(0f, _crashCamera.HeadTurn, _crashCamera.CockpitShiftRoll * CrashCamera.CabinShare));
		_cockpit.Update3D(pose, BuildCockpit3DSettings());
	}

	private Cockpit3DSettings BuildCockpit3DSettings()
	{
		return new Cockpit3DSettings(Cockpit3DFov, Cockpit3DKeyEnergy, Cockpit3DAmbientEnergy, Cockpit3DLampEnergy,
			Cockpit3DLargeScreenLight, Cockpit3DSmallScreenLight, Cockpit3DGlowIntensity * ActiveSettings.Bloom, Cockpit3DGlowStrength,
			Cockpit3DGlowThreshold, Cockpit3DScreenBrightness, Cockpit3DClearcoat, Cockpit3DGlowWide,
			Cockpit3DReflections, Cockpit3DCarbonSpecular,
			new CockpitLightIntensities(Cockpit3DBoostFrontLight, Cockpit3DBoostRearLight, Cockpit3DDamageLight),
			BuildIndustrialLampSettings());
	}

	// Setas y balizas de HAMMER: las de la cabina 3D y las del techo del casco 3D comparten ajustes
	public IndustrialLampSettings BuildIndustrialLampSettings() =>
		new(HammerSetaFull, HammerSetaCooldown, HammerSetaLocked, HammerSetaEmpty,
			HammerBoostBeaconOn, HammerBoostBeaconPulse, HammerDamageBeaconOn, HammerBeaconOff);

	// La sacudida da los valores de la cámara exterior; en cabina se escalan. Se pasa a las dos
	// cámaras, así cambiar de vista (C) durante la sacudida sigue con la amplitud de la nueva.
	// El temblor del roce solo va en cabina, encima de la sacudida.
	// La vibración del piano va encima, solo en el suelo (con la nave en el aire el contacto es 0): en cabina, al factor
	// de cabina y con COCKPIT SHAKE.
	private void UpdateShake(float dt)
	{
		_shake.Update(dt);
		_kerbTime += dt;
		var offset = new Vector2(_shake.Offset.X, _shake.Offset.Y);
		System.Numerics.Vector2 kerbChase = KerbShake.Camera(_kerbHit, _kerbTime, _kerbAmplitude);
		System.Numerics.Vector2 kerbCockpit = KerbShake.Camera(_kerbHit, _kerbTime, _kerbAmplitude,
			CockpitShakeFactor * ActiveSettings.CockpitShake);
		_chaseCam.SetShake(offset + new Vector2(kerbChase.X, kerbChase.Y), _shake.Roll);
		System.Numerics.Vector2 rumble = CrashFeel.RumbleOffset(ActiveSettings.CockpitShake);
		_cockpit.SetShake(offset * CockpitShakeFactor + new Vector2(rumble.X + kerbCockpit.X, rumble.Y + kerbCockpit.Y),
			_shake.Roll * CockpitShakeFactor);
		_cockpit.SetCrashLight(CrashFeel.Light(BarrierSide.Left), CrashFeel.Light(BarrierSide.Right), CrashLightEnergy, CrashLightTint,
			CrashFeel.Light(CrashLightSide.Front), CrashFeel.Light(CrashLightSide.Rear), CrashEndLightEnergy);
	}

	private CockpitCrashFeel CrashFeel => _crashFeel ??= new CockpitCrashFeel(new CockpitCrashFeelSettings
	{
		RumbleAmplitude = CrashRumbleAmplitude,
		RumbleFrequency = CrashRumbleFrequency,
		RearGrazeRumble = CrashRearGrazeRumble
	}, new System.Random());

	// Luces de la pista copiadas en la cabina 3D (spec docs/circuito-luz-naves.md, 5)
	public void SetCockpitTrackLights(CockpitMirrorLight[] lights) => _cockpit.SetTrackLights(lights);

	// Golpe de choque que suena en tu nave (spec docs/sonido-8-choques.md): lo decide Main con CollisionSoundGate
	public void PlayHitSound(HitSoundKind kind, HitSoundLevel level, bool wreck) => _engineSound?.TriggerHit(kind, level, wreck);

	// Golpe de tu nave sustituido por otro (sonido-8, 5): fundido de 5 ms
	public void CutHitSound(HitSoundKind kind) => _engineSound?.CutHit(kind);

	// Roce continuo de tu nave (sonido-8, 4): lo decide Main con CollisionSoundGate
	public void ScrapeSound(ScrapeAction action, ScrapeSoundKind kind) => _engineSound?.Scraping(action, kind);

	// Túneles (spec docs/sonido-9-tuneles.md): el circuito los tiene, con este medio ancho de pista y el alto de la sección
	// de la pieza del túnel (0 sin pieza); crea el efecto, una vez
	public void SetupTunnelSound(float halfTrackWidth, float apex)
	{
		TunnelBus ??= new TunnelSendBus();
		_engineSound?.SetupTunnels(halfTrackWidth, apex, TunnelBus);
	}

	// Si TrackDistance vale (con suelo debajo; en el aire, no)
	public bool HasTrackDistance => _physics.HasSurface;

	// Lo de este frame de la escucha (TunnelHearing): u de dentro y, al cruzar una boca, su golpe de aire con la velocidad de ahora
	// Soplido de muros (sonido-10, 3): metros hasta la barrera más cercana y su lado, de este paso (lo calcula Main)
	public void WallSound(float gap, int side) => _engineSound?.SetWall(Destroyed ? WallGap.Far : gap, side);   // la chatarra no sopla

	// Aire del trompo de este paso (spec docs/naves-12-choques.md, 10.2)
	public void SpinAirSound() => _engineSound?.SetSpinAir(Dynamics.RealSpeed, NVec2.Dot(Dynamics.Velocity, Dynamics.Right),
		(float)SpinAirVoice.Amount(_physics.Spin.Spinning, _physics.Spin.Grip));

	// Rastro y sus explosiones (spec docs/naves-10-rastro.md, 8): los da WakeView
	public void WakeSound(float intensity, bool water, float wet) => _engineSound?.SetWake(intensity, water, wet);
	public void BurstSound(BurstSoundKind kind, float k) => _engineSound?.TriggerBurst(kind, k);

	// Fuego de tu nave en nivel 3 (spec docs/naves-13-destruccion.md, 9): 1, el de la spec; 0, nada (lo dice Main)
	public void FireSound(float amount)
	{
		if (Destroyed)
			amount *= (float)(DestroyedVoice.FireVolume(_destroyedBody.Time + _destroyedBody.StoppedTime, DestroyedNoticeShown) / FireVoice.SevereVolume
				* DestroyedVoice.DistanceGain(_chaseCam.GlobalPosition.DistanceTo(GlobalPosition))) * SynthScrapFireVolume;
		_engineSound?.SetFire(amount);
	}

	// Desplazamiento lateral respecto al eje (positivo, derecha); 0 sin suelo debajo (HasTrackDistance)
	public float TrackLateral => _physics.HasSurface ? _physics.Surface.Lateral : 0f;

	public void TunnelSound(float inside, TunnelCrossing crossing)
	{
		_engineSound?.SetTunnelInside(inside);
		if (crossing != TunnelCrossing.None && !Destroyed)
			_engineSound?.TriggerMouth(crossing == TunnelCrossing.Entered, Speed);
	}

	// Contactos de este paso para la luz y el temblor de la cabina: los marca Main (barrera y otras naves) y luego
	// llama a StepCrashFeel
	public void FeelBarrier(in BarrierTouch touch)
	{
		if (touch.Contact)
			CrashFeel.Contact(touch.Side, touch.Level, touch.IsNewImpact);
	}

	// Contacto con otra nave en point (planta): el lado sale de dónde queda respecto a tu nave
	// Un roce por detrás solo tiembla, más suave; un golpe por detrás (facing Rear) se enciende delante o detrás según
	// quede el punto, y uno de lado, en ese lado.
	public void FeelShip(System.Numerics.Vector2 point, ImpactLevel level, bool isNewImpact, GrazeKind graze, GrazeKind facing)
	{
		bool impact = isNewImpact && level != ImpactLevel.Graze;
		if (!impact)
		{
			if (graze == GrazeKind.Rear)
				CrashFeel.RearGraze();
			else if (graze == GrazeKind.Side)
				CrashFeel.Contact(SideOf(point), ImpactLevel.Graze, false);
			return;
		}
		if (facing == GrazeKind.Rear)
		{
			var rel = new NVec2(point.X - GlobalPosition.X, point.Y - GlobalPosition.Z);
			CrashLightSide end = NVec2.Dot(rel, Dynamics.Forward) >= 0f ? CrashLightSide.Front : CrashLightSide.Rear;
			CrashFeel.Contact(end, level, true);
			return;
		}
		CrashFeel.Contact(SideOf(point), level, true);
	}

	private BarrierSide SideOf(System.Numerics.Vector2 point)
	{
		NVec2 forward = Dynamics.Forward;
		var right = new NVec2(-forward.Y, forward.X);
		var rel = new NVec2(point.X - GlobalPosition.X, point.Y - GlobalPosition.Z);
		return NVec2.Dot(rel, right) >= 0f ? BarrierSide.Right : BarrierSide.Left;
	}

	public void StepCrashFeel(float dt) => CrashFeel.Step(dt);
}
