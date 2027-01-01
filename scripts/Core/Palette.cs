using Godot;

namespace Vectory.Core;

// Paleta de colores de VECTORY (documento maestro). ÚNICA fuente de colores del proyecto:
// ningún otro script debe escribir un color a mano; se usa siempre Palette.X.
public static class Palette
{
	// --- Colores base del documento maestro ---
	public static readonly Color Cyan = new Color("36E7FF");        // líneas principales de pista, nave del jugador, HUD general
	public static readonly Color Blue = new Color("245BFF");        // profundidad, elementos secundarios
	public static readonly Color Magenta = new Color("FF43D0");     // rivales y competición
	public static readonly Color Orange = new Color("FF9D32");      // impulso, energía, alertas, meta
	public static readonly Color Background = new Color("05070D");  // fondo
	public static readonly Color BlueGray = new Color("A6B8D8");    // información secundaria del HUD

	// --- Ampliación de la paleta del documento maestro, SOLO para el delta de TIME TRIAL (spec docs/time-trial.md)
	// y el indicador de daño (spec docs/danos.md) ---
	public static readonly Color Green = new Color("3DFF8A");       // delta mejor que el récord; nave sin daño
	public static readonly Color Red = new Color("FF4D5E");         // delta peor que el récord; daño grave y boost bloqueado
	public static readonly Color Yellow = new Color("FFE04A");      // SOLO para el indicador de daño: daño leve

	// Blanco: solo para mezclar en los destellos y para la marca de parrilla del jugador (spec docs/elementos-circuito.md)
	public static readonly Color White = new Color(1f, 1f, 1f);

	// --- Derivados (siempre calculados a partir de los de arriba) ---
	public static readonly Color BlueDim = Blue.Darkened(0.4f);     // líneas tenues (rejilla, transversales); por debajo del umbral de glow

	// --- Roles: qué color usa cada elemento. Para cambiar el aspecto de un elemento, se cambia aquí ---
	public static readonly Color TrackEdge = Cyan;                  // bordes de la pista (spec docs/elementos-circuito.md, 2)
	public static readonly Color BoostCharge = Orange;              // esfera de carga de boost disponible
	public static readonly Color BoostChargeGlow = new Color(Orange, 0.25f); // halo de la carga disponible
	public static readonly Color SlipstreamOn = Cyan;                         // chevron del rebufo encendido
	public static readonly Color SlipstreamGlow = new Color(Cyan, 0.25f);     // su halo
	public static readonly Color SlipstreamAirLine = Cyan;                    // líneas de aire del rebufo en la cabina
	public static readonly Color IdleVapor = new Color(0.90f, 0.95f, 1f);        // vapor de las bocas de sustentación: blanco frío, × la luz de la ambientación
	// Bola de fuego del petardeo (spec docs/sonido-2b-petardeo-bola-fuego.md, 4): valores lineales, como en la maqueta
	public static readonly Color AfterfireHot = new Color(1f, 0.92f, 0.75f);        // bola: blanco caliente al reventar
	public static readonly Color AfterfireOrange = new Color(1f, 0.45f, 0.1f);      // …naranja
	public static readonly Color AfterfireRed = new Color(0.55f, 0.08f, 0.02f);     // …y rojo oscuro al deshacerse
	public static readonly Color AfterfireFlash = new Color(1f, 0.55f, 0.2f);       // destello en la boca
	public static readonly Color AfterfireReflection = new Color(1f, 0.45f, 0.12f); // reflejo en la pista
	public static readonly Color BoostCooldownFill = new Color(Orange, 0.3f);    // relleno atenuado de la carga en cooldown
	public static readonly Color BoostCooldownBorder = new Color(Orange, 0.55f); // borde atenuado de la carga en cooldown
	public static readonly Color BoostEmpty = Blue;                 // borde de la esfera de carga vacía
	public static readonly Color BoostEmptyFill = new Color(Blue, 0.25f);    // relleno apagado de la carga vacía
	public static readonly Color BoostBlockedFill = new Color(Red, 0.3f);    // relleno de la carga bloqueada por daños (nivel 3)
	public static readonly Color BoostBlockedBorder = new Color(Red, 0.55f); // borde de la carga bloqueada por daños
	public static readonly Color BarrierBand = Cyan;                // bordes exteriores (gruesos) de las franjas de la barrera: base y remate
	public static readonly Color BarrierBandInner = new Color(Cyan, 0.85f); // bordes interiores de las franjas
	public static readonly Color BarrierBandTie = new Color(Cyan, 0.6f);    // travesaños de las franjas
	public static readonly Color BarrierFill = new Color(Blue, 0.5f);   // línea media del relleno de la barrera
	public static readonly Color BarrierPost = new Color(Blue, 0.4f);   // verticales del relleno de la barrera
	public static readonly Color BarrierFlash = Orange;             // destello de impacto en la barrera
	public static readonly Color CrashLight = new Color("FF9A3C");  // luz de los golpes medios y fuertes
	public static readonly Color SpinMarkHot = new Color(1.5f, 0.7f, 0.2f);      // marcas del trompo: al rojo vivo al nacer…
	public static readonly Color SpinMarkCold = new Color(0.8f, 0.22f, 0.03f);   // …y ya frías (lineales, como en la maqueta)
	// Fuego del daño 3 (spec docs/naves-13-destruccion.md, 3): lineales, como en la maqueta, menos el de la luz
	public static readonly Color SevereFireEdge = new Color(1f, 0.13f, 0.015f);  // llama: rojo oscuro en los bordes…
	public static readonly Color SevereFireMid = new Color(1f, 0.42f, 0.06f);    // …naranja…
	public static readonly Color SevereFireCore = new Color(1f, 0.80f, 0.38f);   // …y amarillo en la base
	public static readonly Color SevereEmberHot = new Color(1f, 0.5f, 0.1f);     // brasa al nacer…
	public static readonly Color SevereEmberCold = new Color(1f, 0.2f, 0.1f);    // …y al apagarse
	public static readonly Color SevereSmokeTint = new Color(1.35f, 0.42f, 0.10f);   // humo recién salido del fuego
	public static readonly Color SevereSmokeGlow = new Color(1f, 0.33f, 0.07f);  // humo alumbrado por el fuego
	public static readonly Color SevereFireLight = new Color("FF7A24");          // luz del fuego
	// Casco roto (spec docs/naves-13-destruccion.md, 4.4): lineales, como en la maqueta, menos el del cristal
	public static readonly Color DestroyedSmoke = new Color(0.07f, 0.07f, 0.07f);       // al romperse la nave: humo casi negro…
	public static readonly Color DestroyedSmokeHot = new Color(0.38f, 0.13f, 0.04f);    // …o recién salido del fuego…
	public static readonly Color DestroyedDust = new Color(0.10f, 0.095f, 0.09f);       // …y polvo de cada golpe de la caída
	public static readonly Color DestroyedScar = new Color(0.004f, 0.004f, 0.005f);     // surcos ya fríos…
	public static readonly Color DestroyedScorch = new Color(0.004f, 0.0035f, 0.003f);  // …y mancha quemada
	public static readonly Color BurntSoot = new Color(0.006f, 0.0055f, 0.006f);      // hollín…
	public static readonly Color BurntSootLight = new Color(0.030f, 0.026f, 0.023f);  // …donde clarea…
	public static readonly Color BurntAsh = new Color(0.085f, 0.077f, 0.072f);        // …y ceniza
	public static readonly Color BurntRust = new Color(0.16f, 0.062f, 0.024f);        // cerco de óxido del hollín
	public static readonly Color BurntScratch = new Color(0.33f, 0.32f, 0.31f);       // rayones hasta el metal
	public static readonly Color BurntEdge = new Color(0.34f, 0.31f, 0.29f);          // borde de los desgarros…
	public static readonly Color BurntHot = new Color(1.9f, 0.42f, 0.055f);           // …y al rojo (emisión)
	public static readonly Color BurntInside = new Color(0.022f, 0.020f, 0.019f);     // chapa por dentro
	public static readonly Color BurntCrack = new Color(0.55f, 0.6f, 0.66f);          // grietas del cristal
	public static readonly Color BurntGlass = new Color("0C0D10", 0.72f);             // cristal ahumado
	public static readonly Color RivalStateClear = Cyan;            // depuración: estado y pasillo de un rival con la trazada clara
	public static readonly Color RivalStatePass = Magenta;          // ídem apartándose para pasar
	public static readonly Color RivalStateFollow = Orange;         // ídem siguiendo a la de delante
	public static readonly Color RivalStateSlip = Blue;             // ídem pegada detrás en el rebufo
	public static readonly Color RivalStateAttack = BlueGray;       // ídem adelantando decidida
	public static readonly Color RivalStateDefend = new Color(Cyan, 0.45f);   // ídem cubriendo el interior
	public static readonly Color HullShapeEnvelope = Cyan;          // depuración: contorno del casco contra el muro
	public static readonly Color HullShapePart = Magenta;           // ídem piezas del casco entre naves
	public static readonly Color HullShapeContact = Orange;         // ídem punto que toca la barrera
	public static readonly Color StartLightOn = Magenta;            // luz del semáforo 2D encendida (StartLightsView; el HUD ya no la usa)
	public static readonly Color StartLightGlow = new Color(Magenta, 0.25f); // halo de la luz encendida
	public static readonly Color StartLightOff = BoostEmpty;        // borde de la luz apagada (como la carga de boost vacía)
	public static readonly Color StartLightOffFill = BoostEmptyFill; // relleno de la luz apagada
	public static readonly Color Countdown = Cyan;                  // número de la cuenta atrás y READY?
	public static readonly Color CountdownGlow = new Color(Cyan, 0.55f);   // halo de la cuenta atrás y READY?
	public static readonly Color Go = Orange;                       // texto GO! de la salida
	public static readonly Color GoGlow = new Color(Orange, 0.55f); // halo del GO!
	public static readonly Color ResultsBorder = Cyan;              // borde de la pantalla de resultados
	public static readonly Color ResultsBackground = new Color(Background, 0.85f); // fondo semitransparente de los resultados

	// --- Elementos del circuito (spec docs/elementos-circuito.md). Brillo y opacidad se aplican multiplicando el color ---
	public static readonly Color TrackRung = Blue;                  // transversales del suelo (opacidad en el Inspector del Track)
	public static readonly Color TrackLane = Blue;                  // carriles discontinuos y línea central del suelo (ídem)
	public static readonly Color FinishGate = Orange;               // pórtico de meta
	public static readonly Color CheckpointGate = Cyan;             // pórticos de checkpoint (brillo en reposo en el Inspector)
	public static readonly Color GateFlashWhite = White;            // hacia dónde va el color en los destellos de meta y checkpoints
	public static readonly Color CheckpointText = Cyan;             // S1 y tiempo del panel del checkpoint
	public static readonly Color SectorBetter = Cyan;               // diferencia de sector que mejora (panel y HUD)
	public static readonly Color SectorWorse = Orange;              // diferencia de sector que empeora (panel y HUD)
	public static readonly Color GridMark = Cyan;                   // marco y número de cada puesto de parrilla
	public static readonly Color GridMarkPlayer = White;            // marco y número del puesto del jugador
	public static readonly Color StartPanel = Cyan;                 // marco del semáforo de la meta (al 55 %)
	public static readonly Color StartLamp = Orange;                // luces del semáforo de la meta (apagada al 50 %)
	public static readonly Color StartLampLit = Orange.Lerp(White, 0.15f);   // luz encendida: naranja con un toque de blanco
	public static readonly Color StartLampGo = Cyan;                // destello de salida
	// Rojo del semáforo F1 del kit (spec docs/circuito-meta-salida.md, 4.1): la única pieza del juego en rojo, por decisión
	// del usuario (excepción a la paleta, como las luces de freno)
	public static readonly Color StartLightsRed = new Color("FF2A14");
	public static readonly Color CurveChevron = Orange;             // chevrons de los avisos de curva
	public static readonly Color CrestBeacon = Orange;              // balizas ^ de cresta
	public static readonly Color CrestBarrier = Orange;             // tramo de barrera iluminada de la cresta
	// Kit de circuito (spec docs/circuito-kit-base.md): material provisional de las piezas sin material propio, hasta
	// que lleguen los del kit (etapa 3). Superficie gris y la luz incrustada (máscara B) en cian
	public static readonly Color KitProvisionalSurface = new Color(0.42f, 0.45f, 0.5f);
	public static readonly Color KitProvisionalLight = Cyan;
	// Pieza de calibración kit_probe (etapa 3): pintura de la tira, metal y goma del poste
	public static readonly Color KitProbePaint = new Color(0.36f, 0.38f, 0.42f);
	public static readonly Color KitProbeMetal = new Color(0.62f, 0.64f, 0.67f);
	public static readonly Color KitProbeRubber = new Color(0.05f, 0.05f, 0.055f);
	public static readonly Color KitProbeBase = new Color(0.045f, 0.05f, 0.058f);   // base oscura bajo la luz incrustada
	// Barrera B (spec docs/circuito-suelo-pianos-barrera.md, 4.5): luz azul que da el labio de la barrera
	public static readonly Color KitBarrierGlow = new Color("4A7DFF");
	// Suelo, pianos y barrera (spec docs/circuito-suelo-pianos-barrera.md, 3–5): colores de la maqueta. Las luces (vec3 de
	// KitEmissive) van tal cual, como las líneas
	public static readonly Color KitSlab = new Color("0B0D11");                 // losa: canto y bajos
	public static readonly Color KitSlabLight = new Color("FF9D32");            // línea de luz del canto
	public static readonly Color KitFloorWet = new Color("161A21");             // suelo A, composite mojado
	public static readonly Color KitFloorWetWear = new Color("252B35");         // su desgaste
	public static readonly Color KitFloorWetEdge = Cyan;                         // luz del borde del suelo A
	public static readonly Color KitLanePilot = new Color("245BFF");            // pilotos de carril del suelo A
	public static readonly Color KitFloorWipeout = new Color("3D424D");         // suelo Wipeout HD
	public static readonly Color KitFloorWipeoutWear = new Color("525866");
	public static readonly Color KitFloorWipeoutEdge = new Color("CFE4FF");     // luz del borde del Wipeout HD
	public static readonly Color KitKerbOrange = new Color("FF6A10");           // placas naranjas del piano
	public static readonly Color KitKerbGraphite = new Color("1B1E24");         // placas grafito
	public static readonly Color KitKerbJoint = new Color("FF9D32");            // junta de luz entre placas
	public static readonly Color KitWearMetal = new Color("9EA3AB");            // metal que asoma con el desgaste
	public static readonly Color KitBarrierPanel = new Color("808794");         // paneles claros de la barrera
	public static readonly Color KitBarrierStripe = new Color("3B6CFF");        // franja azul del labio
	public static readonly Color KitCrestStripe = new Color("FF9D32");          // la franja en el tramo de cresta
	public static readonly Color KitCrestBand = new Color("FF9D32");            // chevrons de la señal de cresta (circuito-cresta, 4)
	public static readonly Color KitCrestBandWhite = new Color(1f, 0.93f, 0.8f);   // blanco cálido del pulso de la señal de cresta
	public static readonly Color KitChevron = new Color("FF8A2A");              // chevrons holográficos de curva (15.1)
	public static readonly Color KitCurveOrange = new Color("FF9D32");          // franja del labio y su luz en los tramos de curva (15.1.4)
	// Meta, semáforo, parrilla y checkpoints (spec docs/circuito-meta-salida.md, 2.2 y 4.5)
	public static readonly Color KitStructureDark = new Color("1A1E26");        // Oscuro: cordones, cajas, carteles
	public static readonly Color KitPanelLight = new Color("B4B9C2");           // Claro: paneles de la torre
	public static readonly Color KitGraphite = new Color("2A2D33");             // Grafito: remates, perfiles, tirantes
	public static readonly Color KitGlass = new Color("0A1119");                // cristal del ventanal
	public static readonly Color KitGlassGlow = new Color("0B2A3A");            // su luz interior
	public static readonly Color KitGrate = new Color("353A42");                // rejilla de las pasarelas
	public static readonly Color KitReflector = new Color("3B4049");            // reflector cónico del semáforo
	public static readonly Color KitScreenBase = new Color("05070D");           // fondo apagado de las pantallas
	// Postes de luz (spec docs/circuito-postes.md, 5.1): por tipo, el de su lente, su luz real, su charco y su haz
	public static readonly Color KitPostMast = new Color("E4EEFF");
	public static readonly Color KitPostGantry = new Color("C8F6FF");
	public static readonly Color KitPostHalo = new Color("B4CCFF");
	public static readonly Color KitPostLedArm = new Color("B8F0FF");
	// Túnel 2.0 del kit (spec docs/circuito-tunel-wipeout.md, 5.1 y 5.3): superficies de la ficha; las líneas de luz van
	// con KitBarrierGlow (el cian del juego)
	public static readonly Color TunnelPanel = new Color("EEF1F5");             // paneles blancos lacados
	public static readonly Color TunnelPanelSector = new Color("C9CED6");       // placa de sector
	public static readonly Color TunnelGap = new Color("06080B");               // forro de detrás de las juntas y repisa
	public static readonly Color TunnelChannel = new Color("07080A");           // canales de luz y marco
	public static readonly Color TunnelMouth = new Color("DFE3E8");             // collar de las bocas
	public static readonly Color TunnelSkin = new Color("C4C9D1");              // piel exterior
	// Luces reales del túnel: el azul de la fila de la barrera mezclado con blanco (≈ #AEC4FF); se ajusta a ojo
	public static readonly Color TunnelLight = KitBarrierGlow.Lerp(White, 0.55f);
	public static readonly Color GridField = Blue;                              // campo de fuerza de la parrilla
	public static readonly Color GridFieldWhite = new Color(0.8f, 0.9f, 1f);    // su canto
	public static readonly Color ScreenLap = Cyan;                              // LAP n en marcador y cartel
	public static readonly Color ScreenPosition = Orange;                       // P1…P8 en el marcador
	public static readonly Color ScreenLabel = BlueGray;                        // LAST, BEST, READY
	public static readonly Color ScreenTime = White;                            // tiempos del marcador
	public static readonly Color ScreenHighlight = Orange;                      // LAST recién hecho y nombre del circuito
	public static readonly Color ScreenStripes = Cyan;                          // rayado del fondo de las pantallas (al 8 %)
	public static readonly Color FinishFlashPlayer = Orange;                    // destello de la torre al cruzar tú la meta
	public static readonly Color FinishCheerCyan = Cyan;                        // ánimos holográficos de la meta y su destello
	public static readonly Color FinishCheerOrange = Orange;
	public static readonly Color FinishCheerMagenta = Magenta;
	public static readonly Color FinishCheerBlue = Blue;
	public static readonly Color HoloAtlasInk = White;                          // letras de las texturas de hologramas (se tiñen en el shader)
	public static readonly Color HoloAtlasBlank = new Color(0f, 0f, 0f);        // su fondo

	// --- Menú principal ---
	public static readonly Color MenuTitle = Cyan;                  // VECTORY
	public static readonly Color MenuTitleGlow = new Color(Cyan, 0.55f);    // halo de VECTORY
	public static readonly Color MenuRacing = Orange;               // RACING
	public static readonly Color MenuRacingGlow = new Color(Orange, 0.45f); // halo de RACING
	public static readonly Color MenuSpeedLine = Cyan;              // líneas de velocidad del título (la central usa Blue)
	public static readonly Color MenuSpeedLineDim = new Color(Cyan, 0.6f);  // línea de velocidad tenue
	public static readonly Color MenuSelected = Cyan;               // opción seleccionada y su barra
	public static readonly Color MenuSelectedGlow = new Color(Cyan, 0.55f); // halo de la opción seleccionada
	public static readonly Color MenuIdle = BlueGray;               // opción activa sin seleccionar
	public static readonly Color MenuDisabled = new Color(Blue, 0.55f);     // opción desactivada
	public static readonly Color MenuHint = new Color(BlueGray, 0.6f);      // COMING SOON
	public static readonly Color Version = new Color(BlueGray, 0.7f);       // número de versión
	public static readonly Color MenuGrid = Blue;                   // rejilla de horizonte del fondo
	public static readonly Color MenuHorizon = Cyan;                // línea del horizonte
	public static readonly Color MenuShade = Background;            // sombra izquierda, detrás del texto

	// --- Pausa ---
	public static readonly Color PauseDim = Background;             // atenuado de toda la pantalla (opacidad en el Inspector)
	public static readonly Color PauseBand = Background;            // fondo de la franja (opacidad en el Inspector)
	public static readonly Color PauseLine = Cyan;                  // líneas de arriba y abajo de la franja
	public static readonly Color PauseLineGlow = new Color(Cyan, 0.25f);    // halo de esas líneas
	public static readonly Color PauseTitle = Cyan;                 // PAUSED
	public static readonly Color PauseTitleGlow = new Color(Cyan, 0.5f);    // halo de PAUSED
	public static readonly Color ConfirmTitle = Orange;             // RESTART RACE? / BACK TO MAIN MENU? (alerta)
	public static readonly Color ConfirmTitleGlow = new Color(Orange, 0.45f); // halo del título de confirmación
	public static readonly Color DestroyedTitle = Red;              // SHIP DESTROYED
	public static readonly Color DestroyedTitleGlow = new Color(Red, 0.5f);   // halo de SHIP DESTROYED
	public static readonly Color PauseHint = BlueGray;              // ESC · CONTINUE / CURRENT RACE PROGRESS WILL BE LOST
	public static readonly Color MenuSeparator = new Color(Blue, 0.7f);     // separadores (pausa y resultados)

	// --- Pantalla RECORDS ---
	public static readonly Color RecordsHeader = Cyan;              // cabeceras TIME TRIAL / RACE
	public static readonly Color RecordsEmptyTime = new Color(BlueGray, 0.6f);  // --:--.--- sin récord
	public static readonly Color RecordsArrow = Cyan;               // flechas del selector de circuito (activas)

	// --- SELECT CIRCUIT ---
	public static readonly Color MiniatureEdge = Cyan;              // bordes de pista de la miniatura
	public static readonly Color MiniatureCenter = Blue;            // línea central discontinua de la miniatura
	public static readonly Color MiniatureFinish = Orange;          // línea de meta de la miniatura
	public static readonly Color MiniatureGrid = Blue.Darkened(0.72f);      // rejilla bajo la miniatura
	public static readonly Color SelectName = Cyan;                 // nombre del circuito
	public static readonly Color SelectNameGlow = new Color(Cyan, 0.5f);    // halo del nombre
	public static readonly Color SelectHeader = Cyan;               // RACE · SELECT CIRCUIT y cabeceras del panel
	public static readonly Color SelectLabel = BlueGray;            // descripción, contador y etiquetas de datos
	public static readonly Color SelectValue = Cyan;                // valores de datos y récords
	public static readonly Color SelectDataBar = Blue;              // línea vertical a la izquierda de cada dato
	public static readonly Color SelectTestTag = Orange;            // etiqueta TEST
	public static readonly Color SelectTestTagBorder = new Color(Orange, 0.7f);
	public static readonly Color SelectNavBorder = Blue;            // borde de los botones ‹ ›
	public static readonly Color SelectArrow = Cyan;                // flechas ‹ › con más de un circuito
	public static readonly Color SelectArrowDisabled = new Color(Blue, 0.4f);   // flechas con un solo circuito
	public static readonly Color SelectPanel = new Color(Background, 0.92f);    // fondo del panel de telemetría
	public static readonly Color SelectPanelLine = Cyan;            // línea izquierda del panel
	public static readonly Color SelectPanelGlow = new Color(Cyan, 0.18f);      // halo de esa línea, hacia la izquierda
	public static readonly Color SelectFooter = new Color(BlueGray, 0.7f);      // ← → CIRCUIT · ↑ ↓ OPTION · ENTER SELECT
	public static readonly Color ProfileLine = Cyan;                // perfil de elevación
	public static readonly Color ProfileGuide = new Color(Blue, 0.45f);         // líneas guía del perfil (+E / −E)
	public static readonly Color ProfileSector = new Color(Blue, 0.7f);         // líneas de sector del perfil

	// --- SELECT SHIP ---
	public static readonly Color ShipNameDisabled = new Color(Blue, 0.75f);     // nombre de una nave COMING SOON
	public static readonly Color ShipTag = BlueGray;                // etiqueta COMING SOON
	public static readonly Color ShipTagBorder = new Color(BlueGray, 0.5f);
	public static readonly Color ShipValueEmpty = new Color(BlueGray, 0.6f);    // — de una nave COMING SOON
	public static readonly Color ShipDamageOff = BlueGray;          // DAMAGE OFF en TIME TRIAL
	public static readonly Color ShipBoost = Orange;                // valor de BOOST
	public static readonly Color ShipBarOn = Cyan;                  // segmento encendido
	public static readonly Color ShipBarGlow = new Color(Cyan, 0.3f);           // halo del segmento encendido
	public static readonly Color ShipBarOff = new Color(Blue, 0.7f);            // borde del segmento apagado
	public static readonly Color ShipBarEmpty = new Color(Blue, 0.35f);         // borde del segmento de una nave COMING SOON
	public static readonly Color HologramRing = new Color(Blue, 0.45f);         // anillo de proyección
	public static readonly Color HologramRingInner = new Color(Cyan, 0.3f);     // anillo interior discontinuo
	public static readonly Color ShipPlaceholderFrame = Blue;       // marco del placeholder
	public static readonly Color ShipPlaceholderTitle = new Color(BlueGray, 0.75f);  // SHIP IN DEVELOPMENT
	public static readonly Color ShipPlaceholderHint = new Color(BlueGray, 0.5f);    // COMING SOON del placeholder
	public static readonly Color DragCursorFill = Cyan;             // cursor de mano del arrastre

	// --- PAINT (spec docs/selector-pinturas.md) ---
	public static readonly Color PaintName = new Color(0xE9F6FFFF);         // nombre de la pintura (blanco azulado de la spec)

	// SETTINGS (spec docs/settings.md, 3; designs/settings.html, composición C)
	public static readonly Color SettingsName = Cyan;                              // nombre del ajuste elegido, en grande
	public static readonly Color SettingsNameGlow = new Color(Cyan, 0.55f);         // su halo
	public static readonly Color SettingsGroupText = BlueGray;                      // grupo a la izquierda y explicación
	public static readonly Color SettingsValueText = Cyan;                          // valor junto al grupo
	public static readonly Color SettingsHighlight = PaintName;                     // partes resaltadas de la explicación
	public static readonly Color SettingsRow = new Color(BlueGray, 0.85f);          // nombre de una fila
	public static readonly Color SettingsRowValue = PaintName;                      // valor de una fila
	public static readonly Color SettingsRowSelected = Cyan;                        // fila elegida, su barra y su halo
	public static readonly Color SettingsRowGradient = new Color(Cyan, 0.14f);      // degradado detrás de la fila elegida
	public static readonly Color SettingsRowDisabled = new Color(BlueGray, 0.45f);  // fila en COMING SOON
	public static readonly Color SettingsGroupHeader = new Color(BlueGray, 0.85f);  // cabecera de grupo de la lista
	public static readonly Color SettingsComingSoon = new Color(BlueGray, 0.6f);    // COMING SOON
	public static readonly Color SettingsArrow = new Color(Blue, 0.9f);             // ‹ › sin elegir
	public static readonly Color SettingsSegmentOff = new Color(Blue, 0.75f);       // borde de un segmento apagado, de OFF / ON
	public static readonly Color SettingsSegmentGlow = new Color(Cyan, 0.7f);       // halo de un segmento encendido
	public static readonly Color SettingsToggleOnText = Background;                 // texto de la opción elegida de OFF / ON
	public static readonly Color SettingsKeyBorder = new Color(Cyan, 0.55f);        // recuadro de una tecla
	public static readonly Color SettingsKeyFixed = new Color(BlueGray, 0.3f);      // recuadro de una tecla fija (ESC)
	public static readonly Color SettingsKeyFixedText = new Color(BlueGray, 0.7f);  // su texto
	public static readonly Color SettingsKeyWaiting = Orange;                       // PRESS A KEY
	public static readonly Color SettingsPreviewBorder = new Color(Blue, 0.6f);     // borde de la vista previa
	public static readonly Color SettingsPreviewBackground = new Color(0x04060BFF);  // fondo de la vista previa
	public static readonly Color SettingsPreviewLabel = new Color(BlueGray, 0.6f);  // PREVIEW
	public static readonly Color SettingsPreviewDim = new Color(BlueGray, 0.7f);    // textos tenues de la vista previa
	public static readonly Color SettingsPreviewGlow = new Color(Cyan, 0.35f);      // halo de la vista previa (bloom)
	public static readonly Color SettingsPreviewSpeedLine = new Color(0xBFF6FF8C);   // líneas de velocidad de la vista previa
	public static readonly Color SettingsPreviewHorizon = new Color(Cyan, 0.35f);   // horizonte de la pista de la vista previa
	public static readonly Color SettingsPreviewLane = new Color(Blue, 0.7f);       // carriles de la pista de la vista previa
	public static readonly Color SettingsPreviewRival = Magenta;                    // nave rival de la vista previa
	public static readonly Color SettingsPreviewVignette = Background;              // oscurecimiento de los bordes (TUNNEL VISION)
	public static readonly Color SettingsToastBackground = new Color(Background, 0.94f);   // aviso corto (DEFAULTS RESTORED)
	public static readonly Color SettingsToastGlow = new Color(Cyan, 0.4f);         // su halo
	public static readonly Color PaintSwatchBorder = new Color(Blue, 0.7f); // borde de una muestra
	public static readonly Color PaintSwatchHover = Cyan;                   // borde de la muestra bajo el ratón
	public static readonly Color PaintSwatchSelected = Cyan;                // contorno de la muestra seleccionada
	public static readonly Color PaintSwatchSelectedGlow = new Color(Cyan, 0.7f);   // su halo
	public static readonly Color PaintEquipped = Cyan;                      // rombo de la equipada y su halo
	public static readonly Color PaintTagEquipped = Cyan;                   // etiqueta EQUIPPED
	public static readonly Color PaintTagEquippedBorder = new Color(Cyan, 0.6f);
	public static readonly Color PaintTagPreview = BlueGray;                // etiqueta PREVIEW
	public static readonly Color PaintTagPreviewBorder = new Color(BlueGray, 0.45f);
	public static readonly Color DragCursorOutline = Background;

	// --- TIME TRIAL y récords ---
	public static readonly Color DeltaBetter = Green;               // delta: mejor (o igual) que el récord
	public static readonly Color DeltaBetterGlow = new Color(Green, 0.5f);
	public static readonly Color DeltaWorse = Red;                  // delta: peor que el récord
	public static readonly Color DeltaWorseGlow = new Color(Red, 0.5f);
	public static readonly Color NewRecord = Orange;                // NEW RECORD (franja de fin de vuelta y resultados)
	public static readonly Color NewRecordGlow = new Color(Orange, 0.5f);
	public static readonly Color GhostLine = new Color(BlueGray, 0.35f);    // nave fantasma: azul grisáceo translúcido, sin brillo

	// --- Daños (indicador de tres segmentos del HUD) ---
	public static readonly Color DamageNone = Green;                // nivel 0
	public static readonly Color DamageLight = Yellow;              // nivel 1
	public static readonly Color DamageHeavy = Red;                 // niveles 2 y 3
	public static readonly Color DamageLightGlow = new Color(Yellow, 0.5f); // halo de los segmentos encendidos
	public static readonly Color DamageHeavyGlow = new Color(Red, 0.5f);
	public static readonly Color DamageNoneOff = new Color(Green, 0.6f);    // borde de un segmento apagado, según el nivel
	public static readonly Color DamageLightOff = new Color(Yellow, 0.6f);
	public static readonly Color DamageHeavyOff = new Color(Red, 0.6f);

	// --- Clasificación del HUD (spec docs/rivales-2-clasificacion.md, 3.4): puesto del jugador y PLAYER en Cyan, puesto
	// de los rivales en Magenta, /8 e intervalo en BlueGray, fondo Background ---
	public static readonly Color StandingsName = new Color(0xE9F6FFFF);             // apodo de un rival (blanco azulado)
	public static readonly Color StandingsPlayerStrip = new Color(Cyan, 0.12f);     // franja detrás de la fila del jugador

	// --- Clasificación en resultados (spec docs/rivales-2-clasificacion.md, 7.1): mismos colores que el panel, más ---
	public static readonly Color ClassificationProvisional = Orange;               // N PROVISIONAL y su punto
	public static readonly Color ClassificationFinal = Cyan;                       // FINAL
	public static readonly Color ClassificationEstimated = BlueGray;               // etiqueta EST (y su recuadro, atenuado)
	public static readonly Color ClassificationArrival = Cyan;                     // destello de la fila al llegar el rival
	public static readonly Color ResultsDivider = new Color(Blue, 0.35f);          // línea sobre las opciones en fila

	// --- Clima de las ambientaciones (spec docs/circuito-luz-ambiente.md, 5.4), los de la maqueta (sRGB) ---
	public static readonly Color AmbienceStar = BlueGray;                          // estrellas (#A6B8D8)
	public static readonly Color AmbienceRain = new Color("9FB4D8");               // trazos de lluvia (en suma, con su opacidad)

	// --- Rastro en pista (spec docs/naves-10-rastro.md, 6), los de la maqueta. El polvo, el de la ambientación (DustTrailColor) ---
	public static readonly Color WakeWater = new Color(0.86f, 0.93f, 1f);          // agua: blanco frío, lineal
	public static readonly Color WakeDust = new Color("8E98AE");                   // polvo sin ambientación
	public static readonly Color WakeNightSky = new Color("A3B3D6");               // luz de la pista de noche y en el túnel: de arriba…
	public static readonly Color WakeNightGround = new Color("6A7690");            // …y de abajo
	public static readonly Color WakeBarrierBlue = new Color("8FB0FF");            // luz de la barrera…
	public static readonly Color WakeBarrierOrange = new Color("FFBE80");          // …y en los tramos de curva
	public static readonly Color WakePostLight = new Color("EEF6FF");              // postes de luz
	public static readonly Color BurstSpark = new Color("FF8A30");                 // luz de las chispas de una explosión
	public static readonly Color BurstScratchWhite = new Color(1f, 0.8f, 0.5f);    // arañazo al rojo, lineal: recién hecho…
	public static readonly Color BurstScratchOrange = new Color(1f, 0.42f, 0.1f);  // …al enfriarse…
	public static readonly Color BurstScratchRed = new Color(0.5f, 0.05f, 0.01f);  // …y al final
	public static readonly Color BurstZone = Magenta;                              // zonas ocultas (depuración, F9)
	public static readonly Color WakeBoostFlame = new Color("FF9A48");             // llama con boost

	// --- Escenografía de las ambientaciones (spec docs/circuito-luz-ambiente.md, 5.1 a 5.3), los de la maqueta ---
	// Tonos de las ventanas encendidas: en la maqueta son números del shader (lineales), así que van al shader tal cual,
	// sin pasar de sRGB a lineal
	public static readonly Color CityWindowCold = BlueGray;                        // frío (#A6B8D8)
	public static readonly Color CityWindowCyan = new Color("6BDBFF");             // cian
	public static readonly Color CityWindowWarm = new Color("FFC890");             // cálido
	public static readonly Color CityGlass = new Color("1A2433");                  // cristal oscuro de las ventanas
	public static readonly Color CityMachine = new Color("2A2E36");                // máquinas de azotea y antenas
	public static readonly Color CityBeacon = new Color("FF3B2A");                 // balizas rojas de las antenas (× 3, en suma)
	public static readonly Color CityNeonCyan = Cyan;                              // neones (× 1,6 × CityNeons)
	public static readonly Color CityNeonMagenta = Magenta;
	public static readonly Color AnchorBase = Background;                          // haces de anclaje: abajo…
	public static readonly Color AnchorGlow = Cyan;                                // …y arriba (× 0,7)

	// Un color por su nombre (manifiestos y fichas del kit de circuito: "Cyan", "KitProbePaint"…). Al montar, no por frame
	public static bool TryGet(string name, out Color color)
	{
		System.Reflection.FieldInfo field = string.IsNullOrEmpty(name)
			? null
			: typeof(Palette).GetField(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
		if (field != null && field.FieldType == typeof(Color))
		{
			color = (Color)field.GetValue(null);
			return true;
		}
		color = default;
		return false;
	}
}
