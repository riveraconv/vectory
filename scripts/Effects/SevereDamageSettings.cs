namespace Vectory.Effects;

// Ajustes del daño 3 (spec docs/naves-13-destruccion.md, 3): fuego, humo, brasas, chispazos, luz y calor de una nave en nivel 3.
// Los números de fuego ya llevan el 70 % que eligió el usuario en la maqueta designs/naves-destruccion.html. Distancias en m,
// velocidades en m/s, tiempos en s. Los colores, en Palette. Lógica pura: datos.
public sealed class SevereDamageSettings
{
	// Del Inspector: 1 = los de la spec. Fire: tamaño, brillo, brasas y luz; Smoke: bocanadas
	public float Fire = 1f;
	public float Smoke = 1f;

	// --- Llamas (3.1, cambiadas por el usuario: la mitad de largas y, al correr, casi tumbadas hacia atrás y más cortas)
	public int[] SheetsPerFocus = { 2, 2, 1 };              // en Smoke, Smoke_2 y Smoke_3
	public float[] FocusSize = { 1.1f, 0.95f, 0.8f };
	public float SecondSheetSize = 0.7f;
	public float FlameSize = 0.72f;                         // tamaño z
	public float FullSpeed = 60f;
	public float FlameWidth = 0.84f, FlameHeight = 1.025f;  // × z
	public float FlameShorten = 0.25f, FlameNarrow = 0.3f;  // lo que pierde de largo y de ancho a FullSpeed
	public float FlameFlicker = 0.14f;                      // el alto baja hasta 1 − 2 × esto
	public float SecondSheetSide = 0.5f, SecondSheetBack = 0.24f;   // × z
	public float LeanMax = 80f, LeanSpeed = 22f;            // grados desde la vertical a tope, y m/s en que llega al 63 %
	public float LeanLift = 0.1f;                           // m que sube la base tumbada, para no hundirse en el casco
	public float NightIntensity = 0.62f, DayIntensity = 1.05f;
	public float FireHeadroom = 1.05f;                      // con Fire por debajo de 1 / esto, también brillan menos

	// --- Humo (3.2): en marcha por encima de MovingSpeed; si no, parada
	public float MovingSpeed = 6f;
	public float MovingRate = 85f, StillRate = 44f;         // por segundo, en HIGH
	public float PuffRadius = 0.62f, PuffRadiusSpeed = 0.12f;
	public float PuffRadiusMin = 0.8f, PuffRadiusMax = 1.2f;   // aleatorio
	public float MovingLifeMin = 1.5f, MovingLifeMax = 2.4f;
	public float StillLifeMin = 3.2f, StillLifeMax = 5.2f;
	public float MovingOpacity = 0.74f, StillOpacity = 0.62f;
	public float Gray = 0.06f, GrayMin = 0.85f, GrayMax = 1.15f;   // lineal, y su aleatorio
	public float Growth = 3.6f, GrowthPower = 0.62f;
	public float FadeIn = 0.1f, FadePower = 1.35f;
	public float LagFraction = 0.06f, LagMin = 1.5f, LagMax = 7f;  // lo que pierde de la velocidad de la nave al nacer
	public float NormalShare = 0.3f;                        // lo que hereda de la velocidad de la nave hacia arriba o abajo de la pista (saltos)
	public float StillDrag = 0.75f, FastDrag = 0.08f, FastDragSpeed = 30f;   // frenado por segundo
	public float RiseMin = 1.7f, RiseMax = 2.8f, RiseTo = 1.5f, RiseRate = 0.35f;
	public float PuffJitter = 0.3f, PuffLift = 0.375f, PuffSideSpeed = 0.4f;   // desorden al nacer
	public float SwirlX = 0.5f, SwirlXFrequency = 3.1f, SwirlZ = 0.3f, SwirlZFrequency = 2.3f;
	public float PuffSpin = 0.45f;                          // ± rad/s
	public float Tint = 0.29f, TintTime = 0.42f, TintPower = 1.5f;   // naranja al nacer
	public float TintFireMax = 1.43f;                       // con Fire por encima, el naranja ya no sube
	public float SmokeClear = 0.92f;                        // tu humo, desde fuera: lo que se quita de delante de la pista (0–1)
	public float ClearSpeed = 40f;                          // m/s en que se quita del todo; parada, el humo va entero
	public float Glow = 0.077f, GlowLift = 0.4f;            // luz del fuego en el humo, y su altura sobre los focos

	// --- Brasas (3.3)
	public float EmberRate = 27f;
	public float EmberSize = 0.055f;
	public float EmberLifeMin = 0.8f, EmberLifeMax = 2.5f;
	public float EmberInherit = 0.85f;
	public float EmberRiseMin = 1.6f, EmberRiseMax = 4.2f;
	public float EmberSideSpeed = 0.8f, EmberJitter = 0.35f, EmberLift = 0.2f;
	public float EmberSway = 2.2f, EmberSwayXFrequency = 5f, EmberSwayZFrequency = 4f;   // m/s² y rad/s
	public float EmberBrightness = 4.5f, EmberFlickerFrequency = 40f;
	public int MaxEmbers = 540;                             // 8 naves × 27 × 2,5 s

	// --- Chispazos (3.3)
	public float SparkPauseMin = 0.35f, SparkPauseMax = 1.45f;
	public int SparksMin = 14, SparksMax = 35;
	public float SparkSpeed = 5f;                           // como mucho, respecto a la nave
	public float SparkLifeMin = 0.25f, SparkLifeMax = 0.8f;
	public float SparkLight = 0.35f;                        // de la luz de un golpe medio

	// --- Luz y calor (3.3)
	public float LightLift = 1.15f, DayLight = 0.6f;
	public float HeatWidth = 4.6f, HeatHeight = 5f;
	public float HeatLift = 0.8f, HeatStep = 0.7f;          // el primer plano sobre los focos, y el segundo sobre el primero
	public float HeatStrength = 0.036f, HeatNear = 6f;      // desplazamiento × 1 / distancia a la cámara, desde HeatNear

	// --- Una nave destruida (7): 4 focos, todo crece desde la mitad, y sin chispazos. El fuego, con las mismas proporciones y el
	// mismo largo que el del daño 3
	public float ScrapFire = 1f, ScrapSmoke = 1f;           // del Inspector, como Fire y Smoke
	public int[] ScrapSheets = { 2, 2, 2, 1 };              // en cada foco
	public float[] ScrapFocusSize = { 1.1f, 0.95f, 0.8f, 0.7f };
	public float ScrapSize = 0.35f, ScrapSizeGrow = 0.42f;  // tamaño z: el fijo y el que gana al crecer
	public float ScrapGrowFrom = 0.5f, ScrapGrowRate = 0.28f;   // por segundo, hasta 1
	public float ScrapMovingRate = 30f, ScrapStillRate = 44f;
	public float ScrapInherit = 0.55f;                      // de la velocidad de la chatarra
	public float ScrapMovingOpacity = 0.5f, ScrapStillOpacity = 0.62f;
	public float ScrapGray = 0.07f;
	public float ScrapEmberRate = 18f;
	public float ScrapGlow = 0.091f;
	public float ScrapFade = 500f, ScrapHidden = 600f;      // m a la cámara: de aquí a aquí se van sus llamas, y más lejos ni humea

	// --- Distancia a la cámara (3.4)
	public float HalfDistance = 80f;                        // a más, la mitad de todo
	public float SmokeOnlyDistance = 200f;                  // a más, sin brasas ni chispazos

	public static SevereDamageSettings Default => new();
}
