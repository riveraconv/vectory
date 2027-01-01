using System;

namespace Vectory.Audio;

// Receta del sonido de tu nave (spec docs/sonido-3-motores-naves.md, 11): capas (núcleo y las de la sección 5, por
// EngineLayer), tono, bamboleo, difuminado en punta y volumen general. Sale del Inspector (bloque «Sintetizador» del
// Player, subgrupos «Capas» y «Núcleo»); el Player pasa siempre el mismo objeto. Las velocidades van en km/h de VECTOR
// (punta 396): en las demás naves se escalan por su punta (3.2). Datos puros.
public sealed class EngineRecipe
{
	public const double ReferenceTopKmh = 396;   // punta base de VECTOR: la de los umbrales de la spec

	// Encendido y volumen de cada capa (1 = 100 %): núcleo, rugido, empuje, aire, boost, turbina, propulsor, núcleo 2 y firma
	public readonly bool[] Layers = { true, true, true, true, true, true, true, true, true };
	// Los de la maqueta, salvo núcleo al 30 %, aire y turbina a menos de la mitad y firma al 75 % (sonido-4, decisiones del
	// usuario: volúmenes de la maqueta y luego ajustar; con la salida de la maqueta, aire y turbina sobresalían)
	public readonly float[] Volumes = { 0.3f, 0.7f, 0.6f, 0.2f, 1f, 0.25f, 0.5f, 1f, 0.75f };

	public float Rise = 0.18f;          // subida de tono con la velocidad
	public float Saturation = 140f;     // sat, km/h: velocidad a la que llega el tono
	public float Push = 0.05f;          // empujón de tono por gas
	public float Bright = 0.7f;         // brillo por gas
	public float Wobble = 0.4f;         // bamboleo antigravedad
	public float WobbleFast = 3.6f;     // Hz: ritmo del bamboleo a 0 km/h
	public float WobbleDeep = 1.6f;     // amplitud del bamboleo en punta (×)
	// Difuminado en punta de tu nave: solo el núcleo, de 370 km/h a la punta hasta el 53 % (40/75), y el boost no lo quita,
	// como en la maqueta (sonido-4, decisión del usuario; antes, todo lo continuo del 90 % hasta la mitad)
	public float CoreFadeFrom = 370f;          // km/h
	public float CoreFadeLevel = 40f / 75f;
	// Difuminado en punta de los rivales: todo lo continuo (núcleo y empuje), del 90 % a la punta, hasta la mitad; el boost
	// lo quita (sonido-3, decisión del usuario: en punta, empujando, el sonido fijo cansaba)
	public float FadeFrom = 356.4f;     // km/h: desde aquí se difumina hasta la punta…
	public float FadeLevel = 0.5f;      // …hasta este volumen
	public float Master = 1f;           // salida m · master, sin saturar (sonido-4, como la maqueta); ajustar de oído (8)

	// Núcleo 2 antigravedad (spec docs/sonido-4-nucleo2-firma.md, 2 y 10; subgrupo «Núcleo 2» del Inspector)
	public float AgIn = 40f;            // km/h: parado no suena; entra con la velocidad hasta aquí
	public float AgBrake = 0.25f;       // al frenar: tono y ciclos más abajo
	public float AgStop = 1f;           // s: al parar se apaga en esto (τ = AgStop / 3)
	public float AgPast = 0.25f;        // al parar: sigue bajando de tono mientras se apaga
	public float AgBackground = 0.15f;  // sin gas: en segundo plano…
	public float AgLiftVolume = 0.2f;   // …más este volumen extra (35 % en total)
	public float AgDrop = 0.25f;        // sin gas: bajada de vueltas, tono
	public float AgDropRate = 0.45f;    // sin gas: frenada de los ciclos
	public float AgDropTime = 1.2f;     // s: tiempo de la bajada (τ = AgDropTime / 2,5)
	public float AgLow = 2f;            // ciclos por s a 0 km/h…
	public float AgMid = 6.5f;          // …a 200 km/h…
	public float AgHigh = 17f;          // …y donde empieza el difuminado
	public float AgFade = 40f;          // km/h: se difumina del todo en los últimos antes de la punta
	public float AgDepth = 0.9f;        // profundidad de la oscilación
	public int AgSharp = 2;             // forma: ((1 + cos) / 2)^AgSharp (más = más seca)
	public float AgWow = 25f;           // cents: vaivén de tono en cada ciclo
	public float AgBright = 0.6f;       // brillo con gas
	public float AgOctave = 0.5f;       // nota respecto al núcleo

	// Firma de la nave (spec docs/sonido-4-nucleo2-firma.md, 4 y 10; subgrupo «Firma» del Inspector)
	public float SigGas = 0.5f;         // sube con el gas
	public float SigMotion = 1f;        // movimiento: × vibrato, temblor e irregularidad
	public float SigEvents = 1f;        // tsik de BLADE y quejido de HAMMER

	// Cola del boost (spec docs/sonido-6-cola-boost.md, 3.1 y 7; subgrupo «Cola del boost» del Inspector)
	public float TailVolume = 1f;          // todas las colas (para subirlas o bajarlas, esto, no los niveles)
	public bool TailShortOnCancel = true;  // al cancelar el boost frenando, la cola corta (si no, nada)
	public float TailShortDuration = 0.5f; // cola corta: × duración…
	public float TailShortDepth = 0.55f;   // …profundidad de la caída…
	public float TailShortVolume = 0.75f;  // …y volumen
	// Por cola, con BoostTailVoice de índice (V3, B1, H3): duración D (s) y nivel, que iguala las tres entre sí
	public readonly float[] TailDur = { 1.6f, 1.5f, 2.1f };
	public readonly float[] TailLevel = { 2.3f, 0.95f, 1.53f };

	// Aterrizaje (spec docs/sonido-7-aterrizaje.md v3.0, 6; subgrupo «Aterrizaje» del Inspector). Los umbrales de nivel son
	// los de pista-3d (grupo «Vuelo» del Player), no van aquí
	public float LandingVolume = 1f;     // todo el aterrizaje (para subirlo o bajarlo, esto, no los niveles)
	public float LandingMinSpeed = 1f;   // m/s de caída: por debajo no suena
	// Por nivel (suave, medio, fuerte): volumen G y brillo k del golpe medio entre naves (sonido-8) que suena; en suave, sin
	// roce ni chispas
	public readonly float[] LandingG = { 0.28f, 0.46f, 0.65f };
	public readonly float[] LandingK = { 0.45f, 0.6f, 0.75f };

	// Golpes de choque (spec docs/sonido-8-choques.md, 2.2 y 9; subgrupo «Choques» del Inspector): volumen de todos (por
	// fuera del generador) y, por nivel (medio, fuerte), volumen G y brillo k
	public float CollisionVolume = 1f;
	public readonly float[] HitG = { (float)CollisionGenerator.DefaultMediumG, (float)CollisionGenerator.DefaultStrongG };
	public readonly float[] HitK = { (float)CollisionGenerator.DefaultMediumK, (float)CollisionGenerator.DefaultStrongK };
	// Roce continuo (sonido-8, 4 y 9): volumen (por fuera de la voz) y G de cada tipo (barrera, de lado, por detrás)
	public float ScrapeVolume = 1f;
	public readonly float[] ScrapeG = { (float)ScrapeVoice.DefaultWallG, (float)ScrapeVoice.DefaultSideG, (float)ScrapeVoice.DefaultRearG };

	// Lo de fuera de la nave oído desde cabina (decisión del usuario en sonido-7: golpes, roces y demás, con filtro; subgrupo
	// «Cabina (exterior)» del Inspector): paso bajo y realce de graves, como la vista de cabina de la maqueta del aterrizaje
	public float CabinCutoff = 2200f;    // Hz
	public float CabinShelfDb = 5f;      // dB de realce a 120 Hz

	// Túneles (spec docs/sonido-9-tuneles.md, 8; subgrupo «Túneles» del Inspector). Si queda fuerte o flojo, esto, no los
	// valores del efecto
	public float TunnelWet = 2f;         // × la salida del efecto
	public float TunnelBass = 12f;       // dB de graves dentro (× u)
	public float TunnelBassFreq = 110f;  // Hz
	public float TunnelCabin = 0.55f;    // factor del envío en cabina (fuera, 1)
	public float MouthVolume = 1f;       // golpe de aire en las bocas

	// Soplido de muros (spec docs/sonido-10-muros.md, 9; subgrupo «Muros» del Inspector)
	public readonly WallAirSettings Wall = new();
	public float SpinAirVolume = 1f;     // aire de ir de lado tras un golpe (naves-12-choques, 10.2)

	// Tu nave destruida (spec docs/naves-13-destruccion.md, 9; subgrupo «Destrucción» del Inspector): × los volúmenes de la spec
	public float BreakVolume = 1f;       // rotura
	public float FallVolume = 1f;        // golpes de la caída
	public float DragVolume = 1f;        // arrastre de chapa
	public float DyingEngineVolume = 1f; // motor que se muere
	public float ScrapFireVolume = 1f;   // fuego de la chatarra
	public float CoolingVolume = 1f;     // metal enfriándose

	// Pianos (spec docs/circuito-suelo-pianos-barrera.md, 15.2; subgrupo «Pianos» del Inspector)
	public readonly KerbRumbleSettings Kerb = new();

	// Rastro y explosiones (spec docs/naves-10-rastro.md, 8.3; grupo «Rastro» del Inspector)
	public readonly WakeSoundSettings Wake = new();

	// Idle (spec docs/naves-7-idle.md, 6; subgrupo «Idle» del Inspector): volúmenes de sus voces y del núcleo de tu nave
	// parada sin gas, como en la maqueta
	public readonly IdleSoundSettings Idle = new();
	public float IdleCore = 0.75f;
}

// Las cuentas del núcleo (4.1, 4.4 y 4.5), por bloque. v y top en km/h; k = top / 396 escala los umbrales. Lógica pura.
public static class CoreMath
{
	private const double WobbleSlowHz = 2.2;   // ritmo del bamboleo desde 200 km/h
	private const double WobbleKmh = 200;
	private const double BoostPitch = 0.06;

	public static double Scale(double topKmh) => topKmh / EngineRecipe.ReferenceTopKmh;

	// Factor de tono (4.1): Pn / (1 + rise + push), de unos 0,81 parado y sin gas a 1 en punta con gas
	public static double PitchRate(double v, double top, double g, double b, EngineRecipe r)
	{
		double sat = r.Saturation * Scale(top);
		double s = (1 - Math.Exp(-v / sat)) / (1 - Math.Exp(-top / sat));
		double pn = 1 + r.Rise * Math.Min(1.15, s) + r.Push * g + BoostPitch * b;
		return pn / (1 + r.Rise + r.Push);
	}

	// Bajón de vueltas (4.1): lo que multiplica el tono sin gas, con unl de 0 a 1
	public static double RevDip(double unl, double v, double top, double amount) =>
		1 - amount * unl * Math.Min(1, top > 0 ? v / top : 0);

	// Difuminado en punta (4.4, ampliado): 1 hasta FadeFrom, FadeLevel desde la punta, smoothstep entre medias
	public static double HighFade(double v, double top, EngineRecipe r) => HighFade(v, top, r.FadeFrom, r.FadeLevel);

	// El mismo difuminado con otro comienzo (km/h de VECTOR) y otro nivel: el del núcleo de tu nave
	public static double HighFade(double v, double top, double fadeFrom, double fadeLevel)
	{
		double from = fadeFrom * Scale(top), span = top - from;
		double k = span > 0 ? (v - from) / span : v >= top ? 1 : 0;
		return 1 - (1 - fadeLevel) * SynthMath.Smooth(k);
	}

	// Difuminado en punta de todo lo continuo: HighFade, que el boost (b, de 0 a 1) quita mientras dura
	public static double TopFade(double v, double top, double b, EngineRecipe r) =>
		1 - (1 - HighFade(v, top, r)) * (1 - Math.Clamp(b, 0, 1));

	// Ritmo del bamboleo (4.5), Hz: WobbleFast parado, 2,2 desde 200 km/h
	public static double WobbleRate(double v, double top, EngineRecipe r) =>
		r.WobbleFast + (WobbleSlowHz - r.WobbleFast) * Math.Min(1, v / (WobbleKmh * Scale(top)));

	// Amplitud extra en altas (4.5): 1 hasta 200 km/h, WobbleDeep en punta
	public static double WobbleDepth(double v, double top, EngineRecipe r)
	{
		double from = WobbleKmh * Scale(top), span = top - from;
		double k = span > 0 ? Math.Clamp((v - from) / span, 0, 1) : 0;
		return 1 + (r.WobbleDeep - 1) * k;
	}

	// Profundidad del bamboleo de volumen y amplitud del de tono (cents), con wd de WobbleDepth
	public static double WobbleGain(double wd, EngineRecipe r) => Math.Min(0.45, r.Wobble * 0.16 * wd);
	public static double WobbleCents(double wd, EngineRecipe r) => r.Wobble * 9 * wd;

	// Filtro del núcleo (4.4), Hz
	public static double Cutoff(ShipCore core, double g, double b, bool cockpit, EngineRecipe r) =>
		core.Lpb + r.Bright * 5200 * g + 1500 * b - (cockpit ? 300 : 0);

	// Ganancia del núcleo (4.4), sin la capa: hiF · (0,5 + 0,5·g + 0,15·b) · cabina
	public static double Gain(double hiF, double g, double b, bool cockpit) =>
		hiF * (0.5 + 0.5 * g + 0.15 * b) * (cockpit ? 0.9 : 1);
}
